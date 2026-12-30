using Comfort.Common;
using Diz.LanguageExtensions;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using NativeTask = Il2CppSystem.Threading.Tasks.Task;
using Object = UnityEngine.Object;

namespace QuestScreenUI;

internal sealed class QuestCardActions : IDisposable
{
    private const float LineHeight = 34;
    private static readonly Color ButtonColor = new(.18f, .30f, .36f);
    private static Operation? pending;

    private readonly QuestPanel owner;
    private readonly NotesTask row;
    private readonly NotesTaskDescriptionShort description;
    private readonly Quest quest;
    private readonly QuestController controller;
    private readonly InventoryController inventory;
    private readonly Dictionary<string, Objective> objectives = new(StringComparer.Ordinal);
    private readonly List<Button> buttons = [];
    private RectTransform? panel;
    private bool dirty = true;
    private bool errorVisible;
    private bool previousBusy;
    private EQuestStatus previousStatus;

    public QuestCardActions(QuestPanel owner, NotesTask row, NotesTaskDescriptionShort description, Quest quest)
    {
        this.owner = owner;
        this.row = row;
        this.description = description;
        this.quest = quest;
        controller = owner.Panel._questController;
        inventory = owner.Panel._inventoryController;
        foreach (var objective in description.GetComponentsInChildren<QuestObjectiveView>(true))
            Observe(objective);
    }

    public bool IsAttached => row != null && description != null &&
        description.gameObject.activeInHierarchy && description.transform.parent == row.transform &&
        row._quest?.Pointer == quest.Pointer;

    public void Observe(QuestObjectiveView view)
    {
        if (view == null || view._quest?.Pointer != quest.Pointer ||
            !view.transform.IsChildOf(description.transform) || view.Condition is not { } condition ||
            (condition.TryCast<ConditionHandoverItem>() == null && condition.TryCast<ConditionWeaponAssembly>() == null))
            return;

        string id = condition.id.ToString();
        if (!objectives.TryGetValue(id, out var binding) || binding.View.Pointer != view.Pointer)
        {
            binding?.Restore(quest);
            objectives[id] = new Objective(view, condition);
        }
        dirty = true;
    }

    public void Tick()
    {
        var status = quest.QuestStatus;
        bool busy = pending != null;
        if (dirty || status != previousStatus)
        {
            dirty = false;
            previousStatus = status;
            Build();
        }
        else if (busy != previousBusy)
        {
            foreach (var button in buttons)
                button.interactable = !busy;
        }
        previousBusy = busy;
    }

    private void Build()
    {
        ClearControls();
        bool showActions = CanUseTrader(controller, quest);
        var status = quest.QuestStatus;
        if (showActions && (status == EQuestStatus.AvailableForStart ||
            status == EQuestStatus.AvailableForFinish && !QuestController.IsAwaitingInstantFinish(quest)))
        {
            string key = status == EQuestStatus.AvailableForStart ? "action_accept" : "action_complete";
            AddLine(key, null, () => ChangeStatus(status));
        }

        foreach (var objective in objectives.Values)
        {
            if (showActions && status == EQuestStatus.Started && CanHandover(objective))
            {
                AddLine("action_handover", objective.View._description?.text, () => Handover(objective));
                objective.HideNative();
            }
            else
                objective.Restore(quest);
        }

        if (errorVisible)
            AddLine(null, ModLocale.Get("action_failed"), null);
        if (panel != null)
            LayoutRebuilder.MarkLayoutForRebuild(row.RectTransform);
    }

    internal static bool CanUseTrader(QuestController controller, Quest quest)
    {
        if (controller == null || controller.FromServer || quest == null || !quest.IsVisible ||
            quest.Template is not { } template || template.IsMainQuest || template.ServerOnly || template.DialogId.HasValue)
            return false;

        string traderId = template.TraderId;
        if (string.IsNullOrEmpty(traderId) || TraderOrder.RequiresMeeting(traderId) ||
            !controller.Profile.TryGetTraderInfo(traderId, out var trader) || !trader.Unlocked || trader.Disabled ||
            !controller.Quests.CanAcceptanceOrFinishing(template))
            return false;

        return !Singleton<GlobalConfiguration>.Instantiated ||
            !Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(traderId, out var settings) ||
            !settings.AvailableInRaid;
    }

    private bool CanHandover(Objective binding) =>
        binding.Matches(quest) && binding.View.isActiveAndEnabled &&
        !quest.IsConditionDone(binding.Condition) && binding.Condition.TryCast<ConditionItem>() is { } condition &&
        controller.CanHandoverItems(quest, condition, partialHandover: true);

    private bool CanStart() =>
        pending == null && owner.Owns(this) && IsAttached && !owner.Panel._isInRaid &&
        controller != null && owner.Panel._questController?.Pointer == controller.Pointer &&
        CanUseTrader(controller, quest) && controller.Quests.Contains(quest);

    private void ChangeStatus(EQuestStatus expected)
    {
        if (!CanStart() || quest.QuestStatus != expected ||
            expected == EQuestStatus.AvailableForFinish && QuestController.IsAwaitingInstantFinish(quest))
            return;

        Run(() =>
        {
            if (expected == EQuestStatus.AvailableForStart)
            {
                // QuestView prepares the acceptance result, then commits it through the inventory controller.
                var task = controller.AcceptQuest(quest, simulate: true);
                return new Operation(this, task, () => task.Result.Failed, () => false, false,
                    () => ExecuteAccept(task.Result));
            }

            var finish = controller.TryFinishQuestAsync(quest);
            return new Operation(this, finish, () => finish.Result.Failed, () => quest.QuestStatus != expected, true);
        });
    }

    private Operation ExecuteAccept(OperationResult<QuestAcceptResult> accepted)
    {
        var task = inventory.TryRunNetworkTransaction(accepted);
        return new Operation(this, task, () => task.Result.Failed,
            () => quest.QuestStatus != EQuestStatus.AvailableForStart, false);
    }

    private void Handover(Objective binding)
    {
        if (!CanStart() || quest.QuestStatus != EQuestStatus.Started || !CanHandover(binding) || binding.View._performingAction)
        {
            dirty = true;
            return;
        }

        Run(() =>
        {
            double value = binding.View.ConditionProgressChecker?.CurrentValue ?? 0;
            var task = binding.View.QuestHandover(quest);
            return new Operation(this, task, null, () =>
                quest.QuestStatus != EQuestStatus.Started || quest.IsConditionDone(binding.Condition) ||
                (quest.ProgressCheckers.TryGetValue(binding.Condition, out var checker) && checker.CurrentValue != value),
                false);
        });
    }

    private void Run(Func<Operation> start)
    {
        try
        {
            errorVisible = false;
            foreach (var button in buttons)
                button.interactable = false;
            pending = start();
            dirty = true;
        }
        catch (Exception error)
        {
            ReportFailure(error);
        }
    }

    internal static void PollOperation(QuestPanel? current)
    {
        var action = pending;
        if (action == null || !action.Task.IsCompleted)
            return;
        pending = null;
        var card = action.Card;
        try
        {
            if (action.Task.IsCanceled)
                return;
            if (action.Task.IsFaulted)
                throw new InvalidOperationException(action.Task.Exception?.ToString());
            if (action.Failed?.Invoke() == true)
            {
                card.ReportFailure(null);
                return;
            }
            if (action.Next != null)
            {
                pending = action.Next();
                return;
            }
            if (!action.Changed() || !ReferenceEquals(current, card.owner))
                return;

            if (action.Finish && current.Owns(card))
            {
                try { card.ShowFinishMessage(); }
                catch (Exception error) { Plugin.Report(error); }
            }
            current.RefreshAfterAction(card.quest);
        }
        catch (Exception error)
        {
            card.ReportFailure(error);
        }
        finally
        {
            card.dirty = true;
        }
    }

    private void ShowFinishMessage()
    {
        var template = quest.Template;
        if (!string.IsNullOrWhiteSpace(template.SuccessMessageText) && Singleton<GlobalConfiguration>.Instantiated &&
            Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(template.TraderId, out var trader))
            ItemUiContext.Instance?.ShowDelayTypeWindow(template.Name, template.SuccessMessageText, trader.AvatarURL, 0);
    }

    private void ReportFailure(Exception? error)
    {
        if (error != null)
            Plugin.Report(error);
        errorVisible = true;
        dirty = true;
    }

    private void AddLine(string? key, string? caption, Action? click)
    {
        if (panel == null)
        {
            panel = Ui.Rect(row.RectTransform, "Quest card actions");
            panel.SetSiblingIndex(description.transform.GetSiblingIndex());
            var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(8, 8, 3, 3);
            layout.spacing = 2;
            layout.childControlHeight = true;
            layout.childForceExpandHeight = false;
            layout.childControlWidth = true;
            layout.childForceExpandWidth = true;

            var background = Ui.Rect(panel, "Quest action background");
            background.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
            Ui.Fill(background);
            Ui.Image(background, Ui.Panel);
        }

        var line = Ui.Rect(panel, "Quest action line");
        var element = line.gameObject.AddComponent<LayoutElement>();
        element.minHeight = LineHeight;
        element.preferredHeight = LineHeight;
        if (!string.IsNullOrWhiteSpace(caption))
        {
            var label = Ui.Label(line, row._taskLabel.font, caption);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            if (click != null)
                label.rectTransform.offsetMax = new Vector2(-154, 0);
            else
                label.color = new Color(.97f, .61f, .52f);
        }
        if (key == null || click == null)
            return;

        var rect = Ui.Rect(line, "Quest action button");
        Ui.Box(rect, Vector2.right, Vector2.one, new Vector2(-144, 1), new Vector2(0, -1));
        var button = Ui.Button(rect, click);
        button.image.color = ButtonColor;
        button.interactable = pending == null;
        Ui.Label(rect, row._taskLabel.font, ModLocale.Get(key), 16);
        buttons.Add(button);
    }

    private void ClearControls()
    {
        if (panel != null)
        {
            panel.gameObject.SetActive(false);
            Object.Destroy(panel.gameObject);
            panel = null;
        }
        buttons.Clear();
    }

    public void Dispose()
    {
        ClearControls();
        foreach (var objective in objectives.Values)
            objective.Restore(quest);
        objectives.Clear();
    }

    private sealed class Objective(QuestObjectiveView view, Condition condition)
    {
        private bool suppressed;
        internal QuestObjectiveView View { get; } = view;
        internal Condition Condition { get; } = condition;

        internal bool Matches(Quest quest) => View != null && View._quest?.Pointer == quest.Pointer &&
            View.Condition?.Pointer == Condition.Pointer;

        internal void HideNative()
        {
            var button = View._handoverButton;
            if (button != null && button.gameObject.activeSelf)
            {
                button.gameObject.SetActive(false);
                suppressed = true;
            }
        }

        internal void Restore(Quest quest)
        {
            if (!suppressed)
                return;
            suppressed = false;
            if (Matches(quest) && View._handoverButton != null && quest.QuestStatus == EQuestStatus.Started &&
                !quest.IsConditionDone(Condition))
                View._handoverButton.gameObject.SetActive(true);
        }
    }

    private sealed record Operation(QuestCardActions Card, NativeTask Task, Func<bool>? Failed,
        Func<bool> Changed, bool Finish, Func<Operation>? Next = null);
}
