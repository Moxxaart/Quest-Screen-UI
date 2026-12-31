using System.Text.RegularExpressions;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using HarmonyLib;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using QuestPredicate = Il2CppSystem.Func<EFT.Quests.Quest, bool>;

namespace QuestScreenUI;

[BepInPlugin(Id, "Quest Screen UI", Version)]
[BepInDependency("com.sptushonka.core", BepInDependency.DependencyFlags.HardDependency)]
[BepInDependency("com.moxxaart.questscreenoptimization", BepInDependency.DependencyFlags.SoftDependency)]
public sealed class Plugin : BasePlugin
{
    public const string Id = "com.moxxaart.questscreenui";
    public const string Version = "1.1.7";
    private static readonly Regex SearchMark = new(@"<mark\s*=[^>]*>", RegexOptions.IgnoreCase);
    private static Plugin instance = null!;
    private ConfigEntry<bool> enabledOnOpen = null!;
    private ConfigEntry<bool> hideLocked = null!;
    private ConfigEntry<bool> hideCompleted = null!;
    private ConfigEntry<bool> showInPersonOffers = null!;
    private ConfigEntry<bool> showCollector = null!;
    private ConfigEntry<bool> showUnlocks = null!;
    private ConfigEntry<bool> showKeys = null!;
    private QuestRelationSource questRelations = null!;
    private QuestLocations questLocations = null!;
    private QuestKeyCatalog questKeys = null!;
    private QuestPanel? current;
    private QuestPanel? opening;
    private TasksScreen? sideQuestScreen;
    private bool refreshPending;

    public override void Load()
    {
        instance = this;
        ModLocale.Initialize(Report);
        enabledOnOpen = Bind("General", "settings_general", "Enabled", true, "config_enabled");
        showInPersonOffers = Bind("General", "settings_general", "ShowInPersonQuestOffers", false, "config_in_person");
        hideLocked = Bind("Filters", "settings_filters", "HideLocked", false, "config_hide_locked");
        hideCompleted = Bind("Filters", "settings_filters", "HideCompleted", false, "config_hide_completed");
        showCollector = Bind("Quest markers", "settings_markers", "ShowCollectorMarkers", true, "config_collector");
        showUnlocks = Bind("Quest markers", "settings_markers", "ShowUnlockMarkers", true, "config_unlocks");
        showKeys = Bind("Quest markers", "settings_markers", "ShowKeyMarkers", true, "config_keys");
        string directory = Path.GetDirectoryName(typeof(Plugin).Assembly.Location)!;
        questLocations = new QuestLocations(Path.Combine(directory, "quest-locations.json"));
        questKeys = new QuestKeyCatalog(Path.Combine(directory, "quest-keys.json"));

        questRelations = new QuestRelationSource(Path.Combine(BepInEx.Paths.GameRootPath, "SPT_Runtime", "SPT_Data",
            "database", "templates", "quests.json"));
        var refresh = Config.Bind("Quest markers", "RefreshQuestGraph", false,
            ModLocale.Describe("settings_markers", "graph_local_title", "graph_local_help", DrawGraphRefresh));
        refresh.SettingChanged += (_, _) =>
        {
            if (!refresh.Value)
                return;
            refresh.Value = false;
            questRelations.Refresh();
        };

        var harmony = new Harmony(Id);
        try
        {
            var show = AccessTools.Method(typeof(TasksPanel), nameof(TasksPanel.Show), [typeof(QuestPredicate)]);
            harmony.Patch(show,
                prefix: new HarmonyMethod(typeof(Plugin), nameof(BeginShow)) { priority = Priority.First },
                postfix: new HarmonyMethod(typeof(Plugin), nameof(FinishShow)) { priority = Priority.Last },
                finalizer: new HarmonyMethod(typeof(Plugin), nameof(RestoreOpening)));
            harmony.Patch(AccessTools.Method(typeof(NotesTask), nameof(NotesTask.Show)),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(BindOfferRow)),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(FitBoundRow)));
            harmony.Patch(AccessTools.Method(typeof(NotesTask), nameof(NotesTask._Init_b__36_0)),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(ColorRowSelection)));
            harmony.Patch(AccessTools.Method(typeof(Toggle), nameof(Toggle.OnPointerClick), [typeof(PointerEventData)]),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(AllowQuestRowClick)));
            harmony.Patch(AccessTools.Method(typeof(RichTextMarkWrapper), nameof(RichTextMarkWrapper.SetMask)),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(ColorSearchMatches)));
            harmony.Patch(AccessTools.Method(typeof(QuestObjectiveView), nameof(QuestObjectiveView.Show)),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(BindObjective)));
            harmony.Patch(AccessTools.Method(typeof(QuestObjectiveView), nameof(QuestObjectiveView.OnConditionChanged)),
                postfix: new HarmonyMethod(typeof(Plugin), nameof(BindObjective)));
            harmony.Patch(AccessTools.Method(typeof(TasksScreen), nameof(TasksScreen.ShowSideQuests)),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(SelectSideQuests)));
            harmony.Patch(AccessTools.Method(typeof(TasksScreen), nameof(TasksScreen.ShowMainQuests)),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(LeaveSideQuests)));
            harmony.Patch(AccessTools.Method(typeof(TasksScreen), nameof(TasksScreen.ShowDailyQuests)),
                prefix: new HarmonyMethod(typeof(Plugin), nameof(LeaveSideQuests)));
            // On 48982 this predicate runs before TasksFilterManager.Validate and the optimization's capture.
            var stockVisibility = AccessTools.Method(AccessTools.Inner(typeof(TasksPanel), "__c"), "_Show_b__29_1");
            harmony.Patch(stockVisibility, postfix: new HarmonyMethod(typeof(Plugin), nameof(IncludeOffer)));
            AddComponent<QuestPanelDriver>();
        }
        catch (Exception error)
        {
            harmony.UnpatchSelf();
            Log.LogError($"Could not install the task screen patches: {error}");
            return;
        }
        Log.LogInfo("Ready for the SPT 5.0 task list.");
    }

    private ConfigEntry<bool> Bind(string section, string category, string key, bool defaultValue, string caption) =>
        Config.Bind(section, key, defaultValue, ModLocale.Describe(category, caption, caption + "_help"));

    private void DrawGraphRefresh(ConfigEntryBase entry)
    {
        ModLocale.Refresh();
        bool enabled = GUI.enabled;
        bool clicked;
        GUILayout.BeginVertical();
        try
        {
            GUI.enabled = enabled && !questRelations.IsLoading;
            clicked = GUILayout.Button(ModLocale.Get("graph_refresh_button"));
            GUI.enabled = enabled;
            GUILayout.Label(questRelations.Status);
        }
        finally
        {
            GUI.enabled = enabled;
            GUILayout.EndVertical();
        }
        if (clicked)
            questRelations.Refresh();
    }

    private static void BeginShow(TasksPanel __instance, ref QuestPredicate questsAdditionalFilter,
        out Opening __state)
    {
        var plugin = instance;
        __state = new Opening(plugin.opening);
        plugin.opening = null;
        var previous = plugin.current;

        try
        {
            // The optimization may reopen the panel with the predicate it captured from our prefix.
            bool sameOpening = previous != null && previous.Owns(__instance, questsAdditionalFilter);
            if (!plugin.enabledOnOpen.Value || __instance._isInRaid)
            {
                if (sameOpening)
                    questsAdditionalFilter = previous!.OriginalFilter;
                plugin.Close();
                return;
            }

            if (!sameOpening)
            {
                plugin.Close();
                ModLocale.Refresh();
                var screen = plugin.sideQuestScreen;
                bool side = screen != null && screen._tasksPanel == __instance;
                plugin.current = new QuestPanel(__instance, questsAdditionalFilter,
                    plugin.hideLocked.Value, plugin.hideCompleted.Value, plugin.RequestRefresh, side ? screen : null,
                    plugin.questRelations, plugin.showCollector.Value, plugin.showUnlocks.Value,
                    plugin.questLocations, plugin.showInPersonOffers.Value,
                    plugin.showKeys.Value ? plugin.questKeys : null);
            }

            var view = plugin.current!;
            view.ResetRows();
            __state.View = view;
            plugin.opening = view;
            questsAdditionalFilter = view.Filter;
        }
        catch (Exception error)
        {
            plugin.Close();
            Report(error);
        }
    }

    private static void FinishShow(Opening? __state)
    {
        var view = __state?.View;
        if (view == null || instance.current != view)
            return;

        try
        {
            view.ShowControls();
        }
        catch (Exception error)
        {
            // If the controls cannot be mounted, immediately remove the extra filters.
            view.ClearFilters();
            instance.Log.LogWarning($"Quest list controls could not be mounted: {error}");
            instance.refreshPending = true;
            view.DisableControls();
        }
    }

    private static void RestoreOpening(Opening? __state) => instance.opening = __state?.Previous;

    private sealed class Opening(QuestPanel? previous)
    {
        internal QuestPanel? Previous { get; } = previous;
        internal QuestPanel? View { get; set; }
    }

    private static void SelectSideQuests(TasksScreen __instance) => instance.sideQuestScreen = __instance;

    private static void LeaveSideQuests(TasksScreen __instance)
    {
        if (instance.sideQuestScreen == __instance)
            instance.sideQuestScreen = null;
    }

    private static void IncludeOffer(Quest __0, ref bool __result)
    {
        if (!__result && instance.opening?.CanListOffer(__0) == true)
            __result = true;
    }

    private static bool BindOfferRow(NotesTask __instance, Quest __0, IEftSession __1, InventoryController __2,
        QuestController __3, NotesTaskDescriptionShort __4, FavoriteQuestManager __5)
    {
        var view = instance.current;
        if (view == null || __0 == null || __0.QuestStatus != EQuestStatus.AvailableForStart ||
            !view.IsSideQuests || __instance.transform.parent != view.Panel._notesTaskContent ||
            !CompactRow.IsCompact(__instance))
            return true;

        OfferRow.Bind(view, __instance, __0, __1, __2, __3, __4, __5);
        return false;
    }

    private static void FitBoundRow(NotesTask __instance, Quest __0)
    {
        instance.current?.FitRow(__instance, __0);
    }

    private static void ColorRowSelection(NotesTask __instance, bool __0) =>
        instance.current?.SelectRow(__instance, __0);

    private static bool AllowQuestRowClick(Toggle __instance, PointerEventData __0)
    {
        var view = instance.current;
        if (view?.IsVisible != true || __0 == null || __instance.transform.parent != view.Panel._notesTaskContent ||
            __instance.GetComponent<NotesTask>() is not { } row || row == null || !CompactRow.IsCompact(row))
            return true;

        var header = row.transform.Find(CompactRow.HeaderName)?.TryCast<RectTransform>();
        return header == null ||
            (RectTransformUtility.RectangleContainsScreenPoint(header, __0.pressPosition, __0.pressEventCamera) &&
             RectTransformUtility.RectangleContainsScreenPoint(header, __0.position, __0.pressEventCamera));
    }

    private static void BindObjective(QuestObjectiveView __instance) => instance.current?.ObserveObjective(__instance);

    private static void ColorSearchMatches(RichTextMarkWrapper __instance)
    {
        var view = instance.current;
        var label = __instance._label;
        if (view == null || label == null || !view.ContainsLabel(label.transform))
            return;
        string text = label.text;
        if (!string.IsNullOrEmpty(text) && text.Contains("<mark", StringComparison.OrdinalIgnoreCase))
            label.text = SearchMark.Replace(text, "<mark=#23505ED9>");
    }

    private void RequestRefresh()
    {
        if (current == null)
            return;
        hideLocked.Value = current.HideLocked;
        hideCompleted.Value = current.HideCompleted;
        refreshPending = true;
    }

    internal static void Tick()
    {
        ModLocale.Tick();
        var plugin = instance;
        TraderContact.Poll();
        QuestCardActions.PollOperation(plugin.current);
        var panel = plugin.current;
        if (panel == null)
            return;

        try
        {
            if (!panel.IsVisible)
                plugin.Close();
            else if (plugin.refreshPending)
            {
                plugin.refreshPending = false;
                panel.Panel.Show(panel.Filter);
                panel.ResetScroll();
            }
            if (plugin.current == panel)
            {
                panel.TickCard();
                panel.UpdateHandoverMarkers();
                panel.UpdateQuestMarkers();
            }
        }
        catch (Exception error)
        {
            plugin.Close();
            Report(error);
        }
    }

    private void Close()
    {
        refreshPending = false;
        var previous = current;
        current = null;
        previous?.Dispose();
    }

    internal static void Report(Exception error) => instance.Log.LogWarning(error);
}

public sealed class QuestPanelDriver(IntPtr pointer) : MonoBehaviour(pointer)
{
    private void LateUpdate() => Plugin.Tick();
}
