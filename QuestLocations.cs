using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Bootstrap;
using EFT.Quests;
using Newtonsoft.Json.Linq;

namespace QuestScreenUI
{
    internal sealed class QuestLocations
    {
        internal const string TaskListLocationsId = "com.passass.tasklistlocations";
        private readonly Dictionary<string, string[]> mappedLocations = new Dictionary<string, string[]>(StringComparer.Ordinal);

        internal QuestLocations()
        {
            if (!Chainloader.PluginInfos.TryGetValue(TaskListLocationsId, out var plugin) ||
                plugin.Instance == null || Path.GetDirectoryName(plugin.Location) is not { Length: > 0 } folder)
                return;

            string path = Path.Combine(folder, "quests.json");
            try
            {
                var locations = JObject.Parse(File.ReadAllText(path));
                foreach (var entry in locations.Properties())
                {
                    // Exclusions and generic locations do not describe a list of matching maps.
                    if (entry.Value is not JObject quest ||
                        quest["type"] is not JValue { Value: "locations" } || quest["locations"] is not JArray maps)
                        continue;

                    var ids = maps.OfType<JValue>().Select(map => map.Value).OfType<string>()
                        .Where(id => !string.IsNullOrWhiteSpace(id) && id != "any")
                        .Distinct(StringComparer.Ordinal).ToArray();
                    if (ids.Length != 0)
                        mappedLocations[entry.Name] = ids;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or Newtonsoft.Json.JsonException)
            {
                mappedLocations.Clear();
                Plugin.Report(new InvalidOperationException($"Could not read Task List Locations data from {path}.", error));
            }
        }

        internal IEnumerable<string> ForQuest(Quest quest) =>
            mappedLocations.TryGetValue(quest.Id, out var maps) ? maps : new[] { NativeLocation(quest) };

        internal bool Matches(Quest quest, string location) =>
            mappedLocations.TryGetValue(quest.Id, out var maps)
                ? Array.IndexOf(maps, location) >= 0 : NativeLocation(quest) == location;

        private static string NativeLocation(Quest quest) =>
            string.IsNullOrEmpty(quest.Template.LocationId) ? "any" : quest.Template.LocationId;
    }
}
