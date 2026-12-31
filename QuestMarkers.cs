using Comfort.Common;
using EFT;
using EFT.Quests;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace QuestScreenUI;

internal sealed class QuestMarkers(bool showCollector, bool showUnlocks, QuestKeyCatalog? catalog) : IDisposable
{
    private const string CollectorName = "Collector quest marker";
    private const string UnlockName = "Quest unlock marker";
    private const string KeyName = "Quest key marker";
    private const float Width = 26;
    private static readonly string[][] RightToLeft =
        [[CompactRow.HandoverMarker, CompactRow.NewQuestMarker], [UnlockName], [KeyName], [CollectorName]];
    private static Sprite? collectorSprite;
    private static Sprite? unlockSprite;
    private static Sprite? keySprite;
    private QuestKeyMarkers? keys = catalog == null ? null : new QuestKeyMarkers(catalog);
    private readonly Dictionary<IntPtr, HoverBinding> hoverTargets = [];
    private readonly Dictionary<string, string?> questNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyList<QuestRelations.NextQuest>> visibleLinks = new(StringComparer.Ordinal);
    private QuestRelations? cachedRelations;
    private IntPtr hovered;
    private RectTransform? card;
    private Il2CppSystem.Threading.CancellationTokenSource? avatars;

    internal void Bind(NotesTask row, SimpleTooltip? tooltip, QuestRelations? relations, Quest? quest)
    {
        var title = row._taskLabel.rectTransform;
        var header = title.parent;
        string? questId = quest?.Template?.Id;
        bool required = showCollector && questId != null && relations?.RequiredForCollector(questId) == true;
        bool alternative = showCollector && questId != null && relations?.CanHelpCollector(questId) == true;
        var related = showUnlocks && questId != null && relations != null ? VisibleLinks(relations, questId) : null;
        bool unlock = related is { Count: > 0 };

        var collectorMarker = header.Find(CollectorName)?.TryCast<RectTransform>();
        if (required || alternative)
        {
            collectorMarker ??= CreateMarker(CollectorName, collectorSprite ??= LoadSprite("collector-diamond"));
            var icon = collectorMarker.GetChild(0).GetComponent<Image>();
            icon.color = required ? new Color(.76f, .87f, .89f) : new Color(.77f, .66f, .42f);
            Ui.SetTooltip(collectorMarker, tooltip, ModLocale.Get(required
                ? "marker_collector_description" : "marker_collector_progress"));
            collectorMarker.gameObject.SetActive(true);
        }
        else if (collectorMarker != null)
            collectorMarker.gameObject.SetActive(false);

        var unlockMarker = header.Find(UnlockName)?.TryCast<RectTransform>();
        if (unlock)
        {
            unlockMarker ??= CreateMarker(UnlockName, unlockSprite ??= LoadSprite("quest-unlocks"));
            var target = unlockMarker.gameObject.Pointer;
            if (hovered == target &&
                (!hoverTargets.TryGetValue(target, out var binding) || !ReferenceEquals(binding.Quests, related)))
                CloseCard();
            hoverTargets[target] = new HoverBinding(unlockMarker, tooltip, row._taskLabel.font, related!);
            unlockMarker.gameObject.SetActive(true);
        }
        else if (unlockMarker != null)
        {
            var target = unlockMarker.gameObject.Pointer;
            unlockMarker.gameObject.SetActive(false);
            hoverTargets.Remove(target);
            if (hovered == target)
                CloseCard();
        }

        var keyMarker = header.Find(KeyName)?.TryCast<RectTransform>();
        if (quest != null && keys?.GroupsFor(quest) is { } groups)
        {
            keyMarker ??= CreateMarker(KeyName, keySprite ??= LoadSprite("quest-key"));
            keys.Bind(keyMarker, tooltip, quest, groups);
            keyMarker.gameObject.SetActive(true);
        }
        else if (keyMarker != null)
        {
            keyMarker.gameObject.SetActive(false);
            keys?.Unbind(keyMarker);
        }

        RectTransform CreateMarker(string name, Sprite sprite)
        {
            var marker = Ui.Rect(header, name);
            Ui.Image(marker, Color.clear, true);
            var glyph = Ui.Rect(marker, "Icon");
            Ui.Fill(glyph, 3);
            var image = Ui.Image(glyph, new Color(.76f, .87f, .89f));
            image.sprite = sprite;
            image.preserveAspect = true;
            return marker;
        }
    }

    internal static void Align(NotesTask row)
    {
        var title = row._taskLabel.rectTransform;
        var anchor = new Vector2(title.anchorMax.x, .5f);
        int reservedSlots = 0;
        for (int index = 0; index < RightToLeft.Length; index++)
        {
            foreach (string name in RightToLeft[index])
            {
                var marker = title.parent.Find(name)?.TryCast<RectTransform>();
                if (marker == null || !marker.gameObject.activeSelf)
                    continue;
                float right = -index * Width - 2;
                Ui.Box(marker, anchor, anchor, new Vector2(right - Width, -Width / 2), new Vector2(right, Width / 2));
                reservedSlots = index + 1;
            }
        }
        float reserved = reservedSlots == 0 ? 0 : reservedSlots * Width + 4;
        title.offsetMax = new Vector2(-reserved, title.offsetMax.y);
    }

    private IReadOnlyList<QuestRelations.NextQuest> VisibleLinks(QuestRelations relations, string id)
    {
        if (!ReferenceEquals(cachedRelations, relations))
        {
            cachedRelations = relations;
            questNames.Clear();
            visibleLinks.Clear();
        }
        if (!visibleLinks.TryGetValue(id, out var links))
            visibleLinks[id] = links = relations.VisibleAfter(id, quest => QuestName(quest) != null);
        return links;
    }

    internal void Update(QuestController? controller)
    {
        try
        {
            keys?.Update(controller);
        }
        catch (Exception error)
        {
            keys?.Dispose();
            keys = null;
            Plugin.Report(error);
        }
        UpdateHover(controller);
    }

    internal void RefreshKeyProgress() => keys?.RefreshProgress();

    private void UpdateHover(QuestController? controller)
    {
        if (hoverTargets.Count == 0)
            return;

        // Reuse the UI module's hit from this frame. It already accounts for overlays and scroll masks.
        var module = EventSystem.current?.currentInputModule?.TryCast<PointerInputModule>();
        var pointer = module?.GetLastPointerEventData(PointerInputModule.kMouseLeftId);
        var target = pointer?.pointerCurrentRaycast.gameObject;
        if (target == null || pointer == null || !hoverTargets.TryGetValue(target.Pointer, out var binding) ||
            binding.Marker == null || !binding.Marker.gameObject.activeInHierarchy)
        {
            if (hovered != IntPtr.Zero)
                CloseCard();
            return;
        }
        if (hovered == target.Pointer)
            return;

        CloseCard();
        hovered = target.Pointer;
        try
        {
            Show(binding, pointer, controller?.Profile?.ProfileVariables);
        }
        catch (Exception error)
        {
            CloseCard();
            hovered = target.Pointer;
            Plugin.Report(error);
        }
    }

    private void Show(HoverBinding binding, PointerEventData pointer, ProfileVariablesStorage? variables)
    {
        var canvas = binding.StockTooltip?.GetComponentInParent<Canvas>(true)?.rootCanvas;
        if (canvas == null || !canvas.isActiveAndEnabled)
            canvas = binding.Marker.GetComponentInParent<Canvas>()?.rootCanvas;
        var root = canvas?.transform.TryCast<RectTransform>();
        var camera = canvas?.renderMode == RenderMode.ScreenSpaceOverlay
            ? null : canvas?.worldCamera ?? pointer.enterEventCamera;
        if (root == null || !RectTransformUtility.ScreenPointToLocalPointInRectangle(root, pointer.position, camera,
            out var position))
            return;

        var bounds = root.rect;
        if (bounds.width < 150 || bounds.height < 100)
            return;

        var font = binding.Font;
        avatars = new Il2CppSystem.Threading.CancellationTokenSource();
        card = Ui.Rect(root, "Next quests tooltip");
        Ui.RoundCorners(Ui.Image(card, new Color(.19f, .28f, .32f)));
        var body = Ui.Rect(card, "Tooltip panel");
        Ui.Fill(body, 1);
        Ui.RoundCorners(Ui.Image(body, new Color(.036f, .058f, .071f, .99f)));
        var title = Ui.Label(body, font, ModLocale.Get("marker_unlocks"), 16);
        title.color = new Color(.54f, .76f, .81f);
        title.alignment = TextAlignmentOptions.MidlineLeft;
        PlaceFromTop(title.rectTransform, 6, 0, 29);

        var quests = binding.Quests
            .Select(next => (next.Quest.Trader, next.Kind, next.ThroughHidden, Name: RelatedName(next),
                Progress: ProgressLines(next, variables)))
            .OrderBy(entry => entry.Kind)
            .ThenBy(entry => entry.ThroughHidden)
            .ThenBy(entry => entry.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
        const float rowHeight = 27;
        const float lineHeight = 17;
        const float rowGap = 3;
        float width = Mathf.Max(200, title.GetPreferredValues(title.text).x + 24);
        foreach (var entry in quests)
        {
            width = Mathf.Max(width, title.GetPreferredValues(entry.Name).x + 60);
            foreach (string line in entry.Progress)
                width = Mathf.Max(width, title.GetPreferredValues(line).x + 60);
        }
        width = Mathf.Min(445, Mathf.Min(width, bounds.width - 16));

        float bottom = 29;
        int visible = 0;
        foreach (var quest in quests)
        {
            float heightWithProgress = rowHeight + quest.Progress.Length * lineHeight;
            if (bottom + heightWithProgress > bounds.height - 48)
                break;
            var row = Ui.Rect(body, "Next quest");
            PlaceFromTop(row, 9, bottom, heightWithProgress);
            Ui.Image(row, new Color(.074f, .108f, .124f));
            var portrait = Ui.Rect(row, "Trader portrait");
            Ui.Box(portrait, Vector2.up, Vector2.up, new Vector2(3, -25), new Vector2(26, -2));
            var image = Ui.Image(portrait, Color.clear);
            image.preserveAspect = true;
            if (QuestPanel.TraderName(quest.Trader) != quest.Trader && Singleton<GlobalConfiguration>.Instantiated &&
                Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(quest.Trader, out var settings))
                settings.GetAndAssignAvatar(image, avatars.Token, true);

            AddLabel(quest.Name, 15, 0, rowHeight);
            for (int index = 0; index < quest.Progress.Length; index++)
                AddLabel(quest.Progress[index], 13, rowHeight - 2 + index * lineHeight, lineHeight)
                    .color = new Color(.63f, .76f, .79f);
            bottom += heightWithProgress + rowGap;
            visible++;

            TMP_Text AddLabel(string text, float size, float top, float height)
            {
                var label = Ui.Label(row, font, text, size);
                label.alignment = TextAlignmentOptions.MidlineLeft;
                Ui.Box(label.rectTransform, Vector2.up, Vector2.one, new Vector2(32, -top - height),
                    new Vector2(-5, -top));
                return label;
            }
        }

        float height = bottom + 6;
        if (visible < quests.Length)
        {
            var more = Ui.Label(body, font, string.Format(ModLocale.Get("marker_more"), quests.Length - visible), 14);
            more.alignment = TextAlignmentOptions.MidlineLeft;
            PlaceFromTop(more.rectTransform, 6, height - 6, 22);
            height += 22;
        }

        float x = position.x + 16;
        if (x + width > bounds.xMax - 8)
            x = position.x - width - 12;
        x = Mathf.Clamp(x, bounds.xMin + 8, bounds.xMax - width - 8);
        float y = position.y - height - 16;
        if (y < bounds.yMin + 8)
            y = position.y + 12;
        y = Mathf.Clamp(y, bounds.yMin + 8, bounds.yMax - height - 8);
        var lower = new Vector2(x - bounds.xMin, y - bounds.yMin);
        Ui.Box(card, Vector2.zero, Vector2.zero, lower, lower + new Vector2(width, height));
        card.SetAsLastSibling();
    }

    public void Dispose()
    {
        keys?.Dispose();
        CloseCard();
        hoverTargets.Clear();
    }

    private void CloseCard()
    {
        hovered = IntPtr.Zero;
        if (card != null)
        {
            card.gameObject.SetActive(false);
            Object.Destroy(card.gameObject);
            card = null;
        }
        avatars?.Cancel();
        avatars?.Dispose();
        avatars = null;
    }

    private string RelatedName(QuestRelations.NextQuest related)
    {
        string name = QuestName(related.Quest)!;
        if (related.ThroughHidden)
            name = string.Format(ModLocale.Get("marker_unlocks_hidden_stage"), name);
        return related.Kind switch
        {
            QuestRelations.RelationKind.TraderUnlock => string.Format(ModLocale.Get("marker_unlocks_trader"), name),
            _ => name
        };
    }

    private static string[] ProgressLines(QuestRelations.NextQuest related, ProfileVariablesStorage? variables)
    {
        if (related.Kind != QuestRelations.RelationKind.GroupProgress || related.Counters is not { Length: > 0 })
            return [];

        return related.Counters.Select(counter =>
        {
            var key = new MongoID(counter.Id);
            if (variables == null || variables._profileVariables?.ContainsKey(key) != true)
                return string.Format(ModLocale.Get("marker_group_needed"), counter.Threshold);
            int current = Math.Max(0, variables.GetVariableValue(key));
            if (!counter.Exact)
                current = Math.Min(current, counter.Threshold);
            return string.Format(ModLocale.Get("marker_group_progress"), current, counter.Threshold);
        }).ToArray();
    }

    private string? QuestName(QuestRelations.Entry entry)
    {
        if (questNames.TryGetValue(entry.Id, out var cached))
            return cached;

        string key = entry.Id + " name";
        string language = ModLocale.Language;
        var names = entry.Names;
        string? name = ReadTranslation(entry.NameKey) ?? ReadTranslation(key) ??
            names?.GetValueOrDefault(language) ??
            names?.GetValueOrDefault(language.Split('-')[0]) ?? names?.GetValueOrDefault("en");
        if (name == null && !entry.NameKey.StartsWith(entry.Id, StringComparison.OrdinalIgnoreCase))
            name = string.IsNullOrWhiteSpace(entry.NameKey) ? null : entry.NameKey;
        questNames[entry.Id] = name;
        return name;

        string? ReadTranslation(string localeKey)
        {
            string label = LocalizationExtensions.Localized(localeKey, "");
            return string.IsNullOrWhiteSpace(label) || label == localeKey ||
                label.StartsWith(entry.Id, StringComparison.OrdinalIgnoreCase) ? null : label;
        }
    }

    private static void PlaceFromTop(RectTransform rect, float inset, float top, float height) =>
        Ui.Box(rect, Vector2.up, Vector2.one, new Vector2(inset, -top - height), new Vector2(-inset, -top));

    private static Sprite LoadSprite(string name)
    {
        using var resource = typeof(QuestMarkers).Assembly.GetManifestResourceStream($"QuestScreenUI.assets.{name}.png")
            ?? throw new InvalidDataException($"Missing quest marker sprite: {name}.");
        using var buffer = new MemoryStream();
        resource.CopyTo(buffer);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false)
        {
            name = name,
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp
        };
        if (!ImageConversion.LoadImage(texture, buffer.ToArray(), true))
        {
            Object.Destroy(texture);
            throw new InvalidDataException($"Invalid quest marker sprite: {name}.");
        }

        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(.5f, .5f),
            100, 0, SpriteMeshType.FullRect);
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }
    private sealed record HoverBinding(RectTransform Marker, SimpleTooltip? StockTooltip, TMP_FontAsset Font,
        IReadOnlyList<QuestRelations.NextQuest> Quests);
}
