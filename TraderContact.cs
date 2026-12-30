using ChatShared;
using EFT;
using EFT.Dialogs;
using EFT.Trading;
using EFT.UI;
using UnityEngine;
using Object = UnityEngine.Object;

namespace QuestScreenUI;

internal static class TraderContact
{
    private static string? pendingTrader;
    private static float deadline;

    internal static bool CanContact(Trader trader)
    {
        if (trader == null || trader.Info?.Available != true || TraderOrder.RequiresMeeting(trader.Id) ||
            trader.Settings is not { } settings || settings.AvailableInRaid)
            return false;

        return settings.MainDialog.HasValue && trader.Info.DialogAvailable ||
            DialogInvitationMessagesStorage.Instance is { } messages &&
            messages.TraderHasDialogueWithStartMethod(trader.Id, EDialogEntryPoint.InLobby, out _);
    }

    internal static void Open(Trader trader)
    {
        if (pendingTrader != null)
            return;
        try
        {
            if (!CanContact(trader) || Object.FindFirstObjectByType<TarkovApplication>()?._menuOperation is not { } menu)
                return;

            pendingTrader = trader.Id;
            deadline = Time.unscaledTime + 5;
            menu.ShowTraderScreensGroup(trader);
        }
        catch (Exception error)
        {
            pendingTrader = null;
            Plugin.Report(error);
        }
    }

    internal static void Poll()
    {
        if (pendingTrader == null)
            return;
        if (Time.unscaledTime >= deadline)
        {
            pendingTrader = null;
            return;
        }

        try
        {
            var screen = Object.FindFirstObjectByType<TraderScreensGroup>();
            if (screen == null || !screen.isActiveAndEnabled || screen.Trader?.Id != pendingTrader ||
                screen._dialogueStartButton is not { } contact || !contact.gameObject.activeInHierarchy ||
                contact._defaultUIButton?.Interactable != true)
                return;

            pendingTrader = null;
            screen.StartDialogue();
        }
        catch (Exception error)
        {
            pendingTrader = null;
            Plugin.Report(error);
        }
    }
}
