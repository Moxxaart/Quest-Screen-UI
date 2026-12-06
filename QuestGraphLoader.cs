using System;
using System.Threading.Tasks;
using Newtonsoft.Json;
using SPT.Common.Http;

namespace QuestScreenUI
{
    internal sealed class QuestGraphLoader
    {
        private string? host;
        private string? session;
        private Task<QuestGraphData?>? request;
        private string status = "graph_pending";
        private int count;

        internal QuestRelations? Relations { get; private set; }
        internal bool IsLoading => request != null;
        internal string Status => status == "graph_loaded"
            ? string.Format(QuestLocale.Get(status), count) : QuestLocale.Get(status);

        internal void Refresh(bool manual = false)
        {
            if (host != RequestHandler.Host || session != RequestHandler.SessionId)
            {
                host = RequestHandler.Host;
                session = RequestHandler.SessionId;
                request = null;
                Relations = null;
                status = "graph_pending";
            }

            if (request != null || (!manual && status != "graph_pending"))
                return;
            if (string.IsNullOrEmpty(host) || string.IsNullOrEmpty(session))
                return;

            status = "graph_loading";
            request = Download();
        }

        internal bool Poll()
        {
            if (request == null || !request.IsCompleted)
                return false;
            var completed = request;
            request = null;
            if (host != RequestHandler.Host || session != RequestHandler.SessionId)
            {
                Refresh();
                return false;
            }

            var graph = completed.GetAwaiter().GetResult();
            if (graph?.Schema != QuestGraphProtocol.Schema || graph.Quests == null || graph.Quests.Length == 0)
            {
                status = Relations == null ? "graph_unavailable" : "graph_refresh_failed";
                return false;
            }

            Relations = new QuestRelations(graph.Quests);
            count = graph.Quests.Length;
            status = "graph_loaded";
            return true;
        }

        private static async Task<QuestGraphData?> Download()
        {
            try
            {
                string response = await RequestHandler.GetJsonAsync(QuestGraphProtocol.Route).ConfigureAwait(false);
                return JsonConvert.DeserializeObject<QuestGraphData>(response);
            }
            catch (Exception)
            {
                // The remote host may be running a client-only installation.
                return null;
            }
        }
    }
}
