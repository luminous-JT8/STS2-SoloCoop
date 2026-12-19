using System;
using System.Reflection;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using MegaCrit.Sts2.Core.Nodes.Combat;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Flow;

/// <summary>
/// 幽灵手牌一键接管协议：
/// 点击队友幽灵手牌 -> 切至目标槽位 -> 若该卡牌当前可打出且目标角色未结束回合，
/// 则在下一帧于真实 NPlayerHand 中定位对应卡牌并拉起原版 StartCardPlay；
/// 若卡牌暂不可打出或角色已结束回合，则平滑切换至该角色视角方便查看。
/// </summary>
internal static class GhostCardTakeover
{
    private const int MaxVanillaShortcutSlots = 10;

    private static readonly MethodInfo? StartCardPlayMethod =
        ReflectionCache.GetMethod(
            typeof(NPlayerHand),
            "StartCardPlay",
            new[] { typeof(NHandCardHolder), typeof(bool) });

    public static bool RequestTakeover(int targetSlot, CardModel? cardModel, string cardId, bool autoPlayCard = true)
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

        // 若目标牌当前不可打出或目标角色已结束回合，仅切换视角而不强行拉起出牌态
        if (!autoPlayCard || TurnFlowController.HasEndedTurn(targetSlot))
        {
            return true;
        }

        Callable.From(() => TrySelectCardInHand(cardModel, cardId)).CallDeferred();
        return true;
    }

    private static void TrySelectCardInHand(CardModel? cardModel, string cardId)
    {
        NPlayerHand? hand = GameSessionBridge.CombatUiAdapter.ActiveHand;
        if (hand == null || !GodotObject.IsInstanceValid(hand) || hand.InCardPlay || HandSelectionBridge.HasPendingSelection(hand))
        {
            return;
        }

        if (CombatManager.Instance.PlayerActionsDisabled)
        {
            return;
        }

        if (StartCardPlayMethod == null)
        {
            SoloLog.Warn("GhostCardTakeover: NPlayerHand.StartCardPlay method handle unavailable.");
            return;
        }

        NHandCardHolder? match = FindMatchingHolder(hand, cardModel, cardId);
        if (match == null || match.CardModel == null)
        {
            SoloLog.Trace($"GhostCardTakeover: holder not found in hand for card={cardId}.");
            return;
        }

        // 仅当卡牌真正可打出且手牌槽位索引不超出原版快捷键数组上限时拉起出牌
        if (!match.CardModel.CanPlay())
        {
            return;
        }

        int holderIndex = match.GetIndex();
        if (holderIndex < 0 || holderIndex >= MaxVanillaShortcutSlots)
        {
            SoloLog.Trace($"GhostCardTakeover: holder index {holderIndex} out of shortcut range, keeping switched view.");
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
