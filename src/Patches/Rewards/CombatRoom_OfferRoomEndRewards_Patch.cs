using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Hooks;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Rooms;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Rewards;

internal static class RewardSerializationContext
{
    public static bool ForceNonTerminal { get; set; }
}

/// <summary>
/// Purpose: Serialize post-combat rewards per slot instead of launching all players' reward.Offer()
/// concurrently onto NOverlayStack (RWD-07).
/// Trigger: CombatRoom.OfferRoomEndRewards()
/// Toggle: RWD-07 | PatchTargets Key: RWD-07
/// </summary>
[HarmonyPatch]
internal static class CombatRoom_OfferRoomEndRewards_Patch
{
    private const string TargetKey = "RWD-07";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(CombatRoom __instance, ref Task __result)
    {
        if (!SoloSession.IsActive || __instance?.CombatState == null)
        {
            return true;
        }

        __result = OfferRoomEndRewardsSerializedAsync(__instance);
        return false;
    }

    private static async Task OfferRoomEndRewardsSerializedAsync(CombatRoom room)
    {
        List<RewardsSet> rewards = new();
        SlotInfo? origin = ControlAuthority.CurrentSlot;

        // 生成每位角色的奖励与战后奖励钩子时，在静默作用域下对齐对应槽位（0 次 UI 重建开销）
        using (ControlAuthority.EnterSilentScope())
        {
            foreach (Player player in room.CombatState.Players)
            {
                SlotInfo? slot = SoloSession.Slots.ByNetId(player.NetId);
                if (slot != null)
                {
                    ControlAuthority.RequestSwitch(slot.Index, SwitchReason.ForceAlign);
                }

                rewards.Add(await RewardsCmd.GenerateForRoomEnd(player, room));
            }

            foreach (RewardsSet reward in rewards)
            {
                if (reward == null)
                {
                    continue;
                }

                if (reward.Player != null)
                {
                    SlotInfo? slot = SoloSession.Slots.ByNetId(reward.Player.NetId);
                    if (slot != null)
                    {
                        ControlAuthority.RequestSwitch(slot.Index, SwitchReason.ForceAlign);
                    }
                }

                await Hook.BeforeCombatRewardOffered(reward, room.CombatState.RunState, room);
            }

            if (origin != null)
            {
                ControlAuthority.RequestSwitch(origin.Index, SwitchReason.ForceAlign);
            }
        }

        // 与原版 CombatRoom.OfferRoomEndRewards 一致：后台异步串行弹出奖励窗口并立即返回，
        // 避免阻塞 StartPreFinishedCombat -> NGame.LoadRun -> Transition.FadeIn 导致战后 SL/重进永久黑屏
        _ = TaskHelper.RunSafely(OfferSequentiallyAsync(room, rewards));
    }

    private static async Task OfferSequentiallyAsync(CombatRoom room, List<RewardsSet> rewards)
    {
        List<RewardsSet> offerableRewards = new();
        foreach (RewardsSet set in rewards)
        {
            if (set?.Player == null)
            {
                continue;
            }

            bool isAlive = set.Player.Creature != null && !set.Player.Creature.IsDead;
            if (isAlive || set.Rewards.Count > 0)
            {
                offerableRewards.Add(set);
            }
        }

        for (int i = 0; i < offerableRewards.Count; i++)
        {
            if (!SoloSession.IsActive || !ReferenceEquals(RunManager.Instance?.DebugOnlyGetState()?.CurrentRoom, room))
            {
                break;
            }

            RewardsSet set = offerableRewards[i];
            bool isLast = i == offerableRewards.Count - 1;
            ControlAuthority.ForceAlign(set.Player.NetId, "CombatRoom.OfferRoomEndRewards");

            RewardSerializationContext.ForceNonTerminal = !isLast;
            try
            {
                await set.Offer();
            }
            finally
            {
                RewardSerializationContext.ForceNonTerminal = false;
            }
        }
    }
}

/// <summary>
/// Purpose: Override isTerminal to false for non-final slots in serialized combat rewards so
/// completing or skipping a slot's rewards closes its overlay and advances to the next slot (RWD-08A).
/// Trigger: NRewardsScreen.ShowScreen(RewardsSet, bool, IRunState)
/// Toggle: RWD-08A | PatchTargets Key: RWD-08A
/// </summary>
[HarmonyPatch]
internal static class NRewardsScreen_ShowScreen_Patch
{
    private const string TargetKey = "RWD-08A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(RewardsSet set, ref bool isTerminal)
    {
        if (!SoloSession.IsActive || !RewardSerializationContext.ForceNonTerminal)
        {
            return;
        }

        isTerminal = false;
        RewardSerializationContext.ForceNonTerminal = false;
    }
}

/// <summary>
/// Purpose: Re-align local control to the rewards screen owner before Proceed/Skip runs,
/// in case the player switched perspective to inspect another slot while NRewardsScreen was open (RWD-08B).
/// Trigger: NRewardsScreen.OnProceedButtonPressed(NButton)
/// Toggle: RWD-08B | PatchTargets Key: RWD-08B
/// </summary>
[HarmonyPatch]
internal static class NRewardsScreen_OnProceedButtonPressed_Patch
{
    private const string TargetKey = "RWD-08B";

    private static readonly AccessTools.FieldRef<NRewardsScreen, RewardsSet>? RewardsSetRef =
        ReflectionCache.GetFieldRef<NRewardsScreen, RewardsSet>("_rewardsSet");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(NRewardsScreen __instance)
    {
        if (!SoloSession.IsActive || RewardsSetRef == null)
        {
            return;
        }

        RewardsSet? set = RewardsSetRef(__instance);
        if (set?.Player != null)
        {
            ControlAuthority.ForceAlign(set.Player.NetId, "NRewardsScreen.OnProceedButtonPressed");
        }
    }
}
