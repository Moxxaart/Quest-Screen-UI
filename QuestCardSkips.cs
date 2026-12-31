using EFT.Quests;
using EFT.UI;
using UnityEngine;

namespace QuestScreenUI;

internal sealed class QuestCardSkips(
    GameObject description, QuestController controller, Quest quest, SkipperIntegration skipper) : IDisposable
{
    private readonly Dictionary<IntPtr, Objective> objectives = [];
    private bool dirty = true;
    private EQuestStatus? previousStatus;

    internal void Observe(QuestObjectiveView view, Condition condition)
    {
        dirty = true;
        if (objectives.TryGetValue(view.Pointer, out var previous))
        {
            if (previous.Condition.Pointer == condition.Pointer)
                return;
            previous.RemoveButton();
        }
        objectives[view.Pointer] = new Objective(view, condition);
    }

    internal void Tick()
    {
        var status = quest.QuestStatus;
        if (!dirty && previousStatus == status)
            return;
        dirty = false;
        previousStatus = status;

        bool allowed = status == EQuestStatus.Started && QuestCardActions.CanUseTrader(controller, quest);
        bool hasButtons = false;
        foreach (var objective in objectives.Values)
        {
            var view = objective.View;
            if (!allowed || view == null || !view.isActiveAndEnabled || view._quest?.Pointer != quest.Pointer ||
                view.Condition?.Pointer != objective.Condition.Pointer || quest.IsConditionDone(objective.Condition) ||
                quest.ProgressCheckers?.ContainsKey(objective.Condition) != true)
            {
                objective.RemoveButton();
                continue;
            }

            if (view._handoverButton?.transform.parent?.Find("SkipButton")?.GetComponent<DefaultUIButton>() is { } native)
            {
                SkipperIntegration.PrepareButton(native);
                hasButtons = true;
                continue;
            }

            if (!objective.Attempted && TraderQuestAssets.HandoverButton() is { } template)
            {
                objective.Attempted = true;
                objective.Button = skipper.CreateButton(view, controller, quest, objective.Condition, template);
            }
            hasButtons |= objective.Button != null;
        }

        // Compact cards can have nested objective groups. Let Skipper search the whole expanded card.
        if (hasButtons)
            skipper.UseObjectives(description);
        else
            skipper.ClearObjectives(description);
    }

    public void Dispose()
    {
        foreach (var objective in objectives.Values)
            objective.RemoveButton();
        objectives.Clear();
        skipper.ClearObjectives(description);
    }

    private sealed class Objective(QuestObjectiveView view, Condition condition)
    {
        internal QuestObjectiveView View { get; } = view;
        internal Condition Condition { get; } = condition;
        internal Transform? Button { get; set; }
        internal bool Attempted { get; set; }

        internal void RemoveButton()
        {
            if (Button != null)
                QuestObjectiveButton.Remove(Button);
            Button = null;
            Attempted = false;
        }
    }
}
