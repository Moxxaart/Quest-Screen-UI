using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenUI
{
    internal static class QuestFilterSkin
    {
        internal static readonly Color Border = new Color(0.24f, 0.34f, 0.39f, 0.95f);
        internal static readonly Color Fill = new Color(0.066f, 0.103f, 0.123f, 0.97f);
        internal static readonly Color ActiveBorder = new Color(0.41f, 0.65f, 0.74f);
        internal static readonly Color ActiveFill = new Color(0.15f, 0.27f, 0.32f);

        private static Sprite? rounded;

        internal static Image Rounded(RectTransform rect, Color color, bool raycast = false)
        {
            if (rounded == null)
                rounded = CreateRoundedSprite();

            var image = QuestUi.Background(rect, color, raycast);
            image.sprite = rounded;
            image.type = Image.Type.Sliced;
            return image;
        }

        internal static Image Surface(RectTransform rect, Color fill, bool raycast, out Image border)
        {
            border = Rounded(rect, Border, raycast);
            var face = QuestUi.Rect(rect, "Fill");
            QuestUi.Fill(face, 1);
            return Rounded(face, fill);
        }

        internal static void ConfigureInteraction(Selectable control, Graphic target)
        {
            control.targetGraphic = target;
            control.transition = Selectable.Transition.ColorTint;
            var colors = control.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.21f, 1.21f, 1.21f);
            colors.pressedColor = new Color(0.82f, 0.89f, 0.91f);
            colors.selectedColor = new Color(1.12f, 1.12f, 1.12f);
            colors.colorMultiplier = 1;
            colors.fadeDuration = 0.08f;
            control.colors = colors;
        }

        internal static void Stroke(RectTransform parent, Vector2 start, Vector2 end, float weight, Color color)
        {
            var rect = QuestUi.Rect(parent, "Icon stroke");
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = (start + end) * 0.5f;
            Vector2 direction = end - start;
            rect.sizeDelta = new Vector2(direction.magnitude, weight);
            rect.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg);
            QuestUi.Background(rect, color);
        }

        private static Sprite CreateRoundedSprite()
        {
            const int size = 20;
            const float radius = 5;
            const float flatEdge = size * 0.5f - radius;
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(0, Mathf.Abs(x + 0.5f - size * 0.5f) - flatEdge);
                    float dy = Mathf.Max(0, Mathf.Abs(y + 0.5f - size * 0.5f) - flatEdge);
                    float coverage = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(255 * coverage));
                }
            }

            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Quest filter corners",
                hideFlags = HideFlags.HideAndDontSave,
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            var sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100, 0,
                SpriteMeshType.FullRect, new Vector4(6, 6, 6, 6));
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }
    }
}
