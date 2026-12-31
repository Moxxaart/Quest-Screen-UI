using Comfort.Common;
using EFT.UI;
using UnityEngine;

namespace QuestScreenUI;

internal static class TraderQuestAssets
{
    private static QuestsScreen? Screen => MonoBehaviourSingleton<MenuUI>.Instantiated
        ? MonoBehaviourSingleton<MenuUI>.Instance.TraderScreensGroup?._questsScreen : null;

    private static Sprite? StatusIcon(Func<QuestListItemView, Sprite?> icon)
    {
        var list = Screen?._questsListView;
        var flat = list?._flatDisplayPrefab?._questListItemViewPrefab;
        if (flat != null && icon(flat) is { } sprite && sprite != null)
            return sprite;
        var tiered = list?._tieredDisplayPrefab?._tier1Group?._questListItemViewPrefab;
        return tiered != null ? icon(tiered) : null;
    }

    internal static Sprite? HandoverIcon() => StatusIcon(row => row._handoverStatusSprite);
    internal static Sprite? NewQuestIcon() => StatusIcon(row => row._newStatusSprite);

    internal static DefaultUIButton? HandoverButton() =>
        Screen?._questView?._objectivesBlock?._objectivePrefab?._handoverButton;

    internal static DefaultUIButton? ActionButton() => Screen?._questView?._button;

    internal static Sprite? ActionIcon(string id)
    {
        var icons = Screen?._questView?._buttonIcons?._sprites;
        if (icons == null)
            return null;

        foreach (var entry in icons)
            if (entry != null && string.Equals(entry.Id, id, StringComparison.Ordinal))
                return entry.Sprite;
        return null;
    }
}
