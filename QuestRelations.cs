using System.Text.Json;
using EFT.Quests;

namespace QuestScreenUI;

internal sealed class QuestRelations
{
    private const string CollectorId = "5c51aac186f77432ea65c552";
    private readonly Dictionary<string, List<NextQuest>> unlocks = new(StringComparer.Ordinal);
    private readonly HashSet<string> collectorChain = new(StringComparer.Ordinal);
    private readonly HashSet<string> collectorAlternatives = new(StringComparer.Ordinal);

    internal QuestRelations(IEnumerable<Entry> entries)
    {
        var requirements = new Dictionary<string, Requirement[]>(StringComparer.Ordinal);
        foreach (var quest in entries)
        {
            requirements[quest.Id] = quest.Requirements;
            foreach (var group in quest.Requirements.Where(edge => edge.Kind < RelationKind.TraderAccess)
                .GroupBy(edge => edge.Id, StringComparer.Ordinal))
            {
                string source = group.Key;
                if (source == quest.Id)
                    continue;
                if (!unlocks.TryGetValue(source, out var followers))
                    unlocks[source] = followers = [];
                var kind = group.Min(edge => edge.Kind);
                var counters = group.Where(edge => edge.Kind == kind && edge.Counter.HasValue)
                    .Select(edge => edge.Counter!.Value).Distinct().ToArray();
                followers.Add(new NextQuest(quest, kind, Counters: counters));
            }
        }

        var pending = new Stack<string>();
        pending.Push(CollectorId);
        while (pending.TryPop(out string? id))
        {
            if (!collectorChain.Add(id) || !requirements.TryGetValue(id, out var parents))
                continue;
            foreach (var parent in parents)
                if (parent.Mandatory)
                    pending.Push(parent.Id);
        }
        foreach (string id in collectorChain)
            if (requirements.TryGetValue(id, out var parents))
                foreach (var parent in parents)
                    if (!parent.Mandatory)
                        pending.Push(parent.Id);
        while (pending.TryPop(out string? id))
        {
            if (collectorChain.Contains(id) || !collectorAlternatives.Add(id) ||
                !requirements.TryGetValue(id, out var parents))
                continue;
            foreach (var parent in parents)
                pending.Push(parent.Id);
        }
        collectorChain.Remove(CollectorId);
    }

    internal bool RequiredForCollector(string id) => collectorChain.Contains(id);
    internal bool CanHelpCollector(string id) => collectorAlternatives.Contains(id);
    internal IReadOnlyList<NextQuest> UnlockedBy(string id) =>
        unlocks.TryGetValue(id, out var followers) ? followers : [];

    internal IReadOnlyList<NextQuest> VisibleAfter(string id, Func<Entry, bool> hasName)
    {
        var result = new Dictionary<string, NextQuest>(StringComparer.Ordinal);
        var seen = new HashSet<(string Id, RelationKind Kind)>();
        var pending = new Queue<NextQuest>(UnlockedBy(id));
        while (pending.TryDequeue(out var next))
        {
            if (next.Quest.Id == id || !seen.Add((next.Quest.Id, next.Kind)))
                continue;
            if (hasName(next.Quest))
            {
                if (!result.TryGetValue(next.Quest.Id, out var previous) ||
                    previous.ThroughHidden && !next.ThroughHidden ||
                    previous.ThroughHidden == next.ThroughHidden && next.Kind < previous.Kind)
                    result[next.Quest.Id] = next;
                continue;
            }

            foreach (var child in UnlockedBy(next.Quest.Id))
            {
                var kind = next.Kind > child.Kind ? next.Kind : child.Kind;
                var counters = (next.Counters ?? []).Concat(child.Counters ?? []).Distinct().ToArray();
                pending.Enqueue(child with { Kind = kind, ThroughHidden = true, Counters = counters });
            }
        }
        return result.Values.ToArray();
    }

    internal static Dictionary<string, Entry> ReadDatabase(string path)
    {
        var entries = new Dictionary<string, Entry>(StringComparer.Ordinal);
        if (!File.Exists(path))
            return entries;

        using var file = File.OpenRead(path);
        using var data = JsonDocument.Parse(file);
        var gates = new Dictionary<string, CounterGate[]>(StringComparer.Ordinal);
        foreach (var property in data.RootElement.EnumerateObject())
        {
            var quest = property.Value;
            string id = GetString(quest, "_id") ?? property.Name;
            var requirements = new List<Requirement>();
            var counters = new List<CounterGate>();
            if (quest.TryGetProperty("conditions", out var conditions) && conditions.ValueKind == JsonValueKind.Object)
            {
                ReadConditions(conditions, "AvailableForStart", RelationKind.Completion, requirements, counters);
                ReadConditions(conditions, "AvailableForFinish", RelationKind.FinishOnly, requirements, counters);
            }

            string name = GetString(quest, "name") ?? id + " name";
            entries[id] = new Entry(id, GetString(quest, "traderId") ?? "", name, requirements.ToArray(),
                ReadNames(quest, name));
            if (counters.Count > 0)
                gates[id] = counters.ToArray();
        }

        string templates = Path.GetDirectoryName(Path.GetFullPath(path))!;
        QuestDatabaseLinks.AddServerGates(Path.Combine(templates, "..", "..", "configs", "quest.json"), entries, gates);
        LinkQuestCounters(Path.Combine(templates, "questVariables.json"), entries, gates);
        QuestDatabaseLinks.AddRewards(data.RootElement, Path.Combine(templates, "..", "traders"), entries, gates);
        return entries;
    }

    private static void ReadConditions(JsonElement conditions, string status, RelationKind kind,
        List<Requirement> requirements, List<CounterGate> counters)
    {
        if (!conditions.TryGetProperty(status, out var list) || list.ValueKind != JsonValueKind.Array)
            return;

        foreach (var condition in list.EnumerateArray())
        {
            if (!string.IsNullOrEmpty(GetString(condition, "parentId")))
                continue;

            string? type = GetString(condition, "conditionType");
            var comparison = GetString(condition, "compareMethod");
            if (type == "GlobalVariableValue" && GetString(condition, "target") is { } counter &&
                comparison is ">=" or ">" or "==" &&
                condition.TryGetProperty("value", out var amount) && amount.TryGetInt32(out int threshold))
            {
                if (comparison == ">")
                    threshold++;
                if (threshold > 0)
                    counters.Add(new CounterGate(counter, threshold, kind, comparison == "=="));
            }

            if (type != "Quest" ||
                !condition.TryGetProperty("status", out var statuses) || statuses.ValueKind != JsonValueKind.Array ||
                !statuses.EnumerateArray().Any(status => status.ValueKind == JsonValueKind.Number &&
                    status.GetInt32() == (int)EQuestStatus.Success) ||
                !condition.TryGetProperty("target", out var target))
                continue;

            string[] targets = target.ValueKind == JsonValueKind.String
                ? [target.GetString()!] : ReadIds(target).Distinct(StringComparer.Ordinal).ToArray();
            bool mandatory = targets.Length == 1 && statuses.GetArrayLength() == 1 && targets[0].Length != 0;
            foreach (string source in targets)
                if (!string.IsNullOrWhiteSpace(source))
                    requirements.Add(new Requirement(source, mandatory, kind));
        }
    }

    private static Dictionary<string, string>? ReadNames(JsonElement quest, string key)
    {
        if (!quest.TryGetProperty("localization", out var locales) || locales.ValueKind != JsonValueKind.Object)
            return null;

        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var locale in locales.EnumerateObject())
        {
            string? name = GetString(locale.Value, key);
            if (!string.IsNullOrWhiteSpace(name))
                names[locale.Name] = name;
        }
        return names.Count == 0 ? null : names;
    }

    private static void LinkQuestCounters(string path, Dictionary<string, Entry> entries,
        Dictionary<string, CounterGate[]> gates)
    {
        if (!File.Exists(path))
            return;

        using var file = File.OpenRead(path);
        using var variables = JsonDocument.Parse(file);
        var groups = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var group in variables.RootElement.EnumerateObject())
        {
            var members = new HashSet<string>(StringComparer.Ordinal);
            if (group.Value.TryGetProperty("quests", out var quests))
                foreach (var quest in quests.EnumerateObject())
                    members.Add(quest.Name);
            if (group.Value.TryGetProperty("fillers", out var fillers))
                foreach (var filler in fillers.EnumerateArray())
                    if (filler.TryGetProperty("quests", out var alternatives))
                        foreach (var quest in alternatives.EnumerateArray())
                            if (quest.GetString() is { } id)
                                members.Add(id);
            groups[group.Name] = members;
        }

        foreach (var (id, conditions) in gates)
        {
            var quest = entries[id];
            var requirements = quest.Requirements.ToList();
            foreach (var condition in conditions)
            {
                if (!groups.TryGetValue(condition.Id, out var members))
                    continue;
                foreach (string predecessor in members)
                {
                    if (predecessor == id || !entries.ContainsKey(predecessor) ||
                        gates.TryGetValue(predecessor, out var own) &&
                        own.Any(gate => gate.Id == condition.Id && !gate.Alternative && gate.Kind != RelationKind.FinishOnly &&
                            (gate.Side == null || gate.Side == condition.Side) &&
                            gate.Threshold >= condition.Threshold))
                        continue;
                    requirements.Add(new Requirement(predecessor, false, condition.Kind == RelationKind.FinishOnly
                        ? RelationKind.FinishOnly : RelationKind.GroupProgress, condition.Side,
                        new GroupCounter(condition.Id, condition.Threshold, condition.Exact)));
                }
            }
            entries[id] = quest with { Requirements = requirements.ToArray() };
        }
    }

    internal static Entry ReadTemplate(QuestTemplate template)
    {
        var requirements = new List<Requirement>();
        if (template.Conditions != null &&
            template.Conditions.TryGetValue(EQuestStatus.AvailableForStart, out var conditions) &&
            conditions?.NecessaryConditions is { } necessary)
        {
            foreach (var condition in necessary)
            {
                var quest = condition?.TryCast<ConditionQuest>();
                if (quest == null || string.IsNullOrEmpty(quest.target) || quest.statuses is not { } statuses)
                    continue;

                bool allowsSuccess = false;
                foreach (var status in statuses)
                    allowsSuccess |= status == EQuestStatus.Success;
                if (allowsSuccess)
                    requirements.Add(new Requirement(quest.target, statuses.Length == 1));
            }
        }
        return new Entry(template.Id, template.TraderId, template.NameLocaleKey, requirements.ToArray());
    }

    internal static string? GetString(JsonElement value, string name) =>
        value.ValueKind == JsonValueKind.Object && value.TryGetProperty(name, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString() : null;

    internal static IEnumerable<string> ReadIds(JsonElement array) => array.ValueKind == JsonValueKind.Array
        ? array.EnumerateArray().Where(value => value.ValueKind == JsonValueKind.String &&
            !string.IsNullOrWhiteSpace(value.GetString())).Select(value => value.GetString()!)
        : [];

    internal sealed record Entry(string Id, string Trader, string NameKey, Requirement[] Requirements,
        Dictionary<string, string>? Names = null);
    internal readonly record struct Requirement(string Id, bool Mandatory, RelationKind Kind = RelationKind.Completion,
        string? Side = null, GroupCounter? Counter = null);
    internal readonly record struct NextQuest(Entry Quest, RelationKind Kind, bool ThroughHidden = false,
        GroupCounter[]? Counters = null);
    internal readonly record struct GroupCounter(string Id, int Threshold, bool Exact);
    internal enum RelationKind { Completion, TraderUnlock, GroupProgress, TraderAccess, FinishOnly }
    internal readonly record struct CounterGate(string Id, int Threshold, RelationKind Kind, bool Exact,
        bool Alternative = false, string? Side = null);
}
