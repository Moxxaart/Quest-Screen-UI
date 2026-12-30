using Comfort.Common;
using EFT;
using EFT.Quests;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace QuestScreenUI;

internal sealed class QuestToolbar : IDisposable
{
    private const float HeaderGap = 7;
    private const float SideInset = 4;
    private const float PortraitSize = 90;
    private const float ControlGap = 4;
    private const float PortraitStep = PortraitSize + ControlGap;
    private const float ArrowWidth = 32;
    private const float FilterHeight = 26;
    private const float FilterBottom = 3;
    private const float Height = PortraitSize + 6 + FilterHeight + FilterBottom;
    private const float OptionHeight = 27;
    private const int VisibleOptionCount = 8;
    private const float FilterScrollbarWidth = 8;
    private static readonly Color Frame = new Color32(49, 68, 77, 255);
    private static readonly Color ActiveFrame = new Color32(138, 178, 195, 255);
    private static readonly Color Face = new Color32(20, 33, 41, 255);
    private static readonly Color ActiveFace = new Color32(36, 57, 67, 255);
    private static readonly Color Icon = new Color32(212, 225, 229, 255);
    private static Texture2D? edgeGradient;
    private readonly QuestPanel view;
    private readonly Action refresh;
    private readonly TMP_FontAsset font;
    private readonly RectTransform scrollRect;
    private readonly Vector2 scrollMax;
    private readonly RectTransform? scrollbarRect;
    private readonly Vector2 scrollbarMax;
    private readonly RectTransform? sortRect;
    private readonly Vector2 sortPosition;
    private readonly HeaderCell? traderHeader;
    private readonly HeaderCell? typeHeader;
    private readonly HeaderCell? classHeader;
    private readonly HeaderCell? taskHeader;
    private readonly RectTransform root;
    private readonly RectTransform controls;
    private readonly Il2CppSystem.Threading.CancellationTokenSource avatars = new();
    private readonly Dictionary<string, TraderTab> traderButtons = new(StringComparer.Ordinal);
    private TraderTab allTraders = null!;
    private Image locked = null!;
    private Image completed = null!;
    private TMP_Text location = null!;
    private TMP_Text status = null!;
    private RectTransform? popup;

    private QuestToolbar(QuestPanel view, TMP_FontAsset font, Action refresh, RectTransform scroll,
        RectTransform parent)
    {
        this.view = view;
        this.font = font;
        this.refresh = refresh;
        scrollRect = scroll;
        scrollMax = scroll.offsetMax;
        var sort = view.Panel._questsSortPanel?.transform.TryCast<RectTransform>();
        var host = parent;
        if (sort != null && sort != scroll)
        {
            while (!sort.IsChildOf(host) && host.parent?.TryCast<RectTransform>() is { } ancestor)
                host = ancestor;
            if (!sort.IsChildOf(scroll) && sort.parent != null)
            {
                sortRect = sort;
                sortPosition = sort.anchoredPosition;
            }
        }
        while (!host.gameObject.activeInHierarchy && host.parent?.TryCast<RectTransform>() is { } visibleParent)
            host = visibleParent;

        var titleRegion = sort ?? scroll;
        var left = host.InverseTransformPoint(scroll.TransformPoint(new Vector3(scroll.rect.xMin, scroll.rect.yMax)));
        var right = host.InverseTransformPoint(scroll.TransformPoint(new Vector3(scroll.rect.xMax, scroll.rect.yMax)));
        float top = host.InverseTransformPoint(titleRegion.TransformPoint(new Vector3(0, titleRegion.rect.yMax))).y;
        float topOffset = top - host.rect.yMax - HeaderGap;
        root = Ui.Rect(host, "Quest Screen UI filters");
        var ignore = root.gameObject.AddComponent<LayoutElement>();
        ignore.ignoreLayout = true;
        Ui.Box(root,
            Vector2.up, Vector2.one,
            new Vector2(left.x - host.rect.xMin, topOffset - Height),
            new Vector2(right.x - host.rect.xMax, topOffset));
        Ui.Image(root, Ui.Panel, true);
        controls = Ui.Rect(root, "Aligned quest controls");
        Ui.Box(controls, Vector2.zero, Vector2.one, new Vector2(SideInset, 0), new Vector2(-SideInset, 0));
        var displacement = host.TransformVector(new Vector3(0, Height + HeaderGap));
        scroll.offsetMax = scrollMax - new Vector2(0, parent.InverseTransformVector(displacement).y);
        if (sortRect != null)
            sortRect.anchoredPosition = sortPosition - new Vector2(0, sortRect.parent.InverseTransformVector(displacement).y);

        var scrollbar = view.Panel._scrollRect.verticalScrollbar?.transform.TryCast<RectTransform>();
        if (scrollbar != null && scrollbar.parent != null && !scrollbar.IsChildOf(scroll))
        {
            scrollbarRect = scrollbar;
            scrollbarMax = scrollbar.offsetMax;
            scrollbar.offsetMax -= new Vector2(0, scrollbar.parent.InverseTransformVector(displacement).y);
        }

        var buttons = view.Panel._questsSortPanel?._buttons;
        traderHeader = CaptureHeader(EQuestsSortType.Trader);
        typeHeader = CaptureHeader(EQuestsSortType.Type);
        classHeader = CaptureHeader(EQuestsSortType.TierAccessory);
        taskHeader = CaptureHeader(EQuestsSortType.Task);

        HeaderCell? CaptureHeader(EQuestsSortType column) =>
            buttons != null && buttons.TryGetValue(column, out var button) && button != null
                ? new HeaderCell(button.RectTransform)
                : null;
    }

    public static QuestToolbar Create(QuestPanel view, TMP_FontAsset font, Action refresh)
    {
        var scroll = view.Panel._scrollRect?.transform.TryCast<RectTransform>();
        var parent = scroll?.parent?.TryCast<RectTransform>();
        if (scroll == null || parent == null || font == null)
            throw new InvalidOperationException("The task list has no compatible scroll container or font.");
        var toolbar = new QuestToolbar(view, font, refresh, scroll, parent);
        try
        {
            toolbar.Build();
            return toolbar;
        }
        catch
        {
            toolbar.Dispose();
            throw;
        }
    }

    private void Build()
    {
        BuildTraderStrip();
        locked = Checkbox(0, .23f, "hide_locked", () => { view.HideLocked = !view.HideLocked; Change(); });
        completed = Checkbox(.23f, .49f, "hide_completed", () => { view.HideCompleted = !view.HideCompleted; Change(); });
        location = Ui.Label(Filter(.49f, .745f, OpenLocations), font, "");
        status = Ui.Label(Filter(.745f, 1, OpenStatuses), font, "");
        UpdateSelection();
        UpdateColumns();
    }

    public void UpdateColumns()
    {
        bool showTrader = view.Trader == null;
        traderHeader?.Show(showTrader);
        var content = view.Panel._notesTaskContent;
        float width = showTrader ? 0 : content.rect.width * CompactRow.TraderColumnWidth;
        var shift = content.TransformVector(new Vector3(-width, 0));
        typeHeader?.Move(shift);
        classHeader?.Move(shift);
        taskHeader?.Move(shift, leftOnly: true);
    }

    private void BuildTraderStrip()
    {
        var ids = view.Traders.ToArray();
        var strip = Ui.Rect(controls, "Trader tabs");
        Ui.Box(strip, Vector2.up, Vector2.one, new Vector2(0, -PortraitSize), Vector2.zero);
        allTraders = Portrait(strip, 0, ModLocale.Get("all_traders"), null);

        var scroller = Ui.Rect(strip, "Trader portrait scroll");
        Ui.Box(scroller, Vector2.zero, Vector2.one,
            new Vector2(PortraitStep + ArrowWidth + ControlGap, 0), new Vector2(-ArrowWidth - ControlGap, 0));
        var clipping = scroller.gameObject.AddComponent<RectMask2D>();
        clipping.padding = Vector4.zero;
        Ui.Image(scroller, Color.clear, true);
        var content = Ui.Rect(scroller, "Trader portraits");
        content.pivot = new Vector2(0, .5f);
        float portraitsWidth = Mathf.Max(0, ids.Length * PortraitStep - ControlGap);
        Ui.Box(content, Vector2.zero, Vector2.up, Vector2.zero, new Vector2(portraitsWidth, 0));
        var scroll = scroller.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = scroller;
        scroll.content = content;
        scroll.horizontal = true;
        scroll.vertical = false;
        scroll.inertia = false;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 22;
        for (int index = 0; index < ids.Length; index++)
        {
            string id = ids[index];
            traderButtons.Add(id, Portrait(content, index * PortraitStep, QuestPanel.TraderName(id), id));
        }
        scroll.horizontalNormalizedPosition = 0;
        var leftFade = AddFade(scroller, right: false);
        var rightFade = AddFade(scroller, right: true);

        var left = Ui.Rect(strip, "Previous traders");
        Ui.Box(left, Vector2.zero, Vector2.up, new Vector2(PortraitStep, 0), new Vector2(PortraitStep + ArrowWidth, 0));
        var right = Ui.Rect(strip, "Next traders");
        Ui.Box(right, Vector2.right, Vector2.one, new Vector2(-ArrowWidth, 0), Vector2.zero);
        var previous = AddArrow(left, -1);
        var next = AddArrow(right, 1);
        UnityEngine.Events.UnityAction<Vector2> changed = new Action<Vector2>(_ => RefreshArrows());
        scroll.onValueChanged.AddListener(changed);
        RefreshArrows();

        void RefreshArrows()
        {
            bool hasOverflow = portraitsWidth - scroller.rect.width > 1;
            float position = scroll.horizontalNormalizedPosition;
            bool canGoBack = hasOverflow && position > .001f;
            bool canGoForward = hasOverflow && position < .999f;
            SetArrow(previous, canGoBack);
            SetArrow(next, canGoForward);
            leftFade.enabled = canGoBack;
            rightFade.enabled = canGoForward;
        }

        (Button Button, CanvasGroup Group) AddArrow(RectTransform rect, int direction)
        {
            var (button, face, _) = FramedButton(rect, () =>
            {
                float overflow = content.rect.width - scroller.rect.width;
                if (overflow > 0)
                    scroll.horizontalNormalizedPosition = Mathf.Clamp01(
                        scroll.horizontalNormalizedPosition + direction * PortraitStep * 3 / overflow);
            });
            var chevron = Ui.Rect(face, "Chevron");
            var center = new Vector2(.5f, .5f);
            Ui.Box(chevron, center, center, new Vector2(-4.5f, -4.5f), new Vector2(4.5f, 4.5f));
            chevron.localRotation = Quaternion.Euler(0, 0, direction > 0 ? -45 : 135);
            var upper = Ui.Rect(chevron, "Upper stroke");
            Ui.Box(upper, Vector2.up, Vector2.one, new Vector2(0, -2), Vector2.zero);
            Ui.Image(upper, Icon);
            var outer = Ui.Rect(chevron, "Outer stroke");
            Ui.Box(outer, Vector2.right, Vector2.one, new Vector2(-2, 0), Vector2.zero);
            Ui.Image(outer, Icon);
            return (button, rect.gameObject.AddComponent<CanvasGroup>());
        }

        static void SetArrow((Button Button, CanvasGroup Group) arrow, bool available)
        {
            arrow.Button.interactable = available;
            arrow.Group.alpha = available ? 1 : .38f;
        }
    }

    private static RawImage AddFade(RectTransform viewport, bool right)
    {
        const int width = 26;
        if (edgeGradient == null)
        {
            var pixels = new Color32[width];
            for (int x = 0; x < width; x++)
                pixels[x] = new Color32(255, 255, 255, (byte)(255 * (width - 1 - x) / (width - 1)));

            edgeGradient = new Texture2D(width, 1, TextureFormat.RGBA32, false)
            {
                name = "Quest Screen UI trader edge gradient",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            edgeGradient.SetPixels32(pixels);
            edgeGradient.Apply(false, true);
        }

        float edge = right ? 1 : 0;
        var rect = Ui.Rect(viewport, right ? "Right edge fade" : "Left edge fade");
        Ui.Box(rect, new Vector2(edge, 0), new Vector2(edge, 1),
            new Vector2(right ? -width : 0, 0), new Vector2(right ? 0 : width, 0));
        var image = rect.gameObject.AddComponent<RawImage>();
        image.texture = edgeGradient;
        image.uvRect = right ? new Rect(1, 0, -1, 1) : new Rect(0, 0, 1, 1);
        image.color = Ui.Panel;
        image.raycastTarget = false;
        return image;
    }

    private static (Button Button, RectTransform Face, Image Fill) FramedButton(RectTransform rect, Action click)
    {
        var button = Ui.Button(rect, click);
        button.image.color = Frame;
        var face = Ui.Rect(rect, "Button face");
        Ui.Fill(face, 1);
        return (button, face, Ui.Image(face, Face));
    }

    private TraderTab Portrait(RectTransform parent, float left, string name, string? trader)
    {
        var rect = Ui.Rect(parent, "Trader tab");
        Ui.Box(rect, Vector2.up, Vector2.up, new Vector2(left, -PortraitSize), new Vector2(left + PortraitSize, 0));
        var (button, face, fill) = FramedButton(rect, () =>
        {
            if (view.Trader == trader)
                return;
            view.Trader = trader;
            Change();
        });
        if (trader == null)
        {
            var center = new Vector2(.5f, .5f);
            var grid = Ui.Rect(face, "All traders icon");
            Ui.Box(grid, center, center, new Vector2(-7, 4), new Vector2(7, 18));
            for (int index = 0; index < 4; index++)
            {
                var tile = Ui.Rect(grid, "Icon tile");
                var offset = new Vector2(index % 2 * 8, index / 2 * 8);
                Ui.Box(tile, Vector2.zero, Vector2.zero, offset, offset + new Vector2(6, 6));
                Ui.Image(tile, Icon);
            }
            var label = Ui.Label(face, font, name, 17);
            Ui.Box(label.rectTransform, new Vector2(0, .5f), new Vector2(1, .5f), new Vector2(4, -22), new Vector2(-4, 2));
        }
        else
        {
            Ui.Label(face, font, name, 15);
            if (Singleton<GlobalConfiguration>.Instantiated &&
                Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(trader, out var settings))
            {
                var icon = Ui.Rect(face, "Trader portrait");
                Ui.Fill(icon, 1);
                var image = Ui.Image(icon, Color.clear);
                image.preserveAspect = true;
                // The game's avatar request owns the image assignment and honors the screen lifetime.
                settings.GetAndAssignAvatar(image, avatars.Token, true);
            }

            // Sibling hit areas let the contact button keep its own hover and click behavior.
            var hit = Ui.Rect(face, "Trader name hover");
            Ui.Fill(hit);
            Ui.Image(hit, Color.clear, true);
            Ui.SetTooltip(hit, view.Tooltip, name);
        }

        var line = Ui.Rect(face, "Selected tab line");
        Ui.Box(line, Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 2));
        if (trader != null && view.HasContact(trader))
            AddContact(face, trader);
        return new TraderTab(button, fill, Ui.Image(line, ActiveFrame));
    }

    private void AddContact(RectTransform portrait, string trader)
    {
        var rect = Ui.Rect(portrait, "Contact trader");
        Ui.Box(rect, Vector2.right, Vector2.right, new Vector2(-29, 4), new Vector2(-4, 28));
        var (button, face, fill) = FramedButton(rect, () => view.Contact(trader));
        Ui.RoundCorners(button.image);
        Ui.RoundCorners(fill);
        var center = new Vector2(.5f, .5f);
        var bubble = Ui.Rect(face, "Dialogue bubble");
        Ui.Box(bubble, center, center, new Vector2(-7, -3), new Vector2(7, 6));
        Ui.Image(bubble, Icon);
        var tail = Ui.Rect(face, "Bubble tail");
        Ui.Box(tail, center, center, new Vector2(-5, -5), new Vector2(-1, -1));
        tail.localRotation = Quaternion.Euler(0, 0, 45);
        Ui.Image(tail, Icon);
        for (int index = 0; index < 3; index++)
        {
            var dot = Ui.Rect(bubble, "Dialogue dot");
            var offset = new Vector2((index - 1) * 3.4f - 1, -1);
            Ui.Box(dot, center, center, offset, offset + Vector2.one * 2);
            Ui.Image(dot, Face);
        }

        Ui.SetTooltip(rect, view.Tooltip, ModLocale.Get("trader_contact"));
    }

    private RectTransform Filter(float left, float right, Action action)
    {
        var rect = Ui.Rect(controls, "Quest filter");
        Ui.Box(rect, new Vector2(left, 0), new Vector2(right, 0),
            new Vector2(left == 0 ? 0 : ControlGap / 2, FilterBottom),
            new Vector2(right == 1 ? 0 : -ControlGap / 2, FilterBottom + FilterHeight));
        Ui.Button(rect, action);
        return rect;
    }

    private Image Checkbox(float left, float right, string label, Action action)
    {
        var rect = Filter(left, right, action);
        var border = Ui.Rect(rect, "Checkbox border");
        var leftCenter = new Vector2(0, .5f);
        Ui.Box(border, leftCenter, leftCenter, new Vector2(8, -7), new Vector2(22, 7));
        Ui.Image(border, Ui.Selected);
        var inner = Ui.Rect(border, "Checkbox interior");
        Ui.Fill(inner, 1);
        Ui.Image(inner, Ui.Panel);
        var mark = Ui.Rect(inner, "Checkbox state");
        Ui.Fill(mark, 2);
        var text = Ui.Label(rect, font, ModLocale.Get(label), 14);
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.rectTransform.offsetMin = new Vector2(29, 0);
        return Ui.Image(mark, new Color(.43f, .72f, .82f));
    }

    private void Change()
    {
        ClosePopup();
        UpdateSelection();
        refresh();
    }

    private void UpdateSelection()
    {
        allTraders.Select(view.Trader == null);
        foreach (var pair in traderButtons)
            pair.Value.Select(pair.Key == view.Trader);
        locked.enabled = view.HideLocked;
        completed.enabled = view.HideCompleted;
        location.text = (view.Location ?? ModLocale.Get("all_locations")) + " ▾";
        status.text = (view.Status.HasValue ? QuestPanel.StatusName(view.Status.Value) : ModLocale.Get("all_statuses")) + " ▾";
    }

    private void OpenLocations()
    {
        var options = view.Locations.Select<string, (string Label, string? Value)>(name => (name, name));
        OpenPopup(location.transform.parent.Cast<RectTransform>(),
            options.Prepend((ModLocale.Get("all_locations"), null)),
            id => { view.Location = id; Change(); });
    }

    private void OpenStatuses()
    {
        var options = view.Statuses.Select<EQuestStatus, (string Label, EQuestStatus? Value)>(
            value => (QuestPanel.StatusName(value), value));
        OpenPopup(status.transform.parent.Cast<RectTransform>(),
            options.Prepend((ModLocale.Get("all_statuses"), null)),
            value => { view.Status = value; Change(); });
    }

    private void OpenPopup<T>(RectTransform source, IEnumerable<(string Label, T Value)> options, Action<T> select)
    {
        ClosePopup();
        var items = options.ToArray();
        var parent = root.parent.Cast<RectTransform>();
        popup = Ui.Rect(parent, "Quest filter popup");
        popup.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Ui.Fill(popup);
        var outside = Ui.Button(popup, ClosePopup);
        outside.image.color = Color.clear;
        var menu = Ui.Rect(popup, "Filter choices");
        bool overflow = items.Length > VisibleOptionCount;
        float height = Mathf.Min(items.Length, VisibleOptionCount) * OptionHeight + 4;
        var left = popup.InverseTransformPoint(source.TransformPoint(source.rect.min));
        var right = popup.InverseTransformPoint(source.TransformPoint(new Vector3(source.rect.xMax, source.rect.yMin)));
        float top = Mathf.Clamp(left.y - 2, popup.rect.yMin + height, popup.rect.yMax);
        Ui.Box(menu, Vector2.zero, Vector2.zero,
            new Vector2(left.x - popup.rect.xMin, top - height - popup.rect.yMin),
            new Vector2(right.x - popup.rect.xMin, top - popup.rect.yMin));
        Ui.Image(menu, Ui.Panel, true);
        var viewport = Ui.Rect(menu, "Filter choices viewport");
        Ui.Box(viewport, Vector2.zero, Vector2.one, new Vector2(2, 2),
            new Vector2(overflow ? -FilterScrollbarWidth - 6 : -2, -2));
        viewport.gameObject.AddComponent<RectMask2D>();
        var content = Ui.Rect(viewport, "Filter options");
        Ui.Box(content, Vector2.up, Vector2.one, new Vector2(0, -items.Length * OptionHeight), Vector2.zero);
        var scroll = menu.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        scroll.vertical = overflow;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.scrollSensitivity = 2 * OptionHeight;
        if (overflow)
        {
            var track = Ui.Rect(menu, "Filter scrollbar");
            Ui.Box(track, Vector2.right, Vector2.one,
                new Vector2(-FilterScrollbarWidth - 2, 2), new Vector2(-2, -2));
            Ui.Image(track, Frame, true);
            var slidingArea = Ui.Rect(track, "Sliding area");
            Ui.Fill(slidingArea, 1);
            var handle = Ui.Rect(slidingArea, "Handle");
            Ui.Fill(handle);

            var scrollbar = track.gameObject.AddComponent<Scrollbar>();
            scrollbar.direction = Scrollbar.Direction.BottomToTop;
            scrollbar.targetGraphic = Ui.Image(handle, Icon, true);
            scrollbar.handleRect = handle;
            scrollbar.value = 1;
            scroll.verticalScrollbar = scrollbar;
        }
        for (int index = 0; index < items.Length; index++)
        {
            var item = items[index];
            var rect = Ui.Rect(content, "Filter option");
            Ui.Box(rect, Vector2.up, Vector2.one, new Vector2(0, -(index + 1) * OptionHeight + 1),
                new Vector2(0, -index * OptionHeight));
            Ui.Button(rect, () => select(item.Value));
            Ui.Label(rect, font, item.Label);
        }
    }

    private void ClosePopup()
    {
        if (popup == null)
            return;
        popup.gameObject.SetActive(false);
        Object.Destroy(popup.gameObject);
        popup = null;
    }

    public void Dispose()
    {
        ClosePopup();
        avatars.Cancel();
        avatars.Dispose();
        traderHeader?.Show(true);
        typeHeader?.Move(Vector3.zero);
        classHeader?.Move(Vector3.zero);
        taskHeader?.Move(Vector3.zero);
        if (scrollRect != null)
            scrollRect.offsetMax = scrollMax;
        if (sortRect != null)
            sortRect.anchoredPosition = sortPosition;
        if (scrollbarRect != null)
            scrollbarRect.offsetMax = scrollbarMax;
        if (root != null)
        {
            root.gameObject.SetActive(false);
            Object.Destroy(root.gameObject);
        }
    }

    private sealed class HeaderCell(RectTransform rect)
    {
        private readonly Vector2 left = rect.offsetMin;
        private readonly Vector2 right = rect.offsetMax;
        private readonly bool active = rect.gameObject.activeSelf;

        internal void Show(bool visible)
        {
            if (rect != null)
                rect.gameObject.SetActive(active && visible);
        }

        internal void Move(Vector3 shift, bool leftOnly = false)
        {
            if (rect == null || rect.parent == null)
                return;
            var offset = new Vector2(rect.parent.InverseTransformVector(shift).x, 0);
            rect.offsetMin = left + offset;
            rect.offsetMax = right + (leftOnly ? Vector2.zero : offset);
        }
    }

    private sealed class TraderTab(Button button, Image fill, Image line)
    {
        internal void Select(bool selected)
        {
            button.image.color = selected ? ActiveFrame : Frame;
            fill.color = selected ? ActiveFace : Face;
            line.enabled = selected;
        }
    }
}
