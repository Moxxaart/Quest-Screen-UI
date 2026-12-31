using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenUI;

internal sealed class QuestKeyMarkers : IDisposable
{
    private enum Location { Missing, Stash, Carried }

    private sealed record Marker(RectTransform Rect, Image Icon, SimpleTooltip? Tooltip, Quest Quest, QuestKeyGroup[] Groups);

    private readonly record struct Count(int All, int FoundInRaid)
    {
        internal int Matching(bool foundInRaid) => foundInRaid ? FoundInRaid : All;
    }

    private readonly Dictionary<IntPtr, Marker> markers = [];
    private readonly Dictionary<string, Count> carried = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Count> stash = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> names = new(StringComparer.Ordinal);
    private readonly QuestKeyCatalog catalog;
    private readonly Action<AddItemEventArgs> itemAdded;
    private readonly Action<RemoveItemEventArgs> itemRemoved;
    private readonly Action<RefreshItemEventArgs> itemRefreshed;
    private readonly Action profileUpdated;
    private InventoryController? inventoryController;
    private long nextRead;
    private bool ready;
    private bool progressChanged;
    private string? language;

    internal QuestKeyMarkers(QuestKeyCatalog catalog)
    {
        this.catalog = catalog;
        itemAdded = _ => Invalidate();
        itemRemoved = _ => Invalidate();
        itemRefreshed = _ => Invalidate();
        profileUpdated = Invalidate;
    }

    internal QuestKeyGroup[]? GroupsFor(Quest? quest) =>
        quest?.Template?.Id is { } id ? catalog.Get(id) : null;

    internal void Bind(RectTransform marker, SimpleTooltip? tooltip, Quest quest, QuestKeyGroup[] groups)
    {
        var binding = new Marker(marker, marker.GetChild(0).GetComponent<Image>(), tooltip, quest, groups);
        markers[marker.Pointer] = binding;
        Paint(binding);
    }

    internal void Unbind(RectTransform marker) => markers.Remove(marker.Pointer);

    internal void Update(QuestController? controller)
    {
        if (markers.Count == 0)
            return;

        var current = controller?.PlayerInventoryController;
        if (inventoryController?.Pointer != current?.Pointer)
        {
            Detach();
            inventoryController = current;
            if (current != null)
            {
                current.AddItemEvent += itemAdded;
                current.RemoveItemEvent += itemRemoved;
                current.RefreshItemEvent += itemRefreshed;
                current.OnProfileUpdate += profileUpdated;
            }
            nextRead = 0;
        }

        long now = Environment.TickCount64;
        bool languageChanged = language != ModLocale.Language;
        if (languageChanged)
        {
            names.Clear();
            language = ModLocale.Language;
        }
        if (now >= nextRead)
        {
            var inventory = current?.Inventory ?? controller?.Profile?.Inventory;
            carried.Clear();
            stash.Clear();
            if (inventory?.Equipment is { } equipment && inventory.Stash is { } stashRoot)
            {
                ReadItems(equipment, carried);
                ReadItems(stashRoot, stash);
                ready = true;
            }
            else
                ready = false;
            nextRead = ready ? long.MaxValue : now + 500;
        }
        else if (!languageChanged && !progressChanged)
            return;

        progressChanged = false;
        foreach (var marker in markers.Values)
            if (marker.Rect != null && marker.Rect.gameObject.activeInHierarchy)
                Paint(marker);
    }

    private void ReadItems(Item root, Dictionary<string, Count> counts)
    {
        foreach (var item in ItemExtensions.GetAllItems(root))
        {
            if (item == null)
                continue;
            string id = item.StringTemplateId;
            if (!catalog.KeyIds.Contains(id))
                continue;

            int amount = item.StackObjectsCount;
            var old = counts.GetValueOrDefault(id);
            counts[id] = new Count(old.All + amount, old.FoundInRaid + (item.SpawnedInSession ? amount : 0));
        }
    }

    private void Paint(Marker marker)
    {
        var quest = marker.Quest;
        bool finished = quest.QuestStatus is EQuestStatus.Success or EQuestStatus.AvailableForFinish;
        var lines = new List<string> { ModLocale.Get("key_marker_title") };
        Location? overall = null;
        foreach (var group in marker.Groups)
        {
            int quantity = finished ? 0 : Remaining(quest, group);
            if (quantity > 0 && group.AffectsColor && ready)
            {
                Location groupLocation = GetGroupLocation(group, quantity);
                if (!overall.HasValue || groupLocation < overall.Value)
                    overall = groupLocation;
            }

            string heading = ModLocale.Get(group.Kind switch
            {
                QuestKeyKind.Alternative => "key_marker_alternative",
                QuestKeyKind.Handover => "key_marker_handover",
                QuestKeyKind.HandoverAlternatives => "key_marker_handover_alternatives",
                QuestKeyKind.Plant => "key_marker_plant",
                QuestKeyKind.Optional => "key_marker_optional",
                QuestKeyKind.SpawnDependent => "key_marker_spawn_dependent",
                QuestKeyKind.Bypass => "key_marker_bypass",
                QuestKeyKind.NoKey => "key_marker_no_key",
                _ => "key_marker_required"
            });
            if (group.Optional && group.Kind != QuestKeyKind.Optional)
                heading += " · " + ModLocale.Get("key_marker_optional");
            if (quantity == 0 && group.Kind != QuestKeyKind.NoKey)
                heading += " · " + ModLocale.Get("key_marker_done");
            else if (group.Quantity > 1)
                heading += " ×" + quantity;
            if (group.FoundInRaid)
                heading += " · " + ModLocale.Get("key_marker_fir");

            lines.Add("");
            lines.Add(heading);
            if (group.Kind != QuestKeyKind.NoKey)
                foreach (string id in group.KeyIds.Distinct())
                {
                    string state = ready && quantity > 0 ? " — " + Possession(id, group.FoundInRaid) : "";
                    if (group.IssuedKeyIds.Contains(id))
                        state += " · " + ModLocale.Get("key_marker_issued");
                    lines.Add("• " + ItemName(id) + state);
                }
            if (!string.IsNullOrWhiteSpace(group.Note) && ModLocale.Get(group.Note) is { } note && note != group.Note)
                lines.Add(note);
        }

        marker.Icon.color = overall switch
        {
            Location.Carried => new Color(.56f, .81f, .53f),
            Location.Stash => new Color(.90f, .75f, .41f),
            Location.Missing => new Color(.88f, .47f, .43f),
            _ => new Color(.68f, .78f, .80f)
        };
        Ui.SetTooltip(marker.Rect, marker.Tooltip, string.Join("\n", lines));
    }

    private static int Remaining(Quest quest, QuestKeyGroup group)
    {
        if (quest.QuestStatus != EQuestStatus.Started || group.ObjectiveIds.Length == 0 ||
            quest.NecessaryConditions is not { } conditions)
            return group.Quantity;

        int remaining = group.Quantity;
        int matched = 0;
        int complete = 0;
        foreach (var condition in conditions)
        {
            if (condition == null || !group.ObjectiveIds.Contains(condition.id.ToString()))
                continue;
            matched++;
            if (quest.CompletedConditions?.Contains(condition) == true)
                complete++;
            else if ((group.Kind is QuestKeyKind.Handover or QuestKeyKind.HandoverAlternatives) &&
                quest.ProgressCheckers?.TryGetValue(condition, out var progress) == true && progress != null)
                remaining = Math.Clamp((int)Math.Ceiling(condition.value - progress.CurrentValue), 1, group.Quantity);
        }
        return matched == group.ObjectiveIds.Length && complete == matched ? 0 : remaining;
    }

    private Location GetGroupLocation(QuestKeyGroup group, int quantity)
    {
        int onPlayer = 0;
        int inStash = 0;
        foreach (string id in group.KeyIds.Distinct())
        {
            int held = carried.GetValueOrDefault(id).Matching(group.FoundInRaid);
            int stored = stash.GetValueOrDefault(id).Matching(group.FoundInRaid);
            if (group.Kind == QuestKeyKind.Alternative)
            {
                onPlayer = Math.Max(onPlayer, held);
                inStash = Math.Max(inStash, held + stored);
            }
            else
            {
                onPlayer += held;
                inStash += held + stored;
            }
        }
        return onPlayer >= quantity ? Location.Carried :
            inStash >= quantity ? Location.Stash : Location.Missing;
    }

    private string Possession(string id, bool foundInRaid)
    {
        var onPlayer = carried.GetValueOrDefault(id);
        var inStash = stash.GetValueOrDefault(id);
        return ModLocale.Get(onPlayer.Matching(foundInRaid) > 0 ? "key_marker_carried" :
            inStash.Matching(foundInRaid) > 0 ? "key_marker_stash" :
            foundInRaid && (onPlayer.All > 0 || inStash.All > 0) ? "key_marker_not_fir" : "key_marker_missing");
    }

    private string ItemName(string id)
    {
        if (names.TryGetValue(id, out string? name))
            return name;

        string key = id + " Name";
        name = LocalizationExtensions.Localized(key, "");
        if (string.IsNullOrWhiteSpace(name) || name == key)
        {
            name = ModLocale.Get(key);
            if (name == key)
                name = id;
        }
        return names[id] = name;
    }

    private void Invalidate() => nextRead = Environment.TickCount64 + 75;

    internal void RefreshProgress() => progressChanged = true;

    private void Detach()
    {
        if (inventoryController == null)
            return;
        inventoryController.AddItemEvent -= itemAdded;
        inventoryController.RemoveItemEvent -= itemRemoved;
        inventoryController.RefreshItemEvent -= itemRefreshed;
        inventoryController.OnProfileUpdate -= profileUpdated;
        inventoryController = null;
    }

    public void Dispose()
    {
        Detach();
        foreach (var marker in markers.Values)
            if (marker.Rect != null)
                marker.Rect.gameObject.SetActive(false);
        markers.Clear();
        carried.Clear();
        stash.Clear();
        ready = false;
        progressChanged = false;
        nextRead = 0;
    }
}
