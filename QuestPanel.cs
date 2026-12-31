using System.Diagnostics;
using EFT;
using EFT.Quests;
using EFT.Trading;
using EFT.UI;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using QuestPredicate = Il2CppSystem.Func<EFT.Quests.Quest, bool>;
using NativeTrader = EFT.Trading.Trader;

namespace QuestScreenUI;

internal sealed class QuestPanel : IDisposable
{
    private readonly NotesTask originalTemplate;
    private readonly NotesTask compactTemplate;
    private readonly Action refresh;
    private readonly HashSet<string> traders = new(StringComparer.Ordinal);
    private readonly HashSet<string> toolbarTraders = new(StringComparer.Ordinal);
    private Dictionary<string, NativeTrader> availableTraders = new(StringComparer.Ordinal);
    private HashSet<string> contacts = new(StringComparer.Ordinal);
    private readonly HashSet<string> locations = new(StringComparer.CurrentCultureIgnoreCase);
    private readonly Dictionary<string, string> locationNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> locationAliases = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<IntPtr, string[]> questLocationLabels = [];
    private readonly HashSet<EQuestStatus> statuses = [];
    private readonly Dictionary<IntPtr, CompactRow.Palette> rowPalettes = [];
    private readonly Queue<(NotesTask Row, Quest Quest)> handoverChecks = [];
    private readonly QuestRelationSource? relationSource;
    private readonly QuestLocations questLocations;
    private readonly bool showInPersonOffers;
    private QuestRelations? relations;
    private QuestMarkers? markers;
    private QuestToolbar? toolbar;
    private NotesTask? selectedRow;
    private QuestCardActions? card;
    private Quest? restoreQuest;
    private float restoreDeadline;
    private bool controlsDisabled;
    private bool collected;

    public TasksPanel Panel { get; }
    public TasksScreen? Screen { get; }
    public bool IsSideQuests => Screen != null;
    internal SimpleTooltip? Tooltip => Screen?._tooltip ?? ItemUiContext.Instance?.Tooltip;
    public QuestPredicate OriginalFilter { get; }
    public QuestPredicate Filter { get; }
    public bool HideLocked { get; set; }
    public bool HideCompleted { get; set; }
    public string? Trader { get; set; }
    public string? Location { get; set; }
    public EQuestStatus? Status { get; set; }
    public bool IsVisible => Panel != null && Panel.gameObject.activeInHierarchy;

    public QuestPanel(TasksPanel panel, QuestPredicate originalFilter, bool hideLocked,
        bool hideCompleted, Action refresh, TasksScreen? screen, QuestRelationSource? relationSource,
        bool showCollector, bool showUnlocks, QuestLocations questLocations, bool showInPersonOffers,
        QuestKeyCatalog? questKeys)
    {
        Panel = panel;
        Screen = screen;
        OriginalFilter = originalFilter;
        HideLocked = hideLocked;
        HideCompleted = hideCompleted;
        this.refresh = refresh;
        this.questLocations = questLocations;
        this.showInPersonOffers = showInPersonOffers;
        if (IsSideQuests && (showCollector || showUnlocks || questKeys != null))
        {
            this.relationSource = showCollector || showUnlocks ? relationSource : null;
            markers = new QuestMarkers(showCollector, showUnlocks, questKeys);
        }
        Filter = new Func<Quest, bool>(Matches);
        originalTemplate = panel._notesTaskTemplate;
        compactTemplate = CompactRow.Create(originalTemplate, panel._notesTaskContent);
        panel._notesTaskTemplate = compactTemplate;
    }

    public bool Owns(TasksPanel panel, QuestPredicate filter) =>
        Panel != null && Panel.Pointer == panel.Pointer && filter?.Pointer == Filter.Pointer;

    private bool Matches(Quest quest)
    {
        if (OriginalFilter != null && !OriginalFilter.Invoke(quest))
            return false;
        var template = quest.Template;
        string trader = template?.TraderId ?? "";
        var maps = LocationsFor(template);
        EQuestStatus status = GroupStatus(quest.QuestStatus);
        if (!collected)
        {
            if (trader.Length != 0 && !traders.Contains(trader) &&
                (!IsSideQuests || HasVisibleSideQuest(quest, trader)))
                traders.Add(trader);
            locations.UnionWith(maps);
            statuses.Add(status);
        }

        return (Trader == null || trader == Trader) &&
            (Location == null || maps.Contains(Location, StringComparer.CurrentCultureIgnoreCase)) &&
            (!Status.HasValue || status == Status.Value) &&
            (!HideLocked || status is not (EQuestStatus.Locked or EQuestStatus.AvailableAfter)) &&
            (!HideCompleted || status != EQuestStatus.Success);
    }

    private string[] LocationsFor(QuestTemplate? template)
    {
        if (template == null)
            return [LocationName("")];
        if (questLocationLabels.TryGetValue(template.Pointer, out var cached))
            return cached;

        if (locationAliases.Count == 0 && Panel._locations is { } knownLocations)
        {
            foreach (var entry in knownLocations)
            {
                var map = entry.Value;
                if (map == null)
                    continue;
                locationAliases[entry.Key] = entry.Key;
                if (!string.IsNullOrEmpty(map._Id))
                    locationAliases[map._Id] = entry.Key;
                if (!string.IsNullOrEmpty(map.Id))
                    locationAliases[map.Id] = entry.Key;
            }
        }

        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        foreach (string id in questLocations.MapIds(template))
            if (locationAliases.TryGetValue(id, out string? key))
                names.Add(LocationName(key));

        string[] result = names.Count > 0 ? names.Order(StringComparer.CurrentCultureIgnoreCase).ToArray()
            : [LocationName(template.LocationId ?? "")];
        questLocationLabels[template.Pointer] = result;
        return result;
    }

    public void ShowControls()
    {
        if (controlsDisabled)
            return;
        collected = true;
        if (IsSideQuests && Trader != null && !traders.Contains(Trader))
        {
            Trader = null;
            refresh();
        }
        if (toolbar != null && !toolbarTraders.SetEquals(traders))
        {
            toolbar.Dispose();
            toolbar = null;
        }
        if (toolbar != null)
        {
            toolbar.UpdateColumns();
            return;
        }
        if (traders.Count == 0 && locations.Count == 0)
            return;
        toolbar = QuestToolbar.Create(this, originalTemplate._taskLabel.font, refresh);
        toolbarTraders.Clear();
        toolbarTraders.UnionWith(traders);
    }

    public IEnumerable<string> Traders => traders.OrderBy(TraderOrder.Position)
        .ThenBy(TraderName, StringComparer.CurrentCultureIgnoreCase);
    public IEnumerable<string> Locations => locations.Order(StringComparer.CurrentCultureIgnoreCase);
    public IEnumerable<EQuestStatus> Statuses => statuses.Order();

    public static string TraderName(string id) => Named(id + " Nickname", id);

    internal string LocationName(string id)
    {
        if (locationNames.TryGetValue(id, out string? cached))
            return cached;

        string result;
        if (id.Length == 0 || id.Equals("any", StringComparison.OrdinalIgnoreCase))
            result = ModLocale.Get("any_location");
        else if (Panel._locations != null && Panel._locations.TryGetValue(id, out var location))
        {
            string name = LeafName(location.Name, id);
            result = Translation(location._Id + " ShortName") ?? Translation(name) ??
                Translation(location._Id + " Name") ?? Translation(id) ?? name;
        }
        else
            result = Translation(id) ?? Translation(id + " Name") ?? LeafName(id, id);
        locationNames.Add(id, result);
        return result;
    }

    private static string LeafName(string? name, string fallback)
    {
        if (string.IsNullOrWhiteSpace(name))
            return fallback;
        int slash = name.LastIndexOf('/');
        return name[(slash + 1)..];
    }

    public static string StatusName(EQuestStatus status) => status switch
    {
        EQuestStatus.AvailableForStart => ModLocale.Get("status_new"),
        EQuestStatus.Started => ModLocale.Get("status_in_progress"),
        EQuestStatus.AvailableForFinish => ModLocale.Get("status_ready"),
        EQuestStatus.Success => ModLocale.Get("status_completed"),
        EQuestStatus.Locked => ModLocale.Get("status_locked"),
        EQuestStatus.AvailableAfter => ModLocale.Get("status_waiting"),
        _ => ModLocale.Get("status_failed")
    };

    private static EQuestStatus GroupStatus(EQuestStatus status) => status switch
    {
        EQuestStatus.AutoStart => EQuestStatus.AvailableForStart,
        EQuestStatus.FailRestartable or EQuestStatus.MarkedAsFailed or EQuestStatus.Expired => EQuestStatus.Fail,
        _ => status
    };

    private static string Named(string key, string fallback) => Translation(key) ?? fallback;

    private static string? Translation(string key)
    {
        string label = LocalizationExtensions.Localized(key, "");
        return string.IsNullOrWhiteSpace(label) || label == key ? null : label;
    }

    public void ResetRows()
    {
        rowPalettes.Clear();
        handoverChecks.Clear();
        restoreQuest = null;
        CloseCard();
        if (IsSideQuests)
            RefreshTraders();
        markers?.Dispose();
        RefreshRelations();
    }

    private void RefreshTraders()
    {
        traders.Clear();
        var displayed = new Dictionary<string, NativeTrader>(StringComparer.Ordinal);
        var callable = new HashSet<string>(StringComparer.Ordinal);
        var trading = Panel._session?.TryCast<ITradingSession>();
        if (trading?.DisplayableTraders is { } stockTraders)
        {
            foreach (var trader in stockTraders)
            {
                if (trader == null || string.IsNullOrEmpty(trader.Id))
                    continue;
                displayed[trader.Id] = trader;
                // Traders with a lobby presence remain useful before the player has any quests.
                if (trader.Settings?.AvailableInRaid == false)
                    traders.Add(trader.Id);
                if (TraderContact.CanContact(trader))
                    callable.Add(trader.Id);
            }
        }

        bool layoutChanged = !contacts.SetEquals(callable);
        availableTraders = displayed;
        contacts = callable;
        if (layoutChanged)
        {
            toolbar?.Dispose();
            toolbar = null;
        }
        locations.Clear();
        statuses.Clear();
        collected = false;
    }

    private static bool HasVisibleSideQuest(Quest quest, string trader)
    {
        if (!quest.IsVisible || Translation(trader + " Nickname") == null)
            return false;

        string name = quest.Name;
        return !string.IsNullOrWhiteSpace(name) && name != quest.Template.Id && name != quest.Template.Id + " name";
    }

    internal bool CanListOffer(Quest quest)
    {
        if (!IsSideQuests || quest == null || quest.QuestStatus != EQuestStatus.AvailableForStart ||
            quest.Template is not { } template)
            return false;

        string trader = template.TraderId;
        if (TraderOrder.RequiresMeeting(trader))
            return showInPersonOffers && !template.IsMainQuest && !template.ServerOnly &&
                HasVisibleSideQuest(quest, trader);

        return availableTraders.ContainsKey(trader ?? "") && QuestCardActions.CanUseTrader(Panel._questController, quest);
    }

    internal bool HasContact(string traderId) => contacts.Contains(traderId);

    internal void Contact(string traderId)
    {
        if (IsVisible && IsSideQuests && availableTraders.TryGetValue(traderId, out var trader))
            TraderContact.Open(trader);
    }

    public void FitRow(NotesTask row, Quest quest)
    {
        if (row.transform.parent != Panel._notesTaskContent || !CompactRow.IsCompact(row))
            return;
        bool showTrader = Trader == null;
        CompactRow.Fit(row, showTrader);
        rowPalettes[row.Pointer] = CompactRow.ReadPalette(row);
        bool matches = quest != null && row._quest?.Pointer == quest.Pointer;
        CompactRow.BindNewQuest(row, Tooltip, matches && quest!.QuestStatus == EQuestStatus.AvailableForStart);
        BindMarkers(row, matches ? quest : null);
        BindRowLocation(row, matches ? quest : null);
        if (!matches || quest == null)
            return;

        string? traderId = quest.Template?.TraderId;
        if (showTrader && !string.IsNullOrEmpty(traderId))
        {
            var portrait = row._traderAvatar;
            portrait.raycastTarget = true;
            Ui.SetTooltip(portrait.rectTransform, Tooltip, TraderName(traderId));
        }

        if (quest.QuestStatus == EQuestStatus.Started)
            handoverChecks.Enqueue((row, quest));
    }

    private void BindRowLocation(NotesTask row, Quest? quest)
    {
        const string hitName = "Quest location tooltip";
        var label = row._locationLabel;
        var hit = label.transform.Find(hitName)?.TryCast<RectTransform>();
        if (hit != null)
            hit.gameObject.SetActive(false);
        if (quest == null)
            return;

        var maps = LocationsFor(quest.Template);
        string names = string.Join(", ", maps);
        string text = maps.Length > 2 ? QuestLocations.CountLabel(maps.Length) : names;
        var wrappers = row._reachTextWrappers;
        bool hasLocationWrapper = false;
        if (wrappers != null)
        {
            foreach (var wrapper in wrappers)
            {
                if (wrapper == null || wrapper._label != label)
                    continue;
                hasLocationWrapper = true;
                if (wrapper._originalString != text)
                {
                    wrapper._originalString = text;
                    label.text = text;
                    if (row._activeMarkMask?.Count > 0)
                        row.SetMarkMask(row._activeMarkMask);
                }
                break;
            }
        }
        if (!hasLocationWrapper)
            label.text = text;

        if (maps.Length < 2 || Tooltip is not { } tooltip)
            return;

        if (hit == null)
        {
            hit = Ui.Rect(label.rectTransform, hitName);
            Ui.Fill(hit);
            Ui.Image(hit, Color.clear, true);
        }
        Ui.SetTooltip(hit, tooltip, names);
        hit.gameObject.SetActive(true);
    }

    private bool RefreshRelations()
    {
        if (markers == null || relationSource == null || Panel._questController?.Quests is not { } book)
            return false;
        try
        {
            var updated = relationSource.Get(book);
            bool changed = !ReferenceEquals(relations, updated);
            relations = updated;
            return changed;
        }
        catch (Exception error)
        {
            Plugin.Report(error);
            return false;
        }
    }

    private void BindMarkers(NotesTask row, Quest? quest)
    {
        try
        {
            markers?.Bind(row, Tooltip, relations, quest);
        }
        catch (Exception error)
        {
            markers?.Dispose();
            markers = null;
            Plugin.Report(error);
        }
        QuestMarkers.Align(row);
    }

    internal void UpdateQuestMarkers()
    {
        if (relationSource?.HasPendingRefresh == true && RefreshRelations() &&
            Panel._questsViewList?.Views is { } views)
        {
            foreach (var pair in views)
            {
                var row = pair.Value;
                if (row != null && row._quest?.Pointer == pair.Key.Pointer && CompactRow.IsCompact(row))
                    BindMarkers(row, pair.Key);
            }
        }
        markers?.Update(Panel._questController);
    }

    internal void UpdateHandoverMarkers()
    {
        if (handoverChecks.Count == 0)
            return;

        // The stock eligibility check can scan the stash. Spread checks across frames as rows bind.
        var controller = Panel._questController;
        long started = Stopwatch.GetTimestamp();
        do
        {
            var (row, quest) = handoverChecks.Dequeue();
            if (row != null && row.gameObject.activeInHierarchy && row._quest?.Pointer == quest.Pointer &&
                quest.QuestStatus == EQuestStatus.Started && QuestCardActions.CanUseTrader(controller, quest) &&
                controller.CanHandoverAnyItems(quest))
            {
                CompactRow.ShowHandover(row, Tooltip);
                QuestMarkers.Align(row);
            }
        }
        while (handoverChecks.Count != 0 && Stopwatch.GetElapsedTime(started).TotalMilliseconds < 1);
    }

    public void SelectRow(NotesTask row, bool selected)
    {
        if (!rowPalettes.TryGetValue(row.Pointer, out var palette))
            return;
        CompactRow.SetSelection(row, palette, selected);
        if (selected)
        {
            restoreQuest = null;
            if (selectedRow == row)
                return;
            CloseCard();
            selectedRow = row;
        }
        else if (selectedRow == row)
            CloseCard();
    }

    public void ObserveObjective(QuestObjectiveView objective)
    {
        card?.Observe(objective);
        markers?.RefreshKeyProgress();
    }

    public bool Owns(QuestCardActions actions) => ReferenceEquals(card, actions) && IsVisible;

    public void TickCard()
    {
        if (restoreQuest != null)
        {
            var views = Panel._questsViewList?.Views;
            if (views != null && views.TryGetValue(restoreQuest, out var found) && found != null)
            {
                restoreQuest = null;
                var toggle = found.GetComponent<Toggle>();
                if (toggle != null)
                    toggle.isOn = true;
            }
            else if (Time.unscaledTime >= restoreDeadline)
                restoreQuest = null;
        }

        if (selectedRow == null)
            return;
        var description = Panel._description;
        if (description == null || !description.gameObject.activeInHierarchy || description.transform.parent != selectedRow.transform)
        {
            if (card != null)
                CloseCard();
            return;
        }

        try
        {
            var quest = selectedRow._quest;
            if (quest == null)
                return;
            if (card == null || !card.IsAttached)
            {
                card?.Dispose();
                card = new QuestCardActions(this, selectedRow, description, quest);
            }
            card.Tick();
        }
        catch (Exception error)
        {
            CloseCard();
            Plugin.Report(error);
        }
    }

    public void RefreshAfterAction(Quest changed)
    {
        if (!IsVisible)
            return;
        var reopen = selectedRow != null ? selectedRow._quest : null;
        var scroll = Panel._scrollRect;
        float position = scroll.verticalNormalizedPosition;
        scroll.StopMovement();
        Panel.Show(Filter);
        Canvas.ForceUpdateCanvases();
        scroll.verticalNormalizedPosition = position;
        if (reopen != null && (reopen.Id != changed.Id || changed.QuestStatus != EQuestStatus.Success))
        {
            restoreQuest = reopen;
            restoreDeadline = Time.unscaledTime + .25f;
        }
    }

    private void CloseCard()
    {
        selectedRow = null;
        card?.Dispose();
        card = null;
    }

    public bool ContainsLabel(Transform label)
    {
        var description = Panel._description;
        return label.IsChildOf(Panel._notesTaskContent) ||
            (description != null && label.IsChildOf(description.transform));
    }

    public void ClearFilters()
    {
        Trader = null;
        Location = null;
        Status = null;
        HideLocked = false;
        HideCompleted = false;
    }

    public void DisableControls() => controlsDisabled = true;

    public void ResetScroll()
    {
        var scroll = Panel._scrollRect;
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1;
    }

    public void Dispose()
    {
        CloseCard();
        markers?.Dispose();
        toolbar?.Dispose();
        if (Panel != null && Panel._notesTaskTemplate?.Pointer == compactTemplate?.Pointer)
            Panel._notesTaskTemplate = originalTemplate;
        if (compactTemplate != null)
            Object.Destroy(compactTemplate.gameObject);
    }
}
