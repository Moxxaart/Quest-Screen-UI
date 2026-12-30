using EFT.Quests;
using SPTushonka.Common.Http;

namespace QuestScreenUI;

internal sealed class QuestRelationSource(string databasePath)
{
    private Task<Dictionary<string, QuestRelations.Entry>> stock =
        Task.Run(() => QuestRelations.ReadDatabase(databasePath));
    private Task<Dictionary<string, QuestRelations.Entry>>? checkedStock;
    private Dictionary<string, QuestRelations.Entry>? availableStock;
    private Dictionary<string, QuestRelations.Entry>? usedStock;
    private QuestRelations? relations;
    private string? profile;
    private string? host;
    private string? session;
    private int templateCount;
    private bool local;
    private bool refreshRequested;
    private bool failed;
    private int questCount;

    internal bool IsLoading => !stock.IsCompleted;
    internal bool HasPendingRefresh => !IsLoading && (refreshRequested || local && checkedStock != stock);
    internal string Status => IsLoading ? ModLocale.Get("graph_loading") :
        failed ? ModLocale.Get("graph_refresh_failed") :
        refreshRequested || relations == null ? ModLocale.Get("graph_pending") :
        string.Format(ModLocale.Get("graph_loaded"), questCount);

    internal void Refresh()
    {
        if (IsLoading)
            return;
        if (IsLocal(RequestHandler.Host))
            stock = Task.Run(() => QuestRelations.ReadDatabase(databasePath));
        failed = false;
        refreshRequested = true;
    }

    internal QuestRelations Get(QuestBook book)
    {
        if (stock.IsCompleted && stock != checkedStock)
        {
            checkedStock = stock;
            failed = stock.IsFaulted;
            if (stock.IsCompletedSuccessfully)
                availableStock = stock.Result;
            else if (stock.Exception is { } error)
                Plugin.Report(error.GetBaseException());
        }

        string currentHost = RequestHandler.Host;
        string currentSession = RequestHandler.SessionId;
        string currentProfile = book.ProfileId;
        var templates = ConditionalTemplatesStorage.Instance.GetAllProfileQuestTemplates(currentProfile);
        local = IsLocal(currentHost);
        var currentStock = local ? availableStock : null;
        bool rebuild = refreshRequested && !IsLoading;
        int count = templates?.Count ?? 0;
        if (relations != null && host == currentHost && session == currentSession && profile == currentProfile &&
            templateCount == count && ReferenceEquals(usedStock, currentStock) && !rebuild)
            return relations;

        var entries = currentStock != null
            ? new Dictionary<string, QuestRelations.Entry>(currentStock, StringComparer.Ordinal)
            : new Dictionary<string, QuestRelations.Entry>(StringComparer.Ordinal);
        if (templates != null)
        {
            foreach (var template in templates)
            {
                if (template == null || template.TryCast<RepeatableQuestTemplate>() != null)
                    continue;
                // The live list omits some conditions once it filters or transforms quest entries for this profile.
                // Keep the full stock data for known quests and use the client templates for additional quests.
                if (!entries.ContainsKey(template.Id) && book.CanProgress(template))
                    entries[template.Id] = QuestRelations.ReadTemplate(template);
            }
        }

        string side = book.ProfileSide.ToString();
        relations = new QuestRelations(entries.Values.Select(entry => entry with
        {
            Requirements = entry.Requirements.Where(edge => edge.Side == null ||
                edge.Side.Equals(side, StringComparison.OrdinalIgnoreCase)).ToArray()
        }));
        profile = currentProfile;
        host = currentHost;
        session = currentSession;
        templateCount = count;
        usedStock = currentStock;
        questCount = entries.Count;
        if (rebuild)
            refreshRequested = false;
        return relations;
    }

    private static bool IsLocal(string host) =>
        Uri.TryCreate(host, UriKind.Absolute, out var server) && server.IsLoopback;
}
