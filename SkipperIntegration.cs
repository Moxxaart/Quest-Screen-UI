using System.Reflection;
using BepInEx.Unity.IL2CPP;
using EFT.Quests;
using EFT.UI;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace QuestScreenUI;

internal sealed class SkipperIntegration
{
    internal static readonly Lazy<SkipperIntegration?> Instance = new(Connect);
    private readonly Action<QuestController, Condition, Quest, QuestObjectiveView> addButton;
    private readonly FieldInfo objectiveBlock;

    private SkipperIntegration(Type patch)
    {
        const BindingFlags members = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var method = patch.GetMethod("PatchPostfix", members, null,
            [typeof(QuestController), typeof(Condition), typeof(Quest), typeof(QuestObjectiveView)], null)
            ?? throw new MissingMethodException(patch.FullName, "PatchPostfix");
        objectiveBlock = patch.GetField("LastSeenObjectivesBlock", members)
            ?? throw new MissingFieldException(patch.FullName, "LastSeenObjectivesBlock");
        addButton = method.CreateDelegate<Action<QuestController, Condition, Quest, QuestObjectiveView>>();
    }

    private static SkipperIntegration? Connect()
    {
        if (IL2CPPChainloader.Instance?.Plugins.TryGetValue("com.terkoiz.skipper", out var plugin) != true ||
            plugin?.Instance is not BasePlugin skipper)
            return null;

        try
        {
            return new SkipperIntegration(skipper.GetType().Assembly.GetType("Terkoiz.Skipper.QuestObjectiveViewPatch", true)!);
        }
        catch (Exception error)
        {
            Plugin.Report(new InvalidOperationException("Skipper quest card integration is unavailable.", error));
            return null;
        }
    }

    internal Transform? CreateButton(QuestObjectiveView view, QuestController controller, Quest quest,
        Condition condition, DefaultUIButton template)
    {
        var slot = QuestObjectiveButton.FindSlot(view);
        var proxy = Object.Instantiate(template, slot, false);
        proxy.gameObject.SetActive(false);
        Ui.SetStockButtonInteractable(proxy, true);
        int firstNewChild = slot.childCount;
        var original = view._handoverButton;
        var previousBlock = objectiveBlock.GetValue(null);
        try
        {
            // Skipper clones this reference and wires its own button, hotkey and confirmation.
            slot.gameObject.SetActive(true);
            view._handoverButton = proxy;
            addButton(controller, condition, quest, view);
            if (slot.childCount > firstNewChild && slot.GetChild(firstNewChild) is { name: "SkipButton" } button)
            {
                if (button.GetComponent<DefaultUIButton>() is { } native)
                    PrepareButton(native);
                return button;
            }
            return null;
        }
        catch
        {
            while (slot.childCount > firstNewChild)
                QuestObjectiveButton.Remove(slot.GetChild(firstNewChild));
            throw;
        }
        finally
        {
            view._handoverButton = original;
            objectiveBlock.SetValue(null, previousBlock);
            QuestObjectiveButton.Remove(proxy.transform);
        }
    }

    internal static void PrepareButton(DefaultUIButton button)
    {
        const string hitName = "Quest Screen UI Skip input";
        var rect = button.RectTransform;
        if (rect.Find(hitName) != null)
            return;

        // The trader prefab gets its height from its parent's layout. The compact slot does not size children vertically.
        var size = rect.GetComponent<LayoutElement>() ?? rect.gameObject.AddComponent<LayoutElement>();
        size.minHeight = size.preferredHeight = QuestObjectiveButton.ButtonHeight;
        rect.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, QuestObjectiveButton.ButtonHeight);
        Ui.SetStockButtonInteractable(button, true);

        foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
            graphic.raycastTarget = false;
        var hit = Ui.Rect(rect, hitName);
        hit.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        Ui.Fill(hit);
        Ui.Image(hit, Color.clear, true);
        var trigger = hit.gameObject.AddComponent<EventTrigger>();

        var animation = button._button;
        if (animation != null)
        {
            animation.enabled = true;
            if (!hit.IsChildOf(animation.transform))
            {
                Bind(EventTriggerType.PointerEnter, animation.OnPointerEnter);
                Bind(EventTriggerType.PointerExit, animation.OnPointerExit);
            }
        }

        Bind(EventTriggerType.PointerClick, pointer =>
        {
            if (pointer.button == PointerEventData.InputButton.Left && button.isActiveAndEnabled && button.Interactable)
                button.OnClick.Invoke();
        });

        var scroll = rect.GetComponentInParent<ScrollRect>();
        if (scroll != null)
        {
            Bind(EventTriggerType.Scroll, scroll.OnScroll);
            Bind(EventTriggerType.InitializePotentialDrag, scroll.OnInitializePotentialDrag);
            Bind(EventTriggerType.BeginDrag, scroll.OnBeginDrag);
            Bind(EventTriggerType.Drag, scroll.OnDrag);
            Bind(EventTriggerType.EndDrag, scroll.OnEndDrag);
        }

        void Bind(EventTriggerType type, Action<PointerEventData> action)
        {
            var entry = new EventTrigger.Entry { eventID = type, callback = new EventTrigger.TriggerEvent() };
            Action<BaseEventData> callback = data =>
            {
                if (data?.TryCast<PointerEventData>() is { } pointer)
                    action(pointer);
            };
            UnityAction<BaseEventData> listener = callback;
            entry.callback.AddListener(listener);
            trigger.triggers.Add(entry);
        }
    }

    internal void UseObjectives(GameObject root) => objectiveBlock.SetValue(null, root);

    internal void ClearObjectives(GameObject root)
    {
        if (objectiveBlock.GetValue(null) is GameObject current && current.Pointer == root.Pointer)
            objectiveBlock.SetValue(null, null);
    }
}
