using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace QuestScreenUI
{
    internal sealed class QuestCardActions : MonoBehaviour
    {
        private const float ActionHeight = 32;
        private static readonly HashSet<QuestController> InFlight = new HashSet<QuestController>();

        private readonly Dictionary<MongoID, HandoverAction> handoverButtons = new Dictionary<MongoID, HandoverAction>();
        private QuestScreenView owner = null!;
        private NotesTask row = null!;
        private CompactQuestRow? compactRow;
        private Quest quest = null!;
        private QuestController controller = null!;
        private RectTransform? actions;
        private RectTransform? actionsBackground;
        private GameObject? questActionLine;
        private Button? questAction;
        private TMP_Text? questActionLabel;
        private TMP_Text? errorLabel;
        private EQuestStatus shownStatus;
        private bool busy;

        internal void Bind(QuestScreenView owner, NotesTask row, Quest quest, QuestController controller)
        {
            Clear();
            this.owner = owner;
            owner.CancelRestore();
            this.row = row;
            compactRow = row.GetComponent<CompactQuestRow>();
            this.quest = quest;
            this.controller = controller;
            shownStatus = quest.QuestStatus;
            busy = InFlight.Contains(controller);
            UpdateQuestAction();
        }

        internal void BindObjective(QuestObjectiveView objective, Quest boundQuest, Condition condition)
        {
            if (!ReferenceEquals(quest, boundQuest))
                return;
            SuppressOriginalButton(objective);
            if (!CanUseTrader(controller, quest) || quest.QuestStatus != EQuestStatus.Started ||
                condition is not (ConditionHandoverItem or ConditionWeaponAssembly) || quest.IsConditionDone(condition))
                return;

            if (handoverButtons.TryGetValue(condition.id, out var binding))
            {
                binding.Objective = objective;
                binding.Condition = condition;
            }
            else
            {
                handoverButtons.Add(condition.id, new HandoverAction { Objective = objective, Condition = condition });
            }
            RefreshObjective(objective);
        }

        internal void RefreshObjective(QuestObjectiveView objective)
        {
            if (quest == null)
                return;
            SuppressOriginalButton(objective);
            var binding = handoverButtons.Values.FirstOrDefault(action => ReferenceEquals(action.Objective, objective));
            if (binding != null)
                UpdateHandover(binding);
        }

        private void UpdateHandover(HandoverAction action)
        {
            var objective = action.Objective;
            bool available = objective != null && objective.isActiveAndEnabled && CanHandover(action.Condition);
            if (action.Line == null)
            {
                if (objective == null || !available)
                    return;
                action.Line = AddLine("Quest handover", objective._description.text);
                action.Button = AddButton(action.Line, "action_handover", () => _ = Handover(action), out _);
            }

            action.Line.gameObject.SetActive(available);
            action.Button.interactable = available && !InFlight.Contains(controller);
            UpdateActionsVisibility();
        }

        private static void SuppressOriginalButton(QuestObjectiveView objective)
        {
            if (objective._handoverButton != null && objective._handoverButton.gameObject.activeSelf)
                objective._handoverButton.gameObject.SetActive(false);
        }

        private bool CanHandover(Condition condition)
        {
            if (quest.QuestStatus != EQuestStatus.Started || !CanUseTrader(controller, quest) ||
                !quest.ProgressCheckers.ContainsKey(condition) || quest.IsConditionDone(condition))
                return false;

            if (condition is ConditionWeaponAssembly weapon)
            {
                var inventory = controller.Profile.Inventory;
                var items = inventory.GetPlayerItems(EPlayerItems.NonQuestItemsExceptHideoutStashes);
                return Inventory.GetWeaponAssembly(items, weapon, true).Count >= weapon.value;
            }
            return condition is ConditionHandoverItem &&
                controller.CanHandoverItems(quest.Id, condition.id, partialHandover: true);
        }

        private static bool CanUseTrader(QuestController controller, Quest quest)
        {
            if (TasksPanel.InRaid() || controller.FromServer || quest.Template == null || !quest.IsVisible)
                return false;

            string id = quest.Template.TraderId;
            if (string.IsNullOrEmpty(id) || TraderOrder.RequiresMeeting(id) ||
                !controller.Profile.TryGetTraderInfo(id, out var trader) || !trader.Unlocked)
                return false;

            return !Singleton<GlobalConfiguration>.Instantiated ||
                !Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(id, out var settings) ||
                !settings.AvailableInRaid;
        }

        private void UpdateQuestAction()
        {
            string? label = shownStatus switch
            {
                EQuestStatus.AvailableForStart => "action_accept",
                EQuestStatus.AvailableForFinish => "action_complete",
                _ => null
            };
            if (label == null || !CanUseTrader(controller, quest))
            {
                if (questActionLine != null)
                {
                    questActionLine.SetActive(false);
                    UpdateActionsVisibility();
                }
                return;
            }

            if (questAction == null)
            {
                var line = AddLine("Quest action", null);
                questActionLine = line.gameObject;
                questAction = AddButton(line, label, () => _ = ChangeStatus(), out questActionLabel);
                // The panel background must render before every action row.
                line.SetSiblingIndex(actionsBackground!.GetSiblingIndex() + 1);
            }
            questActionLine!.SetActive(true);
            questActionLabel!.text = QuestLocale.Get(label);
            questAction.interactable = !busy;
            UpdateActionsVisibility();
        }

        private Task ChangeStatus()
        {
            var selected = quest;
            var questController = controller;
            EQuestStatus state = selected.QuestStatus;
            if (!CanUseTrader(questController, selected) || state != shownStatus ||
                state is not (EQuestStatus.AvailableForStart or EQuestStatus.AvailableForFinish))
                return Task.CompletedTask;

            return Run(async () =>
            {
                bool failed;
                if (state == EQuestStatus.AvailableForStart)
                    failed = (await questController.AcceptQuest(selected, runNetworkTransaction: true)).Failed;
                else
                {
                    failed = (await questController.FinishQuest(selected, runNetworkTransaction: true)).Failed;
                }
                if (failed)
                    ShowError(selected);
                else if (state == EQuestStatus.AvailableForFinish)
                {
                    try { ShowSuccessMessage(selected); }
                    catch (Exception error) { Plugin.Report(error); }
                }
                return !failed;
            });
        }

        private Task Handover(HandoverAction action)
        {
            var selected = quest;
            var objective = action.Objective;
            var condition = action.Condition;
            if (!handoverButtons.TryGetValue(condition.id, out var binding) || !ReferenceEquals(binding, action))
                return Task.CompletedTask;
            if (objective == null || !objective.isActiveAndEnabled || !CanHandover(condition))
            {
                UpdateHandover(action);
                return Task.CompletedTask;
            }

            return Run(async () =>
            {
                var checker = selected.ProgressCheckers[condition];
                double previous = checker.CurrentValue;
                await objective.QuestHandover(selected);
                return selected.QuestStatus != EQuestStatus.Started || checker.CurrentValue != previous ||
                    selected.IsConditionDone(condition);
            });
        }

        private async Task Run(Func<Task<bool>> operation)
        {
            var selected = quest;
            var questController = controller;
            var screen = owner;
            if (!isActiveAndEnabled || !questController.Quests.Any(current => ReferenceEquals(current, selected)) ||
                !InFlight.Add(questController))
                return;

            if (errorLabel != null)
            {
                errorLabel.transform.parent.gameObject.SetActive(false);
                UpdateActionsVisibility();
            }
            bool changed = false;
            try
            {
                changed = await operation();
            }
            catch (Exception error)
            {
                Plugin.Report(error);
                ShowError(selected);
            }
            finally
            {
                InFlight.Remove(questController);
            }
            if (changed)
            {
                bool keepOpen = this != null && isActiveAndEnabled && ReferenceEquals(quest, selected) &&
                    selected.QuestStatus != EQuestStatus.Success;
                screen.RefreshAfterAction(keepOpen ? selected.Id : null);
            }
        }

        private static void ShowSuccessMessage(Quest selected)
        {
            if (!string.IsNullOrWhiteSpace(selected.Template.SuccessMessageText) &&
                Singleton<GlobalConfiguration>.Instantiated &&
                Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(selected.Template.TraderId, out var trader))
                ItemUiContext.Instance?.ShowDelayTypeWindow(selected.Template.Name, selected.Template.SuccessMessageText,
                    trader.AvatarURL, 0);
        }

        private void ShowError(Quest selected)
        {
            if (this == null || !isActiveAndEnabled || !ReferenceEquals(selected, quest))
                return;
            if (errorLabel == null)
            {
                var line = AddLine("Quest action error", null);
                errorLabel = QuestUi.Label(line, row._taskLabel.font, "", 15, TextAlignmentOptions.MidlineLeft, 10);
                errorLabel.color = new Color(0.97f, 0.61f, 0.52f);
            }
            errorLabel.text = QuestLocale.Get("action_failed");
            errorLabel.transform.parent.gameObject.SetActive(true);
            UpdateActionsVisibility();
        }

        private void UpdateActionsVisibility()
        {
            if (actions != null)
                actions.gameObject.SetActive(actions.Cast<Transform>().Any(line =>
                    line != actionsBackground && line.gameObject.activeSelf));
        }

        private RectTransform AddLine(string name, string? caption)
        {
            if (actions == null)
            {
                actions = QuestUi.Rect(row.RectTransform, "Quest card actions");
                actions.SetSiblingIndex(transform.GetSiblingIndex());
                var layout = actions.gameObject.AddComponent<VerticalLayoutGroup>();
                layout.padding = new RectOffset(8, 8, 4, 4);
                layout.spacing = 3;
                layout.childControlHeight = true;
                layout.childForceExpandHeight = false;
                layout.childControlWidth = true;
                layout.childForceExpandWidth = true;
                actionsBackground = QuestUi.Rect(actions, "Quest actions background");
                QuestUi.IgnoreLayout(actionsBackground);
                QuestUi.Fill(actionsBackground);
                QuestUi.Background(actionsBackground, QuestUi.Panel);
            }
            var line = QuestUi.Rect(actions, name);
            var size = line.gameObject.AddComponent<LayoutElement>();
            size.minHeight = ActionHeight;
            size.preferredHeight = ActionHeight;
            if (!string.IsNullOrWhiteSpace(caption))
            {
                var label = QuestUi.Label(line, row._taskLabel.font, caption!, 15, TextAlignmentOptions.MidlineLeft, 4);
                label.rectTransform.offsetMax = new Vector2(-151, 0);
            }
            return line;
        }

        private Button AddButton(RectTransform line, string text, Action click, out TMP_Text label)
        {
            var rect = QuestUi.Rect(line, "Quest action button");
            QuestUi.Box(rect, Vector2.right, Vector2.one, new Vector2(-142, 1), new Vector2(0, -1));
            QuestFilterSkin.Surface(rect, QuestFilterSkin.ActiveFill, true, out var border);
            var button = rect.gameObject.AddComponent<Button>();
            QuestFilterSkin.ConfigureInteraction(button, border);
            button.onClick.AddListener(() => click());
            label = QuestUi.Label(rect, row._taskLabel.font, QuestLocale.Get(text), 17);
            return button;
        }

        private void LateUpdate()
        {
            if (quest == null)
                return;
            if (row != null && transform.parent == row.transform)
            {
                var description = (RectTransform)transform;
                compactRow?.AlignHeader(description);
                if (actionsBackground != null)
                    QuestUi.MatchHorizontalEdges(actionsBackground, description);
            }
            bool isBusy = InFlight.Contains(controller);
            if (shownStatus == quest.QuestStatus && busy == isBusy)
                return;

            shownStatus = quest.QuestStatus;
            busy = isBusy;
            UpdateQuestAction();
            foreach (var action in handoverButtons.Values)
                UpdateHandover(action);
        }

        private void Clear()
        {
            if (actions != null)
            {
                actions.gameObject.SetActive(false);
                Destroy(actions.gameObject);
            }
            actions = null;
            actionsBackground = null;
            questActionLine = null;
            questAction = null;
            questActionLabel = null;
            errorLabel = null;
            handoverButtons.Clear();
        }

        private void OnDisable() => Clear();

        private sealed class HandoverAction
        {
            internal QuestObjectiveView Objective = null!;
            internal Condition Condition = null!;
            internal RectTransform? Line;
            internal Button Button = null!;
        }
    }
}
