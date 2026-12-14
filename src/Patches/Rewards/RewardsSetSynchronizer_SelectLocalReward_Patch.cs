using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Rewards;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Rewards;

/// <summary>
/// Purpose: Enforce INV-1 ownership alignment right before RewardsSetSynchronizer.SelectLocalReward executes (RWD-05).
/// Trigger: RewardsSetSynchronizer.SelectLocalReward(Reward)
/// Toggle: RWD-05 | PatchTargets Key: RWD-05
/// </summary>
[HarmonyPatch]
internal static class RewardsSetSynchronizer_SelectLocalReward_Patch
{
    private const string TargetKey = "RWD-05";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(Reward reward)
    {
        if (!SoloSession.IsActive || reward?.Player == null)
        {
            return;
        }

        SoloLog.Event("reward-claim", $"reward={reward.GetType().Name} owner={reward.Player.NetId}");
        ControlAuthority.ForceAlign(reward.Player.NetId, "RewardsSetSynchronizer.SelectLocalReward");
    }
}

/// <summary>
/// 用途：离开房间时同步跳过并完成全体本地槽位尚未关闭的奖励栈（RWD-05B），
/// 防止玩家在奖励窗口打开期间切视角查看队友并直接点击地图离开房间，导致前序角色的奖励任务永久挂起。
/// 触发点：RewardsSetSynchronizer.BeforeLeavingRoom()
/// </summary>
[HarmonyPatch]
internal static class RewardsSetSynchronizer_BeforeLeavingRoom_Patch
{
    private const string TargetKey = "RWD-05B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(RewardsSetSynchronizer __instance)
    {
        if (!SoloSession.IsActive || VoteAutoCompleter.IsAutoFilling)
        {
            return;
        }

        VoteAutoCompleter.FillRemainingSlots(
            "rewards-leave",
            _ => __instance.BeforeLeavingRoom(),
            includeDead: true);
    }
}
