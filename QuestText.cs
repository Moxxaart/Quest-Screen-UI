using System;
using System.Collections.Generic;
using System.Linq;
using EFT.Quests;

namespace QuestScreenUI
{
    internal enum QuestCategory
    {
        Locked,
        Completed
    }

    internal enum QuestSearchField
    {
        Description,
        Objectives
    }

    internal static class QuestText
    {
        internal static bool IsLocked(EQuestStatus status) =>
            status is EQuestStatus.Locked or EQuestStatus.AvailableAfter;

        internal static bool UsesPreview(EQuestStatus status) =>
            IsLocked(status) || status is EQuestStatus.AvailableForStart or EQuestStatus.Success;

        internal static string CategoryName(QuestCategory category) =>
            QuestLocale.Get(category == QuestCategory.Locked ? "hide_locked" : "hide_completed");

        internal static string StatusName(EQuestStatus status) => status switch
        {
            EQuestStatus.Started => QuestLocale.Get("status_in_progress"),
            EQuestStatus.AvailableForFinish => QuestLocale.Get("status_ready"),
            EQuestStatus.AvailableForStart => QuestLocale.Get("status_new"),
            EQuestStatus.Locked => QuestLocale.Get("status_locked"),
            EQuestStatus.AvailableAfter => QuestLocale.Get("status_waiting"),
            EQuestStatus.Success => QuestLocale.Get("status_completed"),
            EQuestStatus.MarkedAsFailed => QuestLocale.Get("status_failed"),
            _ => status.ToString()
        };

        internal static string SearchObjectives(Quest quest)
        {
            var fields = new List<string>();
            foreach (EQuestStatus phase in new[] { EQuestStatus.AvailableForStart, EQuestStatus.AvailableForFinish })
            {
                foreach (var condition in Conditions(quest, phase))
                {
                    fields.Add(Describe(condition));
                    if (condition is ConditionQuest prerequisite)
                        fields.Add(QuestUi.LocalizedName(prerequisite.target + " name", ""));
                    if (condition is ConditionItem item && item.target != null)
                    {
                        foreach (string target in item.target)
                        {
                            fields.Add(QuestUi.LocalizedName(target + " Name", ""));
                            fields.Add(QuestUi.LocalizedName(target + " ShortName", ""));
                        }
                    }
                }
            }
            return string.Join("\n", fields);
        }

        internal static IEnumerable<string> DescribeConditions(Quest quest, EQuestStatus phase) =>
            Conditions(quest, phase).Select(Describe).Where(text => !string.IsNullOrWhiteSpace(text));

        private static IEnumerable<Condition> Conditions(Quest quest, EQuestStatus phase) =>
            quest.Conditions != null && quest.Conditions.TryGetValue(phase, out var conditions) && conditions != null
                ? conditions.Where(condition => condition != null) : Enumerable.Empty<Condition>();

        private static string Describe(Condition condition)
        {
            try
            {
                var text = condition.FormattedDescription;
                return text == condition.id.ToString() ? "" : text;
            }
            catch (Exception error) when (error is ArgumentException or FormatException or
                InvalidOperationException or KeyNotFoundException or NullReferenceException)
            {
                return QuestUi.LocalizedName(condition.id.ToString(), "");
            }
        }
    }
}
