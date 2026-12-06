using System;

namespace QuestScreenUI
{
    internal static class QuestGraphProtocol
    {
        internal const string Route = "/quest-screen-ui/quest-graph";
        internal const int Schema = 1;
    }

    internal sealed class QuestGraphData
    {
        public int Schema { get; set; }
        public QuestGraphEntry[] Quests { get; set; } = Array.Empty<QuestGraphEntry>();
    }

    internal sealed class QuestGraphEntry
    {
        public string Id { get; set; } = "";
        public string Trader { get; set; } = "";
        public string NameKey { get; set; } = "";
        public QuestGraphRequirement[] Requirements { get; set; } = Array.Empty<QuestGraphRequirement>();
    }

    internal sealed class QuestGraphRequirement
    {
        public string Id { get; set; } = "";
        public bool RequiresSuccess { get; set; }
    }
}
