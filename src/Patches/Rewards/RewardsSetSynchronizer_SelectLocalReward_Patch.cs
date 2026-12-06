using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Rewards;
using SoloCoop.Core;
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
