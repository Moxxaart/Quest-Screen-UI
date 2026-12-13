using System;
using EFT.Quests;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace QuestScreenUI
{
    internal static class VisitApiCompatibility
    {
        internal const string PluginId = "com.sora.visitapi";

        internal static Transform? FindLayout(TasksPanel panel)
        {
            var parent = panel.transform.parent;
            return parent != null && parent.name == "VisitAPI.TasksPart" ? parent : null;
        }

        internal static Action? BindModes(TasksScreen screen, Transform layout)
        {
            var regular = layout.Find("QuestTypeGroup/RegularQuestToggleSpawner/RegularQuestToggle")?.GetComponent<Toggle>();
            var daily = layout.Find("QuestTypeGroup/DailyQuestsToggleSpawner/DailyQuestsToggle")?.GetComponent<Toggle>();
            var nativeMode = AccessTools.DeclaredField(typeof(TasksScreen), "_questsAdditionalFilter");
            if (regular == null || daily == null || nativeMode?.FieldType != typeof(Func<Quest, bool>))
                return null;

            var panel = screen._tasksPanel;
            UnityAction<bool> showRegular = selected => SelectMode(selected, TasksScreen.IsRegularQuest);
            UnityAction<bool> showDaily = selected => SelectMode(selected, TasksScreen.IsDailyQuest);
            regular.onValueChanged.AddListener(showRegular);
            daily.onValueChanged.AddListener(showDaily);

            return () =>
            {
                if (regular != null)
                    regular.onValueChanged.RemoveListener(showRegular);
                if (daily != null)
                    daily.onValueChanged.RemoveListener(showDaily);
            };

            void SelectMode(bool selected, Func<Quest, bool> filter)
            {
                if (!selected || panel == null || !panel.isActiveAndEnabled)
                    return;

                var previous = nativeMode.GetValue(screen) as Func<Quest, bool>;
                // VisitAPI's own listener often switches the mode first. Rebuild only when its hidden toggle did not fire.
                if (previous == filter)
                    return;

                nativeMode.SetValue(screen, filter);
                try
                {
                    panel.ShowQuests(filter);
                }
                catch (Exception error)
                {
                    nativeMode.SetValue(screen, previous);
                    Plugin.Report(error);
                }
            }
        }
    }
}
