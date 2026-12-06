using System;
using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Flow;

/// <summary>
/// Implements the 1-click Ghost Card takeover protocol (Design Doc §2.5.3):
/// Click ghost card -> RequestSwitch(slot, GhostCardClick) -> next frame locate matching CardModel
/// in the real NPlayerHand -> invoke vanilla StartCardPlay so all legality/targeting checks run natively.
/// </summary>
internal static class GhostCardTakeover
{
    private static readonly MethodInfo? StartCardPlayMethod =
        ReflectionCache.GetMethod(
            typeof(NPlayerHand),
            "StartCardPlay",
            new[] { typeof(NHandCardHolder), typeof(bool) });

    public static bool RequestTakeover(int targetSlot, CardModel? cardModel, string cardId)
    {
        if (!SoloSession.IsActive)
        {
            return false;
        }

        SwitchResult result = ControlAuthority.RequestSwitch(targetSlot, SwitchReason.GhostCardClick);
        if (result is not (SwitchResult.Switched or SwitchResult.NoOp))
        {
            SoloLog.Info($"GhostCardTakeover skipped (slot={targetSlot}, card={cardId}, switchResult={result}).");
            return false;
        }

        Callable.From(() => TrySelectCardInHand(cardModel, cardId)).CallDeferred();
        return true;
    }

    private static void TrySelectCardInHand(CardModel? cardModel, string cardId)
    {
        NPlayerHand? hand = GameSessionBridge.CombatUiAdapter.ActiveHand;
        if (hand == null || !GodotObject.IsInstanceValid(hand) || hand.InCardPlay || hand.IsInCardSelection)
        {
            return;
        }

        if (StartCardPlayMethod == null)
        {
            SoloLog.Warn("GhostCardTakeover: NPlayerHand.StartCardPlay method handle unavailable.");
            return;
        }

        NHandCardHolder? match = FindMatchingHolder(hand, cardModel, cardId);
        if (match == null)
        {
            SoloLog.Trace($"GhostCardTakeover: holder not found in hand for card={cardId}.");
            return;
        }

        try
        {
            StartCardPlayMethod.Invoke(hand, new object[] { match, true });
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"GhostCardTakeover failed to invoke StartCardPlay for {cardId}: {ex.Message}");
        }
    }

    private static NHandCardHolder? FindMatchingHolder(NPlayerHand hand, CardModel? model, string cardId)
    {
        NHandCardHolder? fallbackById = null;
        foreach (NHandCardHolder holder in hand.ActiveHolders)
        {
            if (holder.CardModel == null)
            {
                continue;
            }

            if (model != null && ReferenceEquals(holder.CardModel, model))
            {
                return holder;
            }

            if (fallbackById == null && string.Equals(holder.CardModel.Id.Entry, cardId, StringComparison.OrdinalIgnoreCase))
            {
                fallbackById = holder;
            }
        }

        return fallbackById;
    }
}
