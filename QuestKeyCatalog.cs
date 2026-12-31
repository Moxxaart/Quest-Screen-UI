using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuestScreenUI;

internal enum QuestKeyKind
{
    Required,
    Alternative,
    Handover,
    HandoverAlternatives,
    Plant,
    Optional,
    SpawnDependent,
    Bypass,
    NoKey
}

internal sealed class QuestKeyGroup
{
    public required QuestKeyKind Kind { get; init; }
    public string[] KeyIds { get; init; } = [];
    public string[] ObjectiveIds { get; init; } = [];
    public string[] IssuedKeyIds { get; init; } = [];
    public int Quantity { get; init; } = 1;
    public bool FoundInRaid { get; init; }
    public bool Optional { get; init; }
    public string? Note { get; init; }

    internal bool AffectsColor => !Optional && Kind is QuestKeyKind.Required or QuestKeyKind.Alternative
        or QuestKeyKind.Handover or QuestKeyKind.HandoverAlternatives or QuestKeyKind.Plant;
}

internal sealed class QuestKeyCatalog
{
    private readonly Dictionary<string, QuestKeyGroup[]> quests = new(StringComparer.Ordinal);
    internal HashSet<string> KeyIds { get; } = new(StringComparer.Ordinal);

    internal QuestKeyCatalog(string path)
    {
        if (!File.Exists(path))
            return;

        try
        {
            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                AllowTrailingCommas = true,
                ReadCommentHandling = JsonCommentHandling.Skip,
                Converters = { new JsonStringEnumConverter<QuestKeyKind>(JsonNamingPolicy.SnakeCaseLower, false) }
            };
            using var file = File.OpenRead(path);
            var entries = JsonSerializer.Deserialize<Dictionary<string, QuestKeyGroup[]>>(file, options)
                ?? throw new JsonException("Expected an object keyed by quest ID.");
            foreach (var entry in entries)
            {
                var groups = entry.Value?.Where(group => group != null && group.Quantity > 0 &&
                    group.KeyIds != null && group.KeyIds.All(id => !string.IsNullOrWhiteSpace(id)) &&
                    group.IssuedKeyIds != null && group.ObjectiveIds != null &&
                    (group.Kind switch
                    {
                        QuestKeyKind.NoKey => true,
                        QuestKeyKind.Alternative or QuestKeyKind.HandoverAlternatives => group.KeyIds.Length > 0,
                        _ => group.KeyIds.Length == 1
                    })).ToArray();
                if (groups == null || !groups.Any(group => group.Kind != QuestKeyKind.NoKey))
                    continue;

                quests[entry.Key] = groups;
                foreach (var group in groups)
                    if (group.Kind != QuestKeyKind.NoKey)
                        KeyIds.UnionWith(group.KeyIds);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            Plugin.Report(new InvalidOperationException($"Could not read quest key requirements from {path}.", error));
        }
    }

    internal QuestKeyGroup[]? Get(string id) => quests.GetValueOrDefault(id);
}
