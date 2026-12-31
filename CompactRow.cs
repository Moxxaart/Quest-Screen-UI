using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace QuestScreenUI;

internal static class CompactRow
{
    private const float Height = 40;
    internal const float TraderColumnWidth = .084f;
    private const float TypeLeft = .028f + TraderColumnWidth;
    private const float ClassLeft = TypeLeft + .042f;
    private const float TitleLeft = ClassLeft + .045f;
    private const string OriginalElements = "Original quest header elements";
    internal const string HeaderName = "TaskShortInfo";
    internal const string HandoverMarker = "Handover available";
    internal const string NewQuestMarker = "New quest available";
    private static readonly Color SelectedBackground = new(.27f, .20f, .105f);
    private static readonly Color SelectedText = new(.86f, .90f, .91f);

    public readonly record struct Palette(Color Status, Color StatusBackground, Color Type);

    public static NotesTask Create(NotesTask original, RectTransform content)
    {
        if (original == null || original._taskLabel == null || original._traderAvatar == null ||
            original._progressView == null || original._favoriteButton == null)
            throw new InvalidOperationException("The task row template is missing its stock controls.");

        var row = Object.Instantiate(original, original.transform.parent, false);
        row.gameObject.SetActive(false);
        try
        {
            Style(row, content);
            return row;
        }
        catch
        {
            Object.Destroy(row.gameObject);
            throw;
        }
    }

    private static void Style(NotesTask row, RectTransform content)
    {
        var root = row.RectTransform;
        var originalChildren = new Transform[root.childCount];
        for (int index = 0; index < originalChildren.Length; index++)
            originalChildren[index] = root.GetChild(index);

        var legacy = Ui.Rect(root, OriginalElements);
        legacy.gameObject.SetActive(false);
        foreach (var child in originalChildren)
            child.SetParent(legacy, false);

        var header = Ui.Rect(root, HeaderName);
        var size = header.gameObject.AddComponent<LayoutElement>();
        size.minHeight = Height;
        size.preferredHeight = Height;
        size.flexibleHeight = 0;
        var background = Ui.Image(header, Ui.Control, true);
        row._backgroundImages.Add(background);
        var toggle = row.GetComponent<Toggle>();
        if (toggle != null)
            toggle.targetGraphic = background;

        var layout = root.GetComponent<VerticalLayoutGroup>() ?? root.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.enabled = true;
        layout.padding = new RectOffset();
        layout.spacing = 0;
        layout.childControlWidth = true;
        layout.childForceExpandWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandHeight = false;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.reverseArrangement = false;
        var fixedSize = root.GetComponent<LayoutElement>();
        if (fixedSize != null)
            fixedSize.enabled = false;
        var parentLayout = content.GetComponent<VerticalLayoutGroup>();
        var fitter = root.GetComponent<ContentSizeFitter>() ?? root.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = parentLayout != null && parentLayout.childControlHeight
            ? ContentSizeFitter.FitMode.Unconstrained : ContentSizeFitter.FitMode.PreferredSize;
        root.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, Height);

        Put(row._favoriteButton.RectTransform, header, 0, .028f, 4, 7);
        var avatar = row._traderAvatar.rectTransform;
        avatar.SetParent(header, false);
        avatar.localScale = Vector3.one;
        Ui.Box(avatar, new Vector2(.028f, 0), new Vector2(.028f, 1), new Vector2(3, 3), new Vector2(37, -3));
        row._traderAvatar.preserveAspect = true;
        Put(row._typeIcon.rectTransform, header, TypeLeft, ClassLeft, 7, 8);
        row._typeIcon.preserveAspect = true;
        if (row._tierAccessoryIcon != null)
            Put(row._tierAccessoryIcon.RectTransform, header, ClassLeft, TitleLeft, 6, 6);
        if (row.ScavBackground != null)
        {
            Put(row.ScavBackground.rectTransform, header, 0, 1, 0, 0);
            row.ScavBackground.transform.SetSiblingIndex(0);
            background.transform.SetSiblingIndex(0);
        }
        PutText(row._taskLabel, header, TitleLeft, .606f, TextAlignmentOptions.MidlineLeft, 17);
        PutText(row._locationLabel, header, .606f, .725f, TextAlignmentOptions.Center, 15);
        Put(row._statusBackground.rectTransform, header, .725f, .845f, 1, 1);
        PutText(row._statusLabel, header, .725f, .845f, TextAlignmentOptions.Center, 16);
        if (row._timerLabel != null)
            PutText(row._timerLabel, header, .53f, .606f, TextAlignmentOptions.MidlineRight, 14);
        PlaceProgress(row._progressView, header);
    }

    public static bool IsCompact(NotesTask row) => row.transform.Find(OriginalElements) != null;

    public static void Fit(NotesTask row, bool showTrader)
    {
        row._traderAvatar.gameObject.SetActive(showTrader);
        float shift = showTrader ? 0 : TraderColumnWidth;
        SetColumns(row._typeIcon.rectTransform, TypeLeft - shift, ClassLeft - shift, 7, 8);
        if (row._tierAccessoryIcon != null)
            SetColumns(row._tierAccessoryIcon.RectTransform, ClassLeft - shift, TitleLeft - shift, 6, 6);
        var title = row._taskLabel.rectTransform;
        bool showTimer = row._timerLabel != null && row._timerLabel.gameObject.activeSelf;
        SetColumns(title, TitleLeft - shift, showTimer ? .53f : .606f, 4, 0);
        var marker = title.parent.Find(HandoverMarker);
        if (marker != null)
            marker.gameObject.SetActive(false);
        var progress = row._progressView._percentages;
        string value = progress.text;
        if (!string.IsNullOrEmpty(value) && char.IsDigit(value[^1]))
            progress.text = value + "%";
    }

    internal static void ShowHandover(NotesTask row, SimpleTooltip? tooltip)
    {
        var title = row._taskLabel.rectTransform;
        var marker = title.parent.Find(HandoverMarker)?.TryCast<RectTransform>();
        if (marker == null)
        {
            marker = Ui.Rect(title.parent, HandoverMarker);
            var background = Ui.Image(marker, Color.clear, true);
            Ui.SetTooltip(marker, tooltip, ModLocale.Get("handover_available"));

            var sprite = TraderQuestAssets.HandoverIcon();
            if (sprite != null)
            {
                DrawTraderIcon(marker, sprite);
            }
            else
            {
                background.color = new Color(.17f, .30f, .26f);
                Ui.RoundCorners(background);
                DrawFallbackHandoverIcon(marker);
            }
        }

        marker.gameObject.SetActive(true);
    }

    internal static void BindNewQuest(NotesTask row, SimpleTooltip? tooltip, bool available)
    {
        var header = row._taskLabel.rectTransform.parent;
        var marker = header.Find(NewQuestMarker)?.TryCast<RectTransform>();
        if (available && marker == null && TraderQuestAssets.NewQuestIcon() is { } sprite && sprite != null)
        {
            marker = Ui.Rect(header, NewQuestMarker);
            Ui.Image(marker, Color.clear, true);
            DrawTraderIcon(marker, sprite);
        }
        if (marker != null)
        {
            marker.gameObject.SetActive(available);
            if (available)
                Ui.SetTooltip(marker, tooltip, ModLocale.Get("status_new"));
        }
    }

    private static void DrawTraderIcon(RectTransform marker, Sprite sprite)
    {
        var icon = Ui.Rect(marker, "Trader status icon");
        Ui.Fill(icon, 2);
        var image = Ui.Image(icon, Color.white);
        image.sprite = sprite;
        image.preserveAspect = true;
    }

    private static void DrawFallbackHandoverIcon(RectTransform marker)
    {
        var center = new Vector2(.5f, .5f);
        var ink = new Color(.72f, .91f, .81f);
        var tray = Ui.Rect(marker, "Tray");
        Ui.Box(tray, center, center, new Vector2(-6, -5), new Vector2(6, -3.5f));
        Ui.Image(tray, ink);
        var stem = Ui.Rect(marker, "Arrow stem");
        Ui.Box(stem, center, center, new Vector2(-.75f, -.5f), new Vector2(.75f, 6));
        Ui.Image(stem, ink);
        var head = Ui.Rect(marker, "Arrowhead");
        Ui.Box(head, center, center, new Vector2(-2.75f, -.75f), new Vector2(2.75f, 4.75f));
        head.localRotation = Quaternion.Euler(0, 0, 45);
        var left = Ui.Rect(head, "Left stroke");
        Ui.Box(left, Vector2.zero, Vector2.up, Vector2.zero, new Vector2(1.5f, 0));
        Ui.Image(left, ink);
        var right = Ui.Rect(head, "Right stroke");
        Ui.Box(right, Vector2.zero, Vector2.right, Vector2.zero, new Vector2(0, 1.5f));
        Ui.Image(right, ink);
    }

    public static Palette ReadPalette(NotesTask row) =>
        new(row._statusLabel.color, row._statusBackground.color, row._typeIcon.color);

    public static void SetSelection(NotesTask row, Palette palette, bool selected)
    {
        row._statusBackground.color = palette.StatusBackground;
        row._statusLabel.color = palette.Status;
        row._typeIcon.color = selected ? SelectedText : palette.Type;
        if (!selected)
            return;

        var header = row._taskLabel.transform.parent.GetComponent<Image>();
        if (header != null)
            header.color = SelectedBackground;
        row._taskLabel.color = SelectedText;
        row._locationLabel.color = SelectedText;
        row._progressView._percentages.color = SelectedText;
    }

    private static void PlaceProgress(QuestProgressView progress, RectTransform header)
    {
        var root = progress.RectTransform;
        Put(root, header, .845f, 1, 4, 4);
        var layout = root.GetComponent<LayoutGroup>();
        if (layout != null)
            layout.enabled = false;
        var fitter = root.GetComponent<ContentSizeFitter>();
        if (fitter != null)
            fitter.enabled = false;

        var inactive = Ui.Rect(root, "Original progress elements");
        inactive.gameObject.SetActive(false);
        while (root.childCount > 1)
            root.GetChild(0).SetParent(inactive, false);

        var rail = Ui.Rect(root, "Quest progress track");
        Ui.Box(rail, new Vector2(0, .5f), new Vector2(.68f, .5f), new Vector2(2, -4), new Vector2(-3, 4));
        Ui.Image(rail, new Color(.025f, .035f, .038f, .95f));
        progress._progress.rectTransform.SetParent(rail, false);
        Ui.Fill(progress._progress.rectTransform);
        PutText(progress._percentages, root, .68f, 1, TextAlignmentOptions.MidlineRight, 15);
    }

    private static void PutText(TMP_Text text, RectTransform parent, float left, float right,
        TextAlignmentOptions alignment, float maxFontSize)
    {
        Put(text.rectTransform, parent, left, right, 4, 0);
        text.alignment = alignment;
        text.enableWordWrapping = false;
        text.enableAutoSizing = true;
        text.fontSizeMin = 11;
        text.fontSizeMax = maxFontSize;
        text.overflowMode = TextOverflowModes.Ellipsis;
    }

    private static void Put(RectTransform rect, RectTransform parent, float left, float right, float x, float y)
    {
        rect.SetParent(parent, false);
        rect.localScale = Vector3.one;
        SetColumns(rect, left, right, x, y);
    }

    private static void SetColumns(RectTransform rect, float left, float right, float x, float y)
    {
        Ui.Box(rect, new Vector2(left, 0), new Vector2(right, 1), new Vector2(x, y), new Vector2(-x, -y));
    }
}
