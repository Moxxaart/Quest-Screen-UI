using System;
using EFT;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenUI
{
    internal static class QuestUi
    {
        internal static readonly Color Panel = new Color(0.043f, 0.067f, 0.079f, 0.98f);
        internal static readonly Color Control = new Color(0.087f, 0.126f, 0.148f, 0.98f);
        internal static readonly Color Chosen = new Color(0.21f, 0.32f, 0.37f, 1f);
        internal static readonly Color TextColor = new Color(0.82f, 0.86f, 0.86f, 1f);
        internal static string LocalizedName(string key, string fallback)
        {
            string localized = key.Localized();
            return string.IsNullOrWhiteSpace(localized) || localized == key ? fallback : localized;
        }

        internal static RectTransform Rect(Transform parent, string name)
        {
            var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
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

        internal static void MatchHorizontalEdges(RectTransform target, RectTransform reference)
        {
            if (!(target.parent is RectTransform parent) || reference.rect.width <= 0)
                return;

            Rect bounds = reference.rect;
            float left = parent.InverseTransformPoint(reference.TransformPoint(new Vector3(bounds.xMin, bounds.center.y))).x;
            float right = parent.InverseTransformPoint(reference.TransformPoint(new Vector3(bounds.xMax, bounds.center.y))).x;
            float leftOffset = left - parent.rect.xMin;
            float rightOffset = right - parent.rect.xMax;
            const float tolerance = 0.01f;
            if (Mathf.Abs(target.offsetMin.x - leftOffset) > tolerance)
                target.offsetMin = new Vector2(leftOffset, target.offsetMin.y);
            if (Mathf.Abs(target.offsetMax.x - rightOffset) > tolerance)
                target.offsetMax = new Vector2(rightOffset, target.offsetMax.y);
        }

        internal static void Top(RectTransform rect, float left, float top, float width, float height)
        {
            Box(rect, Vector2.up, Vector2.up, new Vector2(left, -top - height), new Vector2(left + width, -top));
        }

        internal static Image Background(RectTransform rect, Color color, bool raycast = false)
        {
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = raycast;
            return image;
        }

        internal static Button Button(RectTransform rect, Color color, Action clicked)
        {
            var image = Background(rect, color, true);
            var button = rect.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            var colors = button.colors;
            colors.highlightedColor = Color.white;
            colors.pressedColor = new Color(0.83f, 0.9f, 0.94f);
            colors.selectedColor = colors.normalColor;
            colors.colorMultiplier = 1;
            button.colors = colors;
            button.onClick.AddListener(() => clicked());
            return button;
        }

        internal static TextMeshProUGUI Label(Transform parent, TMP_FontAsset font, string text, float size = 17,
            TextAlignmentOptions alignment = TextAlignmentOptions.Center, float inset = 4)
        {
            var rect = Rect(parent, "Label");
            Box(rect, Vector2.zero, Vector2.one, new Vector2(inset, 0), new Vector2(-inset, 0));
            var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
            label.font = font;
            label.text = text;
            label.fontSize = size;
            label.alignment = alignment;
            label.color = TextColor;
            label.raycastTarget = false;
            label.richText = false;
            label.enableWordWrapping = false;
            label.overflowMode = TextOverflowModes.Ellipsis;
            return label;
        }

        internal static void IgnoreLayout(RectTransform rect)
        {
            var element = rect.GetComponent<LayoutElement>() ?? rect.gameObject.AddComponent<LayoutElement>();
            element.ignoreLayout = true;
        }
    }

    internal sealed class NativeRect
    {
        private readonly RectTransform rect;
        private readonly Transform parent;
        private readonly int sibling;
        private readonly Vector2 min;
        private readonly Vector2 max;
        private readonly Vector2 offsetMin;
        private readonly Vector2 offsetMax;
        private readonly Vector2 pivot;
        private readonly Vector3 scale;
        private readonly Quaternion rotation;
        private readonly float z;

        internal NativeRect(RectTransform rect)
        {
            this.rect = rect;
            parent = rect.parent;
            sibling = rect.GetSiblingIndex();
            min = rect.anchorMin;
            max = rect.anchorMax;
            offsetMin = rect.offsetMin;
            offsetMax = rect.offsetMax;
            pivot = rect.pivot;
            scale = rect.localScale;
            rotation = rect.localRotation;
            z = rect.anchoredPosition3D.z;
        }

        internal void Restore()
        {
            if (rect == null || parent == null)
                return;

            if (rect.parent != parent)
                rect.SetParent(parent, false);
            if (rect.GetSiblingIndex() != sibling)
                rect.SetSiblingIndex(sibling);
            rect.pivot = pivot;
            QuestUi.Box(rect, min, max, offsetMin, offsetMax);
            rect.localScale = scale;
            rect.localRotation = rotation;
            var position = rect.anchoredPosition3D;
            position.z = z;
            rect.anchoredPosition3D = position;
        }
    }
}
