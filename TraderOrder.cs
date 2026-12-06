using System;

namespace QuestScreenUI
{
    internal static class TraderOrder
    {
        private const string BtrDriver = "656f0f98d80a697f855d34b1";
        private const string Lightkeeper = "638f541a29ffd1183d187f57";

        private static readonly string[] Standard =
        {
            "54cb50c76803fa8b248b4571", // Prapor
            "54cb57776803fa99248b456e", // Therapist
            "579dc571d53a0658a154fbec", // Fence
            "58330581ace78e27b8b10cee", // Skier
            "5935c25fb3acc3127c3d8cd9", // Peacekeeper
            "5a7c2eca46aef81a7ca2145d", // Mechanic
            "5ac3b934156ae10c4430e83c", // Ragman
            "5c0647fdd443bc2504c2d371", // Jaeger
            "6617beeaa9cfa777ca915b7c", // Ref
            BtrDriver,
            Lightkeeper
        };

        internal static bool RequiresMeeting(string id) => id == BtrDriver || id == Lightkeeper;

        internal static int Position(string traderId)
        {
            int index = Array.IndexOf(Standard, traderId);
            return index < 0 ? Standard.Length : index;
        }
    }
}
