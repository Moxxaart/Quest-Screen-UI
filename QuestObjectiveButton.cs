using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace QuestScreenUI;

internal sealed class QuestObjectiveButton : IDisposable
{
    private const string SlotName = "Quest Screen UI objective actions";
    internal const float ButtonHeight = 30;
    private readonly RectTransform rect;
    private readonly DefaultUIButton? stock;
    private readonly Button? custom;

    internal QuestObjectiveButton(QuestObjectiveView view, TMP_FontAsset font, string caption,
        float width, Action click, DefaultUIButton? template = null)
    {
        var slot = FindSlot(view);
        rect = Ui.Rect(slot, caption);
        rect.gameObject.SetActive(false);
        rect.sizeDelta = new Vector2(width, ButtonHeight);
        var size = rect.gameObject.AddComponent<LayoutElement>();
        size.minWidth = size.preferredWidth = width;
        size.minHeight = size.preferredHeight = ButtonHeight;
        if (template != null)
        {
            stock = Object.Instantiate(template, rect, false);
            Ui.Fill(stock.RectTransform);
            stock.OnClick.RemoveAllListeners();
            stock.OnClick.AddListener(click);
            stock.SetRawText(caption, template.HeaderSize > 0 ? template.HeaderSize : 18);
            stock.gameObject.SetActive(true);
        }
        else
        {
            custom = Ui.Button(rect, click);
            Ui.Label(rect, font, caption, 15);
        }
    }

    internal void SetVisible(bool visible)
    {
        if (rect == null || rect.gameObject.activeSelf == visible)
            return;
        rect.gameObject.SetActive(visible);
        UpdateSlot(rect.parent);
    }

    internal void SetInteractable(bool value)
    {
        if (stock != null)
            stock.Interactable = value;
        if (custom != null)
            custom.interactable = value;
    }

    internal static RectTransform FindSlot(QuestObjectiveView view)
    {
        var objectiveLayout = view._description?.GetComponentInParent<HorizontalLayoutGroup>();
        bool inline = objectiveLayout != null &&
            (objectiveLayout.transform == view.transform || objectiveLayout.transform.IsChildOf(view.transform));
        var parent = inline ? objectiveLayout!.transform : view._back?.rectTransform ?? view.RectTransform;
        if (parent.Find(SlotName)?.TryCast<RectTransform>() is { } existing)
            return existing;

        var slot = Ui.Rect(parent, SlotName);
        slot.gameObject.SetActive(false);
        slot.sizeDelta = new Vector2(0, ButtonHeight);
        var layout = slot.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleRight;
        layout.spacing = 6;
        layout.childControlWidth = true;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        if (!inline)
        {
            slot.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            slot.anchorMin = slot.anchorMax = new Vector2(1, .5f);
            slot.pivot = new Vector2(1, .5f);
            slot.anchoredPosition = new Vector2(-8, 0);
        }
        if (!inline || !objectiveLayout!.childControlWidth)
            slot.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        return slot;
    }

    private static void UpdateSlot(Transform slot)
    {
        if (slot == null)
            return;

        bool occupied = false;
        for (int index = 0; index < slot.childCount; index++)
        {
            var child = slot.GetChild(index);
            occupied |= child.gameObject.activeSelf || child.name == "SkipButton";
        }
        slot.gameObject.SetActive(occupied);
        if (slot.parent?.TryCast<RectTransform>() is { } parent)
            LayoutRebuilder.MarkLayoutForRebuild(parent);
    }

    internal static void Remove(Transform button)
    {
        var slot = button.parent;
        button.gameObject.SetActive(false);
        button.SetParent(null, false);
        Object.Destroy(button.gameObject);
        UpdateSlot(slot);
        if (slot != null && slot.name == SlotName && slot.childCount == 0)
        {
            slot.SetParent(null, false);
            Object.Destroy(slot.gameObject);
        }
    }

    public void Dispose()
    {
        if (rect != null)
            Remove(rect);
    }
}
