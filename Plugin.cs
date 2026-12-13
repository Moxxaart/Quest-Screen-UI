using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx;
using BepInEx.Bootstrap;
using BepInEx.Configuration;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using HarmonyLib;
using UnityEngine;

namespace QuestScreenUI
{
    [BepInPlugin(Id, "Moxxaart-QuestScreenUI", "0.1.19")]
    [BepInDependency(VisitApiCompatibility.PluginId, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(QuestLocations.TaskListLocationsId, BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency("com.moxxaart.questscreenoptimization", BepInDependency.DependencyFlags.SoftDependency)]
    [BepInDependency(TaskSearchId, BepInDependency.DependencyFlags.SoftDependency)]
    public sealed class Plugin : BaseUnityPlugin
    {
        private const string Id = "com.moxxaart.questscreenui";
        private const string TaskSearchId = "com.hj.tasksearch";

        private static readonly Dictionary<TasksPanel, QuestScreenView> Views =
            new Dictionary<TasksPanel, QuestScreenView>();
        private static Plugin? instance;
        private readonly Harmony harmony = new Harmony(Id);
        private readonly QuestGraphLoader graph = new QuestGraphLoader();
        private ConfigEntry<bool> enabledOnOpen = null!;
        private ConfigEntry<bool> showInPersonOffers = null!;
        private ConfigEntry<bool> hideLocked = null!;
        private ConfigEntry<bool> hideCompleted = null!;
        private ConfigEntry<bool> showUnlockMarkers = null!;
        private ConfigEntry<bool> showCollectorMarkers = null!;
        private bool loggedSearchConflict;

        private void Awake()
        {
            QuestLocale.Refresh();
            enabledOnOpen = BindToggle("General", "Enabled", true, "config_enabled");
            showInPersonOffers = BindToggle("General", "ShowInPersonQuestOffers", false, "config_in_person");
            hideLocked = BindToggle("Filters", "HideLocked", false, "config_hide_locked");
            hideCompleted = BindToggle("Filters", "HideCompleted", false, "config_hide_completed");
            showUnlockMarkers = BindToggle("Quest markers", "ShowUnlockMarkers", true, "config_unlocks");
            showCollectorMarkers = BindToggle("Quest markers", "ShowCollectorMarkers", true, "config_collector");
            var refresh = Config.Bind("Quest markers", "RefreshQuestGraph", false,
                new ConfigDescription(QuestLocale.Get("graph_refresh_help"), null,
                    new SettingName("graph_refresh"), new SettingHelp("graph_refresh_help"),
                    new ConfigurationManagerAttributes { CustomDrawer = DrawGraphRefresh, HideDefaultButton = true }));
            refresh.SettingChanged += (_, _) =>
            {
                if (!refresh.Value)
                    return;
                refresh.Value = false;
                graph.Refresh(manual: true);
            };
            instance = this;

            try
            {
                Patch(typeof(TasksPanel), nameof(TasksPanel.ShowQuests), prefix: nameof(BeforeShowList), transpiler: nameof(FilterList));
                Patch(typeof(NotesTask), nameof(NotesTask.Show), transpiler: nameof(BindRow),
                    postfix: nameof(UpdateRow), finalizer: nameof(CleanFailedRow));
                Patch(typeof(NotesTask), "OpenTask", transpiler: nameof(BindDetails), postfix: nameof(SelectRow));
                Patch(typeof(NotesTask), "HideTask", postfix: nameof(DeselectRow));
                Patch(typeof(QuestObjectiveView), nameof(QuestObjectiveView.Show), postfix: nameof(BindObjective));
                Patch(typeof(QuestObjectiveView), "OnConditionChanged", postfix: nameof(RefreshObjective));
                Patch(typeof(TasksScreen), nameof(TasksScreen.Show), prefix: nameof(BeforeOpen), postfix: nameof(AfterOpen),
                    finalizer: nameof(FinishOpen));
                Patch(typeof(TasksScreen), nameof(TasksScreen.Close), prefix: nameof(BeforeClose));
                Logger.LogInfo("Ready. Open Character > Tasks.");
            }
            catch (Exception error)
            {
                instance = null;
                harmony.UnpatchSelf();
                Logger.LogWarning(error);
            }
        }

        private void Update()
        {
            if (instance != this || !graph.Poll())
                return;
            foreach (var view in Views.Values)
                view.RefreshMarkers(graph.Relations!);
        }

        private void DrawGraphRefresh(ConfigEntryBase entry)
        {
            QuestLocale.Refresh();
            using var layout = new GUILayout.VerticalScope();
            bool enabled = GUI.enabled;
            GUI.enabled = enabled && !graph.IsLoading;
            bool clicked = GUILayout.Button(QuestLocale.Get("graph_refresh_button"));
            GUI.enabled = enabled;
            GUILayout.Label(graph.Status);
            if (clicked)
                graph.Refresh(manual: true);
        }

        private sealed class ConfigurationManagerAttributes
        {
            public Action<ConfigEntryBase> CustomDrawer = null!;
            public bool? HideDefaultButton;
        }

        private ConfigEntry<bool> BindToggle(string section, string key, bool defaultValue, string caption)
        {
            string help = caption + "_help";
            return Config.Bind(section, key, defaultValue,
                new ConfigDescription(QuestLocale.Get(help), null, new SettingName(caption), new SettingHelp(help)));
        }

        private sealed class SettingName : DisplayNameAttribute
        {
            internal SettingName(string key) : base(key) { }

            public override string DisplayName
            {
                get
                {
                    QuestLocale.Refresh();
                    return QuestLocale.Get(base.DisplayName);
                }
            }
        }

        private sealed class SettingHelp : DescriptionAttribute
        {
            internal SettingHelp(string key) : base(key) { }

            public override string Description
            {
                get
                {
                    QuestLocale.Refresh();
                    return QuestLocale.Get(base.Description);
                }
            }
        }

        private void Patch(Type type, string method, string? prefix = null, string? postfix = null,
            string? transpiler = null, string? finalizer = null)
        {
            HarmonyMethod? Resolve(string? name) => name == null ? null :
                new HarmonyMethod(AccessTools.DeclaredMethod(typeof(Plugin), name)) { priority = Priority.Last };

            harmony.Patch(AccessTools.DeclaredMethod(type, method),
                prefix: Resolve(prefix), postfix: Resolve(postfix), transpiler: Resolve(transpiler),
                finalizer: Resolve(finalizer), ilmanipulator: null);
        }

        private static void BeforeOpen(TasksScreen __instance, QuestController __1)
        {
            BeforeClose(__instance);
            var plugin = instance;
            if (plugin == null || !plugin.enabledOnOpen.Value || TasksPanel.InRaid())
                return;

            if (Chainloader.PluginInfos.TryGetValue(TaskSearchId, out var search) &&
                (search.Instance?.Config == null ||
                !search.Instance.Config.TryGetEntry<bool>("1. General", "Enabled", out var enabled) || enabled.Value))
            {
                if (!plugin.loggedSearchConflict)
                {
                    plugin.Logger.LogInfo("TaskSearch is enabled. Using the standard quest interface.");
                    plugin.loggedSearchConflict = true;
                }
                return;
            }

            var panel = __instance._tasksPanel;
            if (panel == null || panel._notesTaskTemplate == null || panel._scrollRect == null || panel._questsSortPanel == null)
                return;

            var view = new QuestScreenView(__instance, plugin.showInPersonOffers.Value, plugin.hideLocked, plugin.hideCompleted);
            Views.Add(panel, view);
            try
            {
                QuestLocale.Refresh();
                bool showUnlocks = plugin.showUnlockMarkers.Value;
                bool showCollector = plugin.showCollectorMarkers.Value;
                if (showUnlocks || showCollector)
                    plugin.graph.Refresh();
                view.PrepareRows(__1, showUnlocks, showCollector, plugin.graph.Relations);
            }
            catch (Exception error)
            {
                Report(error);
                BeforeClose(__instance);
            }
        }

        private static void AfterOpen(TasksScreen __instance)
        {
            if (!Views.TryGetValue(__instance._tasksPanel, out var view))
                return;

            try
            {
                view.Show();
            }
            catch (Exception error)
            {
                Report(error);
                BeforeClose(__instance);
                view.RebuildVanillaList();
            }
        }

        private static void FinishOpen(TasksScreen __instance, Exception? __exception)
        {
            if (__exception != null)
                BeforeClose(__instance);
        }

        private static void BeforeClose(TasksScreen __instance)
        {
            if (__instance._tasksPanel == null || !Views.TryGetValue(__instance._tasksPanel, out var view))
                return;

            Views.Remove(__instance._tasksPanel);
            view.Dispose();
        }

        private static void BeforeShowList(TasksPanel __instance, Func<Quest, bool> __0)
        {
            if (Views.TryGetValue(__instance, out var view))
                view.SetNativeFilter(__0);
        }

        private static IEnumerable<CodeInstruction> FilterList(IEnumerable<CodeInstruction> input)
        {
            var instructions = input.ToList();
            CodeInstruction firstFilter = instructions.First(instruction => IsQuestLinq(instruction, nameof(Enumerable.Where)));
            int filterIndex = instructions.IndexOf(firstFilter);
            var where = new CodeInstruction(firstFilter.opcode, firstFilter.operand);
            ReplaceCall(firstFilter, OpCodes.Ldarg_0);
            instructions.Insert(filterIndex + 1, Call(nameof(IncludeMoreStatuses)));
            instructions.Insert(filterIndex + 2, where);

            CodeInstruction materialize = instructions.Single(instruction =>
                IsQuestLinq(instruction, nameof(Enumerable.ToList)));

            int index = instructions.IndexOf(materialize) + 1;
            instructions.Insert(index, new CodeInstruction(OpCodes.Ldarg_0));
            instructions.Insert(index + 1, Call(nameof(ApplyFilters)));
            return instructions;
        }

        private static bool IsQuestLinq(CodeInstruction instruction, string methodName) =>
            instruction.operand is MethodInfo method && method.DeclaringType == typeof(Enumerable) &&
            method.Name == methodName && method.IsGenericMethod && method.GetGenericArguments()[0] == typeof(Quest);

        private static Func<Quest, bool> IncludeMoreStatuses(Func<Quest, bool> standard, TasksPanel panel) =>
            Views.TryGetValue(panel, out var view) ? quest => view.Includes(quest, standard) : standard;

        private static List<Quest> ApplyFilters(List<Quest> quests, TasksPanel panel) =>
            Views.TryGetValue(panel, out var view) ? view.Filter(quests) : quests;

        private static IEnumerable<CodeInstruction> BindRow(IEnumerable<CodeInstruction> input)
        {
            var instructions = input.ToList();
            var conditions = instructions.Single(code => code.operand is MethodInfo method && method.Name == "get_NecessaryConditions");
            int index = instructions.IndexOf(conditions);
            if (instructions[index + 1].operand is not MethodInfo any || any.DeclaringType != typeof(Enumerable) ||
                any.Name != nameof(Enumerable.Any))
                throw new InvalidOperationException("The native quest row condition check has changed.");

            ReplaceCall(conditions, OpCodes.Ldarg_0);
            instructions[index + 1].operand = AccessTools.DeclaredMethod(typeof(Plugin), nameof(HasRowConditions));
            InsertRowCall(instructions, method => method.DeclaringType == typeof(QuestProgressView) &&
                method.Name == nameof(QuestProgressView.Show), nameof(ShowRowProgress));
            InsertRowCall(instructions, method => method.Name == "get_QuestStatus", nameof(RowDisplayStatus));
            return instructions;
        }

        private static IEnumerable<CodeInstruction> BindDetails(IEnumerable<CodeInstruction> input)
        {
            var instructions = input.ToList();
            InsertRowCall(instructions, method => method.DeclaringType == typeof(NotesTaskDescriptionShort) &&
                method.Name == nameof(NotesTaskDescriptionShort.Show), nameof(ShowRowDetails));
            return instructions;
        }

        private static void InsertRowCall(List<CodeInstruction> instructions, Func<MethodInfo, bool> matches, string replacement)
        {
            var call = instructions.Single(code => code.operand is MethodInfo method && matches(method));
            ReplaceCall(call, OpCodes.Ldarg_0);
            instructions.Insert(instructions.IndexOf(call) + 1, Call(replacement));
        }

        private static CodeInstruction Call(string method) =>
            new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(Plugin), method));

        private static void ReplaceCall(CodeInstruction instruction, OpCode opcode)
        {
            instruction.opcode = opcode;
            instruction.operand = null;
        }

        private static bool UsesPreview(NotesTask row, Quest quest) =>
            QuestText.UsesPreview(quest.QuestStatus) && row.TryGetComponent<CompactQuestRow>(out _);

        private static bool HasRowConditions(Quest quest, NotesTask row) =>
            UsesPreview(row, quest) || quest.NecessaryConditions.Any();

        private static EQuestStatus RowDisplayStatus(Quest quest, NotesTask row) =>
            UsesPreview(row, quest) ? EQuestStatus.Started : quest.QuestStatus;

        private static void ShowRowProgress(QuestProgressView progress, Quest quest, NotesTask row)
        {
            if (!UsesPreview(row, quest))
            {
                progress.Show(quest);
                return;
            }
            bool completed = quest.QuestStatus == EQuestStatus.Success;
            progress._progress.fillAmount = completed ? 1f : 0f;
            progress._percentages.text = completed ? "100" : "–";
        }

        private static void ShowRowDetails(NotesTaskDescriptionShort details, Quest quest, InventoryController inventory,
            QuestController controller, IClientSession session, NotesTask row)
        {
            var panel = row.GetComponentInParent<TasksPanel>();
            if (panel != null && Views.TryGetValue(panel, out var view) && row.TryGetComponent<CompactQuestRow>(out _))
            {
                var actions = details.GetComponent<QuestCardActions>() ?? details.gameObject.AddComponent<QuestCardActions>();
                actions.Bind(view, row, quest, controller);
            }
            if (UsesPreview(row, quest))
            {
                var preview = details.GetComponent<QuestPreview>() ?? details.gameObject.AddComponent<QuestPreview>();
                preview.Show(details, row, quest);
                return;
            }
            details.GetComponent<QuestPreview>()?.Restore();
            details.Show(quest, inventory, controller, session);
        }

        private static void BindObjective(QuestObjectiveView __instance, Quest __0, Condition __1)
        {
            var actions = __instance.GetComponentInParent<QuestCardActions>();
            if (actions != null)
                actions.BindObjective(__instance, __0, __1);
        }

        private static void RefreshObjective(QuestObjectiveView __instance)
        {
            var actions = __instance.GetComponentInParent<QuestCardActions>();
            if (actions != null)
                actions.RefreshObjective(__instance);
        }

        private static void SelectRow(NotesTask __instance)
        {
            if (__instance.TryGetComponent<CompactQuestRow>(out var row))
                row.SetSelected(true);
        }

        private static void DeselectRow(NotesTask __instance)
        {
            if (__instance.TryGetComponent<CompactQuestRow>(out var row))
                row.SetSelected(false);
        }

        private static void UpdateRow(NotesTask __instance, Quest __0)
        {
            if (__instance.TryGetComponent<CompactQuestRow>(out var row))
            {
                var panel = __instance.GetComponentInParent<TasksPanel>(true);
                var markers = panel != null && Views.TryGetValue(panel, out var view) ? view.Markers : null;
                row.Refresh(__0, markers);
            }
        }

        private static void CleanFailedRow(NotesTask __instance, Exception? __exception)
        {
            if (__exception == null || __instance == null || !__instance.TryGetComponent<CompactQuestRow>(out _))
                return;

            __instance.gameObject.SetActive(false);
            UnityEngine.Object.Destroy(__instance.gameObject);
        }

        internal static void Report(Exception error) => instance?.Logger.LogWarning(error);
        internal static void ReportOpened() => instance?.Logger.LogInfo("Opened the compact quest interface.");
    }
}
