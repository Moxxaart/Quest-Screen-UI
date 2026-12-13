using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using EFT.Quests;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace QuestScreenUI
{
    internal sealed class QuestScreenView : IDisposable
    {
        private readonly TasksScreen screen;
        private readonly TasksPanel panel;
        private readonly bool showInPersonOffers;
        private readonly ConfigEntry<bool> hideLocked;
        private readonly ConfigEntry<bool> hideCompleted;
        private readonly NotesTask originalTemplate;
        private readonly QuestLocations questLocations = new QuestLocations();
        private readonly List<NativeRect> moved = new List<NativeRect>();
        private readonly List<GameObject> owned = new List<GameObject>();
        private readonly List<Action> restoreText = new List<Action>();
        private readonly Dictionary<Quest, string> searchObjectives = new Dictionary<Quest, string>();
        private readonly Dictionary<EQuestsSortType, RectTransform> headers = new Dictionary<EQuestsSortType, RectTransform>();
        private CompactQuestRow? rowStyle;
        internal QuestMarkerTooltip? Markers { get; private set; }
        private QuestControls? controls;
        private Action? unbindVisitApiModes;
        private TMP_Text? emptyLabel;
        private string? nativeEmptyLabel;
        private List<Quest> available = new List<Quest>();
        private string[] query = Array.Empty<string>();
        internal bool SearchDescription { get; private set; }
        internal bool SearchObjectives { get; private set; }
        private string? trader;
        private string? location;
        private EQuestStatus? status;
        private float refreshAt = -1;
        private bool showsTraderColumn = true;
        private string? restoreQuestId;
        private float restoreUntil;
        private bool updating;
        private bool disposed;

        private Func<Quest, bool>? nativeFilter;

        internal QuestScreenView(TasksScreen screen, bool showInPersonOffers,
            ConfigEntry<bool> hideLocked, ConfigEntry<bool> hideCompleted)
        {
            this.screen = screen;
            this.showInPersonOffers = showInPersonOffers;
            this.hideLocked = hideLocked;
            this.hideCompleted = hideCompleted;
            panel = screen._tasksPanel;
            originalTemplate = panel._notesTaskTemplate;
        }

        internal void PrepareRows(QuestController controller, bool showUnlocks, bool showCollector, QuestRelations? relations)
        {
            var templateStorage = Own(QuestUi.Rect(screen.RectTransform, "Quest row template storage"));
            templateStorage.gameObject.SetActive(false);
            var template = Object.Instantiate(originalTemplate, templateStorage, false);
            template.gameObject.SetActive(false);
            var listLayout = panel._notesTaskContent.GetComponent<VerticalLayoutGroup>();
            if (showUnlocks || showCollector)
            {
                var overlay = Own(QuestUi.Rect(screen.RectTransform, "Quest marker tooltip"));
                QuestUi.Fill(overlay);
                QuestUi.IgnoreLayout(overlay);
                Markers = overlay.gameObject.AddComponent<QuestMarkerTooltip>();
                Markers.Initialize(controller, originalTemplate._taskLabel.font, showUnlocks, showCollector, relations);
            }
            rowStyle = CompactQuestRow.Create(template, listLayout != null && listLayout.childControlHeight);
            panel._notesTaskTemplate = template;
            emptyLabel = panel._noActiveTasksObject?.GetComponentInChildren<TMP_Text>(true);
            nativeEmptyLabel = emptyLabel?.text;
        }

        internal void RefreshMarkers(QuestRelations relations)
        {
            if (Markers == null)
                return;
            Markers.SetRelations(relations);
            foreach (var row in panel._notesTaskContent.GetComponentsInChildren<CompactQuestRow>(false))
                if (row.BoundQuest is { } quest)
                    row.RefreshMarkers(quest, Markers);
        }

        internal void Show()
        {
            var root = screen.RectTransform;
            var scroll = (RectTransform)panel._scrollRect.transform;
            var sort = panel._questsSortPanel.RectTransform;
            var sortParent = sort.parent as RectTransform ?? throw new InvalidOperationException("Missing sort panel parent.");
            var visitLayout = VisitApiCompatibility.FindLayout(panel);
            Rect originalSort = BoundsIn(sort, sortParent);
            Rect listBounds = BoundsIn(panel.RectTransform, sortParent);
            if (listBounds.width < originalSort.width || listBounds.width > originalSort.width * 1.2f)
                listBounds = BoundsIn(scroll, sortParent);
            float top = originalSort.yMax + 16;
            float controlsLeft = visitLayout == null
                ? Mathf.Max(RightEdgeOfModes(sortParent) + 12, listBounds.xMin + listBounds.width * 0.59f)
                : listBounds.xMin + 8;
            float controlsRight = listBounds.xMax - 8;
            bool separateRow = visitLayout != null || controlsRight - controlsLeft < 340;
            const float controlsHeight = 64;
            const float controlsMaxWidth = 520;
            var tabs = Own(QuestUi.Rect(sortParent, "Quest trader tabs"));
            float tabsHeight = QuestControls.TrayHeight + (separateRow ? controlsHeight : 0);
            float toolsWidth = Mathf.Min(listBounds.width - 16, controlsMaxWidth);
            Rect toolsBounds = separateRow
                ? new Rect(controlsRight - toolsWidth, top - controlsHeight, toolsWidth, controlsHeight)
                : new Rect(controlsLeft, top, controlsRight - controlsLeft, controlsHeight);
            bool usesLayout = sortParent.GetComponent<VerticalLayoutGroup>() is { isActiveAndEnabled: true } &&
                scroll.parent == sortParent;
            if (usesLayout)
            {
                var element = tabs.gameObject.AddComponent<LayoutElement>();
                element.minHeight = tabsHeight;
                element.preferredHeight = tabsHeight;
                tabs.SetSiblingIndex(sort.GetSiblingIndex());
            }
            else
            {
                if (visitLayout?.Find("QuestTypeGroup") is RectTransform modeBar)
                    top = Mathf.Min(top, BoundsIn(modeBar, sortParent).yMin - 4);
                AnchorToRect(tabs, sortParent,
                    new Rect(listBounds.xMin, top - tabsHeight, listBounds.width, tabsHeight));
                QuestUi.IgnoreLayout(tabs);
                MoveDownForTabs(sort, scroll, tabsHeight + originalSort.yMax - top);
            }
            var tray = QuestUi.Rect(tabs, "Quest trader tray");
            QuestUi.Box(tray, Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, QuestControls.TrayHeight));
            PrepareSortHeader(sort);

            var tools = Own(QuestUi.Rect(sortParent, "Quest filters"));
            QuestUi.IgnoreLayout(tools);
            if (separateRow && (usesLayout || visitLayout != null))
            {
                tools.SetParent(tabs, false);
                QuestUi.Box(tools, Vector2.one, Vector2.one, new Vector2(-8 - toolsWidth, -controlsHeight), new Vector2(-8, 0));
            }
            else
            {
                if (usesLayout)
                {
                    Canvas.ForceUpdateCanvases();
                    toolsBounds.y = BoundsIn(tabs, sortParent).yMax;
                }
                AnchorToRect(tools, sortParent, toolsBounds);
                Rect screenBounds = BoundsIn(tools, root);
                tools.SetParent(root, false);
                AnchorToRect(tools, root, screenBounds);
            }

            var font = originalTemplate._taskLabel.font;
            controls = tabs.gameObject.AddComponent<QuestControls>();
            controls.Initialize(this, tray, tools, font);
            if (visitLayout != null)
                unbindVisitApiModes = VisitApiCompatibility.BindModes(screen, visitLayout);

            FitScrollbar(tabs, scroll);
            RefreshControls();
            Plugin.ReportOpened();
        }

        private void FitScrollbar(RectTransform tabs, RectTransform scroll)
        {
            if (panel._scrollRect.verticalScrollbar?.transform is not RectTransform bar ||
                bar.parent is not RectTransform parent)
                return;

            Canvas.ForceUpdateCanvases();
            RectTransform viewport = panel._scrollRect.viewport ?? scroll;
            float listTop = Mathf.Min(BoundsIn(viewport, parent).yMax, BoundsIn(tabs, parent).yMin);
            Rect bounds = BoundsIn(bar, parent);
            if (listTop >= bounds.yMax - 0.5f || listTop <= bounds.yMin)
                return;

            moved.Add(new NativeRect(bar));
            bar.offsetMax += Vector2.up * (listTop - bounds.yMax);
        }

        private void MoveDownForTabs(RectTransform sort, RectTransform scroll, float shift)
        {
            if (!sort.IsChildOf(scroll))
            {
                moved.Add(new NativeRect(sort));
                if (scroll.IsChildOf(sort))
                    sort.offsetMax += Vector2.down * shift;
                else
                    sort.anchoredPosition += Vector2.down * shift;
            }

            if (!scroll.IsChildOf(sort))
            {
                moved.Add(new NativeRect(scroll));
                scroll.offsetMax += Vector2.down * shift;
            }
        }

        private float RightEdgeOfModes(RectTransform parent)
        {
            var first = (RectTransform)screen._defaultQuestsToggleSpawner.transform;
            var second = (RectTransform)screen._dailyQuestsToggleSpawner.transform;
            return Mathf.Max(BoundsIn(first, parent).xMax, BoundsIn(second, parent).xMax);
        }

        private void PrepareSortHeader(RectTransform sort)
        {
            var sortCells = Own(QuestUi.Rect(sort, "Quest sort columns"));
            QuestUi.IgnoreLayout(sortCells);
            QuestUi.Fill(sortCells);
            foreach (var pair in panel._questsSortPanel._buttons)
            {
                var rect = pair.Value.RectTransform;
                moved.Add(new NativeRect(rect));
                rect.SetParent(sortCells, false);
                headers.Add(pair.Key, rect);
                if (pair.Key != EQuestsSortType.Trader)
                    continue;

                foreach (var label in rect.GetComponentsInChildren<TMP_Text>(true))
                {
                    bool wrap = label.enableWordWrapping;
                    bool autoSize = label.enableAutoSizing;
                    float fontSize = label.fontSize;
                    float minSize = label.fontSizeMin;
                    float maxSize = label.fontSizeMax;
                    var overflow = label.overflowMode;
                    restoreText.Add(() =>
                    {
                        if (label == null)
                            return;
                        label.enableWordWrapping = wrap;
                        label.enableAutoSizing = autoSize;
                        label.fontSize = fontSize;
                        label.fontSizeMin = minSize;
                        label.fontSizeMax = maxSize;
                        label.overflowMode = overflow;
                    });
                    label.enableWordWrapping = false;
                    label.enableAutoSizing = true;
                    label.fontSizeMin = 11;
                    label.fontSizeMax = fontSize;
                    label.overflowMode = TextOverflowModes.Ellipsis;
                }
            }
            PlaceHeaders();
        }

        private void PlaceHeaders()
        {
            bool showTrader = trader == null;
            foreach (var pair in headers)
            {
                var range = pair.Key switch
                {
                    EQuestsSortType.Trader => (0.023f, showTrader ? 0.075f : 0.023f),
                    EQuestsSortType.Type => (showTrader ? 0.075f : 0.025f, showTrader ? 0.13f : 0.08f),
                    EQuestsSortType.Task => (showTrader ? 0.13f : 0.08f, 0.60f),
                    EQuestsSortType.Location => (0.60f, 0.73f),
                    EQuestsSortType.Status => (0.73f, 0.86f),
                    EQuestsSortType.Progress => (0.86f, 1f),
                    _ => (0f, 1f)
                };

                QuestUi.Box(pair.Value, new Vector2(range.Item1, 0), new Vector2(range.Item2, 1), Vector2.zero, Vector2.zero);
                if (pair.Key == EQuestsSortType.Trader)
                    pair.Value.localScale = showTrader ? Vector3.one : Vector3.zero;
            }
        }

        internal void SetNativeFilter(Func<Quest, bool> filter)
        {
            if (nativeFilter != null && !nativeFilter.Equals(filter))
            {
                query = Array.Empty<string>();
                trader = null;
                location = null;
                status = null;
                refreshAt = -1;
                controls?.ResetForMode();
            }
            nativeFilter = filter;
        }

        internal List<Quest> Filter(List<Quest> quests)
        {
            available = quests;
            if (trader != null && !quests.Any(quest => quest.Template.TraderId == trader))
                trader = null;
            if (location != null && !quests.Any(quest => questLocations.Matches(quest, location)))
                location = null;
            if (status != null && !quests.Any(quest => quest.QuestStatus == status))
                status = null;

            if (showsTraderColumn != (trader == null))
            {
                showsTraderColumn = trader == null;
                rowStyle?.SetTraderColumn(showsTraderColumn);
                PlaceHeaders();
            }
            List<Quest> matching = query.Length == 0 && trader == null && location == null && status == null
                ? quests : quests.Where(Matches).ToList();
            if (emptyLabel != null && matching.Count == 0)
                emptyLabel.text = quests.Count > 0 ? QuestLocale.Get("no_matching_tasks") :
                    nativeFilter?.Method.Name == "IsDailyQuest" ? QuestLocale.Get("no_operational_tasks") :
                    nativeEmptyLabel;
            RefreshControls();
            return matching;
        }

        private bool Matches(Quest quest)
        {
            if (trader != null && trader != quest.Template.TraderId || location != null && !questLocations.Matches(quest, location) ||
                status != null && status != quest.QuestStatus)
                return false;
            if (query.Length == 0)
                return true;

            string name = quest.Template.Name;
            foreach (string word in query)
                if (!Contains(name, word) && !(SearchDescription && Contains(quest.Description, word)) &&
                    !(SearchObjectives && Contains(ObjectiveText(quest), word)))
                    return false;
            return true;
        }

        private string ObjectiveText(Quest quest)
        {
            if (!searchObjectives.TryGetValue(quest, out string text))
                searchObjectives[quest] = text = QuestText.SearchObjectives(quest);
            return text;
        }

        private static bool Contains(string? text, string word) =>
            text != null && text.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0;

        internal IEnumerable<string> LocationsFor(Quest quest) => questLocations.ForQuest(quest);

        private void RefreshControls() => controls?.UpdateOptions(available, trader, location, status);

        internal void Search(string value)
        {
            query = value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            refreshAt = Time.unscaledTime + 0.16f;
        }

        internal void SetSearchField(QuestSearchField field, bool enabled)
        {
            if (field == QuestSearchField.Description)
                SearchDescription = enabled;
            else
                SearchObjectives = enabled;
            if (query.Length > 0)
                Apply();
        }

        internal void ClearSearch()
        {
            SearchDescription = false;
            SearchObjectives = false;
            query = Array.Empty<string>();
            Apply();
        }

        internal bool Includes(Quest quest, Func<Quest, bool> standard)
        {
            if (quest.Template == null)
                return false;
            EQuestStatus state = quest.QuestStatus;
            if (QuestText.IsLocked(state))
                return !hideLocked.Value && (quest.IsVisible || state == EQuestStatus.AvailableAfter);
            if (state == EQuestStatus.Success)
                return !hideCompleted.Value && quest.IsVisible;
            if (state == EQuestStatus.AvailableForStart)
                return quest.IsVisible && (showInPersonOffers || !TraderOrder.RequiresMeeting(quest.Template.TraderId));
            return standard(quest);
        }

        private ConfigEntry<bool> CategorySetting(QuestCategory category) =>
            category == QuestCategory.Locked ? hideLocked : hideCompleted;

        internal bool IsHidden(QuestCategory category) => CategorySetting(category).Value;

        internal void SetCategoryHidden(QuestCategory category, bool hidden)
        {
            CategorySetting(category).Value = hidden;
            Apply();
        }

        internal void SetTrader(string? value)
        {
            if (trader == value)
                return;
            trader = value;
            Apply();
        }

        internal void SetLocation(string? value)
        {
            if (location == value)
                return;
            location = value;
            Apply();
        }

        internal void SetStatus(EQuestStatus? value)
        {
            if (status == value)
                return;
            status = value;
            Apply();
        }

        internal void Tick()
        {
            if (refreshAt >= 0 && Time.unscaledTime >= refreshAt)
                Apply();
            if (restoreQuestId == null)
                return;

            foreach (var row in panel._notesTaskContent.GetComponentsInChildren<CompactQuestRow>(false))
            {
                if (row.BoundQuest?.Id != restoreQuestId)
                    continue;
                restoreQuestId = null;
                var toggle = row.GetComponent<Toggle>();
                if (toggle != null)
                    toggle.isOn = true;
                return;
            }
            if (Time.unscaledTime >= restoreUntil)
                restoreQuestId = null;
        }

        internal void RefreshAfterAction(string? questId)
        {
            if (disposed || nativeFilter == null || !panel.isActiveAndEnabled)
                return;
            float scroll = panel._scrollRect.verticalNormalizedPosition;
            Apply(false);
            Canvas.ForceUpdateCanvases();
            panel._scrollRect.verticalNormalizedPosition = scroll;
            restoreQuestId = questId;
            restoreUntil = Time.unscaledTime + 0.2f;
        }

        internal void CancelRestore() => restoreQuestId = null;

        private void Apply(bool resetScroll = true)
        {
            if (disposed || updating || nativeFilter == null || !panel.isActiveAndEnabled)
                return;

            refreshAt = -1;
            restoreQuestId = null;
            updating = true;
            try
            {
                panel._scrollRect.StopMovement();
                if (resetScroll)
                    panel._scrollRect.verticalNormalizedPosition = 1;
                panel.ShowQuests(nativeFilter);
            }
            catch (Exception error)
            {
                Plugin.Report(error);
            }
            finally
            {
                updating = false;
            }
        }

        internal void RebuildVanillaList()
        {
            if (nativeFilter == null || !panel.isActiveAndEnabled)
                return;
            try
            {
                panel.ShowQuests(nativeFilter);
            }
            catch (Exception error)
            {
                Plugin.Report(error);
            }
        }

        private RectTransform Own(RectTransform rect)
        {
            owned.Add(rect.gameObject);
            return rect;
        }

        private static Rect BoundsIn(RectTransform rect, RectTransform parent)
        {
            var corners = new Vector3[4];
            rect.GetWorldCorners(corners);
            Vector3 bottomLeft = parent.InverseTransformPoint(corners[0]);
            Vector3 topRight = parent.InverseTransformPoint(corners[2]);
            return Rect.MinMaxRect(bottomLeft.x, bottomLeft.y, topRight.x, topRight.y);
        }

        private static void AnchorToRect(RectTransform target, RectTransform root, Rect bounds)
        {
            Rect area = root.rect;
            if (area.width <= 0 || area.height <= 0)
                throw new InvalidOperationException("The quest screen has no layout size.");

            QuestUi.Box(target,
                new Vector2((bounds.xMin - area.xMin) / area.width, (bounds.yMin - area.yMin) / area.height),
                new Vector2((bounds.xMax - area.xMin) / area.width, (bounds.yMax - area.yMin) / area.height),
                Vector2.zero, Vector2.zero);
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            unbindVisitApiModes?.Invoke();
            controls?.Close();
            if (panel != null)
                panel._notesTaskTemplate = originalTemplate;
            if (emptyLabel != null)
                emptyLabel.text = nativeEmptyLabel;
            foreach (var restore in restoreText)
                restore();
            for (int index = moved.Count - 1; index >= 0; index--)
                moved[index].Restore();
            foreach (GameObject ownedObject in owned)
            {
                if (ownedObject == null)
                    continue;
                ownedObject.SetActive(false);
                Object.Destroy(ownedObject);
            }
        }

    }
}
