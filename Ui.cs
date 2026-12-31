using EFT.UI;
using Il2CppInterop.Runtime;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenUI;

internal static class Ui
{
    internal static readonly Color Panel = new(.043f, .067f, .079f, .98f);
    internal static readonly Color Control = new(.087f, .126f, .148f, .98f);
    internal static readonly Color Selected = new(.21f, .32f, .37f, 1);
    private static readonly Color Text = new(.82f, .86f, .86f, 1);
    private static Sprite? roundedCorners;

    internal static RectTransform Rect(Transform parent, string name)
    {
        var rect = new GameObject(name, Il2CppType.Of<RectTransform>()).transform.Cast<RectTransform>();
        rect.SetParent(parent, false);
        return rect;
    }

    internal static void Box(RectTransform rect, Vector2 min, Vector2 max, Vector2 lower, Vector2 upper)
    {
        rect.anchorMin = min;
        rect.anchorMax = max;
        rect.offsetMin = lower;
        rect.offsetMax = upper;
    }

    internal static void Fill(RectTransform rect, float inset = 0) =>
        Box(rect, Vector2.zero, Vector2.one, Vector2.one * inset, Vector2.one * -inset);

    internal static Image Image(RectTransform rect, Color color, bool raycast = false)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        image.raycastTarget = raycast;
        return image;
    }

    internal static void RoundCorners(Image image)
    {
        if (roundedCorners == null)
        {
            const int size = 12;
            const float radius = 4;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distanceX = Mathf.Max(0, Mathf.Abs(x + .5f - size / 2f) - (size / 2f - radius));
                    float distanceY = Mathf.Max(0, Mathf.Abs(y + .5f - size / 2f) - (size / 2f - radius));
                    float alpha = Mathf.Clamp01(radius + .5f - Mathf.Sqrt(distanceX * distanceX + distanceY * distanceY));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255 * alpha));
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Quest Screen UI button corners",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            roundedCorners = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f),
                100, 0, SpriteMeshType.FullRect, new Vector4(5, 5, 5, 5));
            roundedCorners.hideFlags = HideFlags.HideAndDontSave;
        }

        image.sprite = roundedCorners;
        image.type = UnityEngine.UI.Image.Type.Sliced;
    }

    internal static void SetTooltip(RectTransform hit, SimpleTooltip? tooltip, string text)
    {
        if (tooltip == null)
            return;
        var area = hit.GetComponent<HoverTooltipArea>() ?? hit.gameObject.AddComponent<HoverTooltipArea>();
        area.Init(tooltip, text, true);
    }

    internal static Button Button(RectTransform rect, Action action)
    {
        var image = Image(rect, Control, true);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        UnityEngine.Events.UnityAction click = action;
        button.onClick.AddListener(click);
        return button;
    }

    internal static void SetStockButtonInteractable(DefaultUIButton button, bool interactable)
    {
        button.Interactable = interactable;
        if (button._button != null)
            button._button.Interactable = interactable;
    }

    internal static void AddStockButtonHitArea(DefaultUIButton button)
    {
        if (button._button?.transform.TryCast<RectTransform>() is not { } target)
            return;

        // The objective background otherwise routes the click to the enclosing quest toggle.
        foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
            graphic.raycastTarget = false;
        var hit = Rect(target, "Quest action hit area");
        hit.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Fill(hit);
        Image(hit, Color.clear, true);
    }

    internal static TMP_Text Label(RectTransform parent, TMP_FontAsset font, string text, float fontSize = 15)
    {
        var rect = Rect(parent, "Label");
        Box(rect, Vector2.zero, Vector2.one, new Vector2(4, 0), new Vector2(-4, 0));
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.fontSize = fontSize;
        label.text = text;
        label.alignment = TextAlignmentOptions.Center;
        label.color = Text;
        label.raycastTarget = false;
        label.richText = false;
        label.enableWordWrapping = false;
        label.overflowMode = TextOverflowModes.Ellipsis;
        return label;
    }
}
