using System.Text.Json;
using static QuestScreenUI.QuestRelations;

namespace QuestScreenUI;

internal static class QuestDatabaseLinks
{
    internal static void AddServerGates(string path, Dictionary<string, Entry> entries,
        Dictionary<string, CounterGate[]> counters)
    {
        if (!File.Exists(path))
            return;

        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        if (!document.RootElement.TryGetProperty("hiddenVariableGates", out var gates) ||
            gates.ValueKind != JsonValueKind.Object)
            return;

        foreach (var gate in gates.EnumerateObject())
        {
            if (!entries.TryGetValue(gate.Name, out var entry))
                continue;
            var requirements = entry.Requirements.ToList();
            var variables = counters.GetValueOrDefault(gate.Name, []).ToList();
            ReadGate(gate.Value, requirements, variables);
            entries[gate.Name] = entry with { Requirements = requirements.ToArray() };
            if (variables.Count > 0)
                counters[gate.Name] = variables.ToArray();
        }
    }

    private static void ReadGate(JsonElement gate, List<Requirement> requirements, List<CounterGate> counters,
        bool alternative = false, string? side = null)
    {
        if (gate.ValueKind != JsonValueKind.Object)
            return;

        side = GetString(gate, "side") ?? side;
        if (gate.TryGetProperty("quests", out var quests))
            foreach (string id in ReadIds(quests))
                requirements.Add(new Requirement(id, !alternative, Side: side));
        if (gate.TryGetProperty("anyQuests", out var choices))
            foreach (string id in ReadIds(choices))
                requirements.Add(new Requirement(id, false, Side: side));

        if (GetString(gate, "target") is { } variable && gate.TryGetProperty("value", out var value) &&
            value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int threshold) && threshold > 0)
        {
            bool exact = gate.TryGetProperty("exact", out var comparison) && comparison.ValueKind == JsonValueKind.True;
            counters.Add(new CounterGate(variable, threshold, RelationKind.Completion, exact, alternative, side));
        }

        if (gate.TryGetProperty("anyOf", out var branches) && branches.ValueKind == JsonValueKind.Array)
            foreach (var branch in branches.EnumerateArray())
                ReadGate(branch, requirements, counters, true, side);
    }

    internal static void AddRewards(JsonElement quests, string traderDirectory, Dictionary<string, Entry> entries,
        Dictionary<string, CounterGate[]> counters)
    {
        var traderUnlocks = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var variableRewards = new Dictionary<string, List<(string Quest, int Value)>>(StringComparer.Ordinal);
        foreach (var entry in entries.Values)
        {
            if (!quests.TryGetProperty(entry.Id, out var quest) ||
                !quest.TryGetProperty("rewards", out var rewards) ||
                !rewards.TryGetProperty("Success", out var success) || success.ValueKind != JsonValueKind.Array)
                continue;

            foreach (var reward in success.EnumerateArray())
            {
                if (GetString(reward, "target") is not { Length: > 0 } target)
                    continue;

                switch (GetString(reward, "type"))
                {
                    case "TraderUnlock":
                        if (!traderUnlocks.TryGetValue(target, out var sources))
                            traderUnlocks[target] = sources = new HashSet<string>(StringComparer.Ordinal);
                        sources.Add(entry.Id);
                        break;
                    case "GlobalVariable" when reward.TryGetProperty("value", out var value) &&
                        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int amount) && amount > 0:
                        if (!variableRewards.TryGetValue(target, out var writers))
                            variableRewards[target] = writers = [];
                        writers.Add((entry.Id, amount));
                        break;
                }
            }
        }

        foreach (string trader in traderUnlocks.Keys.ToArray())
            if (!NeedsUnlock(traderDirectory, trader))
                traderUnlocks.Remove(trader);

        foreach (var entry in entries.Values.ToArray())
        {
            if (!quests.TryGetProperty(entry.Id, out var quest))
                continue;
            var requirements = entry.Requirements.ToList();
            var variables = counters.GetValueOrDefault(entry.Id, []);
            foreach (var variable in variables)
                if (variableRewards.TryGetValue(variable.Id, out var sources))
                    foreach (var source in sources)
                        if (variable.Exact ? source.Value == variable.Threshold : source.Value >= variable.Threshold)
                            requirements.Add(new Requirement(source.Quest, false, variable.Kind, variable.Side));

            bool story = quest.TryGetProperty("isStoryQuest", out var storyFlag) && storyFlag.ValueKind == JsonValueKind.True;
            var start = StartingConditions(quest);
            if (!story && traderUnlocks.TryGetValue(entry.Trader, out var ownTrader))
            {
                bool firstOffer = quest.TryGetProperty("tierAccessory", out var tier) && tier.TryGetInt32(out int rank) &&
                    rank <= 1 && start.Length == 0 && variables.Length == 0 &&
                    !requirements.Any(edge => edge.Kind < RelationKind.TraderAccess);
                AddTrader(ownTrader, firstOffer ? RelationKind.TraderUnlock : RelationKind.TraderAccess);
            }

            foreach (var condition in start)
                if (GetString(condition, "conditionType") is "TraderLoyalty" or "TraderStanding" &&
                    GetString(condition, "target") is { } trader && traderUnlocks.TryGetValue(trader, out var access) &&
                    GetString(condition, "compareMethod") is ">=" or ">" or "==" &&
                    condition.TryGetProperty("value", out var threshold) &&
                    threshold.ValueKind == JsonValueKind.Number && threshold.GetDouble() > 0)
                    AddTrader(access, RelationKind.TraderAccess);

            entries[entry.Id] = entry with { Requirements = requirements.ToArray() };

            void AddTrader(IEnumerable<string> sources, RelationKind kind)
            {
                foreach (string id in sources)
                    if (id != entry.Id)
                        requirements.Add(new Requirement(id, false, kind));
            }
        }
    }

    private static JsonElement[] StartingConditions(JsonElement quest) =>
        quest.TryGetProperty("conditions", out var conditions) &&
        conditions.TryGetProperty("AvailableForStart", out var start) && start.ValueKind == JsonValueKind.Array
            ? start.EnumerateArray().ToArray() : [];

    private static bool NeedsUnlock(string directory, string trader)
    {
        if (trader.Length != 24 || !trader.All(Uri.IsHexDigit))
            return false;
        string path = Path.Combine(directory, trader, "base.json");
        if (!File.Exists(path))
            return false;

        using var stream = File.OpenRead(path);
        using var document = JsonDocument.Parse(stream);
        return document.RootElement.TryGetProperty("unlockedByDefault", out var unlocked) &&
            unlocked.ValueKind == JsonValueKind.False;
    }
}
