using System.Text.Json;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Helpers.Profile;
using SPTarkov.Server.Core.Helpers.Quest;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Enums;
using SPTarkov.Server.Core.Models.Spt.Mod;
using SPTarkov.Server.Core.Utils;

namespace QuestScreenUI.Server;

public sealed class QuestScreenMetadata : IModMetadata
{
    public string ModGuid { get; init; } = "com.moxxaart.questscreenui.server";
    public string Name { get; init; } = "Quest Screen UI";
    public string Author { get; init; } = "Moxxaart";
    public List<string>? Contributors { get; init; }
    public SemanticVersioning.Version Version { get; init; } =
        new(typeof(QuestScreenMetadata).Assembly.GetName().Version!.ToString(3));
    public SemanticVersioning.Range SptVersion { get; init; } = new("~4.1.0");
    public bool HasPrepatcher { get; init; }
    public List<string>? Incompatibilities { get; init; }
    public Dictionary<string, SemanticVersioning.Range>? ModDependencies { get; init; }
    public string? Url { get; init; } = "https://github.com/Moxxaart/Quest-Screen-UI";
    public string License { get; init; } = "MIT";
}

[Injectable(TypePriority = OnLoadOrder.Routers + 1)]
public sealed class QuestGraphRouter(JsonUtil json, QuestHelper quests, ProfileHelper profiles)
    : StaticRouter(json,
    [
        new RouteAction<EmptyRequestData>(QuestGraphProtocol.Route,
            (_, _, session, _, cancellation) => LoadGraph(quests, profiles, session, cancellation))
    ])
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static ValueTask<string> LoadGraph(QuestHelper quests, ProfileHelper profiles,
        MongoId session, CancellationToken cancellation)
    {
        var profile = profiles.GetPmcProfile(session);
        if (profile?.Info is not { Side: { } side, GameVersion: { } edition })
            return ValueTask.FromResult("{}");

        var result = new List<QuestGraphEntry>();
        foreach (var quest in quests.GetQuestsFromDb())
        {
            cancellation.ThrowIfCancellationRequested();
            if (quests.QuestIsForOtherSide(side, quest.Id) || quests.QuestIsProfileBlacklisted(edition, quest.Id) ||
                !quests.QuestIsProfileWhitelisted(edition, quest.Id) || !quests.ShowEventQuestToPlayer(quest.Id) ||
                profile.TradersInfo?.ContainsKey(quest.TraderId) != true)
                continue;

            result.Add(ToEntry(quest));
        }

        var graph = new QuestGraphData { Schema = QuestGraphProtocol.Schema, Quests = result.ToArray() };
        return ValueTask.FromResult(JsonSerializer.Serialize(graph, Json));
    }

    internal static QuestGraphEntry ToEntry(Quest quest)
    {
        var requirements = new List<QuestGraphRequirement>();
        foreach (var condition in quest.Conditions?.AvailableForStart ?? [])
        {
            var status = condition.Status;
            if (condition.ConditionType != "Quest" || !string.IsNullOrEmpty(condition.ParentId) ||
                status?.Contains(QuestStatusEnum.Success) != true || condition.Target is not { } target)
                continue;

            IEnumerable<string?> targets = target.IsList ? target.List ?? [] : new[] { target.Item };
            var ids = targets
                .Where(id => !string.IsNullOrWhiteSpace(id)).Distinct().ToArray();
            foreach (var id in ids)
                requirements.Add(new QuestGraphRequirement { Id = id!, RequiresSuccess = ids.Length == 1 && status.Count == 1 });
        }

        return new QuestGraphEntry
        {
            Id = quest.Id.ToString(),
            Trader = quest.TraderId.ToString(),
            NameKey = string.IsNullOrEmpty(quest.Name) ? quest.Id + " name" : quest.Name,
            Requirements = requirements.ToArray()
        };
    }
}
