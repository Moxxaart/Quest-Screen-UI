using System.Text.Json;
using EFT.Quests;

namespace QuestScreenUI;

internal sealed class QuestLocations
{
    private readonly Dictionary<string, string[]> overrides = new(StringComparer.Ordinal);

    internal QuestLocations(string path)
    {
        if (!File.Exists(path))
            return;

        try
        {
            using var file = File.OpenRead(path);
            using var json = JsonDocument.Parse(file, new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            });
            if (json.RootElement.ValueKind != JsonValueKind.Object)
                throw new JsonException("Expected a list of map IDs for each quest ID.");

            foreach (var quest in json.RootElement.EnumerateObject())
            {
                var ids = QuestRelations.ReadIds(quest.Value).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                if (ids.Length != 0)
                    overrides[quest.Name] = ids;
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Report(new InvalidOperationException($"Could not read quest location overrides from {path}.", error));
        }
    }

    internal IEnumerable<string> MapIds(QuestTemplate template)
    {
        if (overrides.TryGetValue(template.Id, out var replacement))
            return replacement;

        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Add(template.LocationId);
        if (template.Conditions != null &&
            template.Conditions.TryGetValue(EQuestStatus.AvailableForFinish, out var objectives) &&
            objectives?.NecessaryConditions is { } necessary)
        {
            foreach (var objective in necessary)
            {
                var counter = objective?.TryCast<ConditionCounterCreator>();
                if ((counter?._templateConditions?.Conditions ?? counter?.Conditions)?.NecessaryConditions is { } rules)
                {
                    // Rules in a single counter must all be met. Its map lists are intersected.
                    HashSet<string>? allowed = null;
                    foreach (var rule in rules)
                    {
                        var maps = ReadCondition(rule);
                        if (maps == null)
                            continue;
                        if (allowed == null)
                            allowed = maps;
                        else
                            allowed.IntersectWith(maps);
                    }
                    if (allowed != null)
                        ids.UnionWith(allowed);
                }
                else if (ReadCondition(objective) is { } maps)
                    ids.UnionWith(maps);
            }
        }
        return ids;

        void Add(string? id)
        {
            if (!string.IsNullOrWhiteSpace(id) && !id.Equals("any", StringComparison.OrdinalIgnoreCase))
                ids.Add(id);
        }
    }

    private static HashSet<string>? ReadCondition(Condition? condition)
    {
        var targets = condition?.TryCast<ConditionLocation>()?.target;
        if (targets == null)
            return null;

        var maps = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string id in targets)
        {
            if (string.Equals(id, "any", StringComparison.OrdinalIgnoreCase))
                return null;
            if (!string.IsNullOrWhiteSpace(id))
                maps.Add(id);
        }
        return maps.Count > 0 ? maps : null;
    }

    internal static string CountLabel(int count)
    {
        string key = "location_count_other";
        if (ModLocale.Language.Split('-')[0] == "ru" && count % 100 is not (>= 11 and <= 14))
        {
            key = (count % 10) switch
            {
                1 => "location_count_one",
                >= 2 and <= 4 => "location_count_few",
                _ => key
            };
        }
        return ModLocale.Get(key).Replace("{0}", count.ToString());
    }
}
