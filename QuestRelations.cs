using System;
using System.Collections.Generic;
using System.Linq;
using EFT;
using EFT.Quests;

namespace QuestScreenUI
{
    internal sealed class QuestRelations
    {
        private const string CollectorId = "5c51aac186f77432ea65c552";
        private readonly Dictionary<string, List<QuestGraphEntry>> unlocked =
            new Dictionary<string, List<QuestGraphEntry>>(StringComparer.Ordinal);
        private readonly HashSet<string> collectorChain = new HashSet<string>(StringComparer.Ordinal);

        internal QuestRelations(IEnumerable<QuestGraphEntry> entries)
        {
            var required = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var quest in entries)
            {
                if (quest == null || string.IsNullOrEmpty(quest.Id) || required.ContainsKey(quest.Id))
                    continue;
                var prerequisites = new List<string>();
                required.Add(quest.Id, prerequisites);

                foreach (var requirement in quest.Requirements ?? Array.Empty<QuestGraphRequirement>())
                {
                    if (requirement == null || string.IsNullOrEmpty(requirement.Id) || requirement.Id == quest.Id)
                        continue;
                    if (!unlocked.TryGetValue(requirement.Id, out var next))
                        unlocked[requirement.Id] = next = new List<QuestGraphEntry>();
                    if (!next.Contains(quest))
                        next.Add(quest);
                    if (requirement.RequiresSuccess)
                        prerequisites.Add(requirement.Id);
                }
            }

            var pending = new Stack<string>();
            pending.Push(CollectorId);
            while (pending.Count > 0)
            {
                string id = pending.Pop();
                if (collectorChain.Add(id) && required.TryGetValue(id, out var parents))
                    foreach (string parent in parents)
                        pending.Push(parent);
            }
            collectorChain.Remove(CollectorId);
        }

        internal bool HasUnlocks(string id) => unlocked.ContainsKey(id);

        internal IEnumerable<QuestGraphEntry> UnlockedQuests(string id) => unlocked.TryGetValue(id, out var next)
            ? next : Enumerable.Empty<QuestGraphEntry>();

        internal bool RequiredForCollector(string id) => collectorChain.Contains(id);

        internal static QuestRelations FromClient(QuestBook book)
        {
            var templates = ConditionalTemplatesStorage.Instance.GetAllProfileQuestTemplates(book.ProfileId);
            return new QuestRelations(templates.Where(quest => quest is not RepeatableQuestTemplate && book.CanProgress(quest))
                .Select(quest => new QuestGraphEntry
                {
                    Id = quest.Id,
                    Trader = quest.TraderId,
                    NameKey = quest.NameLocaleKey,
                    Requirements = ClientRequirements(quest).ToArray()
                }));
        }

        private static IEnumerable<QuestGraphRequirement> ClientRequirements(QuestTemplate quest)
        {
            if (quest.Conditions == null ||
                !quest.Conditions.TryGetValue(EQuestStatus.AvailableForStart, out var conditions) || conditions == null)
                yield break;

            foreach (var condition in conditions.OfType<ConditionQuest>())
            {
                var statuses = condition.statuses;
                bool required = condition.IsNecessary || condition.ParentId.GetValueOrDefault().Equals(default(MongoID));
                if (required && statuses != null && statuses.Contains(EQuestStatus.Success))
                    yield return new QuestGraphRequirement
                    {
                        Id = condition.target,
                        RequiresSuccess = statuses.All(status => status == EQuestStatus.Success)
                    };
            }
        }
    }
}
