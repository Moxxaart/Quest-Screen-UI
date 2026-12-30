using Comfort.Common;
using EFT;
using EFT.InventoryLogic;
using EFT.Quests;
using EFT.UI;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace QuestScreenUI;

internal static class OfferRow
{
    internal static void Bind(QuestPanel view, NotesTask row, Quest quest, IEftSession session,
        InventoryController inventory, QuestController controller, NotesTaskDescriptionShort description,
        FavoriteQuestManager favorites)
    {
        var template = quest.Template;
        row.ShowGameObject();
        row.Init();
        row._quest = quest;
        row._session = session;
        row._inventoryController = inventory;
        row._questController = controller;
        row._taskDescription = description;
        row.__isAvailable_k__BackingField = true;

        row._favoriteButton.Init(quest.Id, favorites);
        row._favoriteButton.ValidateFavorite();
        row._taskLabel.text = quest.Name;
        row._locationLabel.text = view.LocationName(template.LocationId ?? "");
        row._statusLabel.text = QuestPanel.StatusName(EQuestStatus.AvailableForStart);
        row._progressView._progress.fillAmount = 0;
        row._progressView._percentages.text = "–";
        row._timerLabel?.gameObject.SetActive(false);
        if (row.ScavBackground != null)
            row.ScavBackground.gameObject.SetActive(quest.PlayerSide == ETaskPlayerSide.Savage);
        row._tierAccessoryIcon?.Show(template.Tier);
        var icons = EFTHardSettings.Instance.StaticIcons.QuestIconTypeSprites;
        row._typeIcon.sprite = icons.TryGetValue(quest.IconType, out var icon) ? icon : null;

        row._traderAvatar.sprite = null;
        if (Singleton<GlobalConfiguration>.Instantiated &&
            Singleton<GlobalConfiguration>.Instance.TradersSettings.TryGetValue(template.TraderId, out var trader))
            trader.GetAndAssignAvatar(row._traderAvatar, row.CancellationToken, true);

        row.SetBackgroundsColor(new Color(.09f, .11f, .11f));
        row.SetLabelsColor(false);
        row._typeIcon.color = new Color(.79f, .84f, .84f);
        row._statusLabel.color = new Color(.78f, .84f, .72f);
        row._statusBackground.color = new Color(.16f, .22f, .15f, .8f);
        row._reachTextWrappers = new Il2CppReferenceArray<RichTextMarkWrapper>(
            [new(row._taskLabel), new(row._locationLabel)]);
    }
}
