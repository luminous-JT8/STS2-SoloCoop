using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Rewards;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Rewards;

/// <summary>
/// Purpose: Guard RewardsSet.GenerateWithoutOffering against duplicate generation for the same room & player (RWD-01).
/// Trigger: RewardsSet.GenerateWithoutOffering()
/// Toggle: RWD-01 | PatchTargets Key: RWD-01
/// </summary>
[HarmonyPatch]
internal static class RewardsSet_GenerateWithoutOffering_Patch
{
    private const string TargetKey = "RWD-01";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(RewardsSet __instance, ref Task __result)
    {
        if (!SoloSession.IsActive || __instance.Room == null || __instance.Player == null)
        {
            return true;
        }

        int roomKey = RuntimeHelpers.GetHashCode(__instance.Room);
        if (!RewardDedupeGuard.TryMarkGenerated(roomKey, __instance.Player.NetId))
        {
            __result = Task.CompletedTask;
            return false;
        }

        return true;
    }
}

/// <summary>
/// Purpose: Align foreground control to each local slot's genuine RewardsSet before Offer() opens NRewardsScreen (RWD-02).
/// Never copies or mirrors rewards across characters (INV-3).
/// Trigger: RewardsSet.Offer()
/// Toggle: RWD-02 | PatchTargets Key: RWD-02
/// </summary>
[HarmonyPatch]
internal static class RewardsSet_Offer_Patch
{
    private const string TargetKey = "RWD-02";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(RewardsSet __instance)
    {
        if (!SoloSession.IsActive || __instance.Player == null)
        {
            return;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(__instance.Player.NetId);
        if (slot == null)
        {
            return;
        }

        SoloLog.Event("reward-open", $"slot={slot.Index} player={__instance.Player.NetId} count={__instance.Rewards.Count}");
        if (!LocalContext.IsMe(__instance.Player))
        {
            ControlAuthority.ForceAlign(__instance.Player.NetId, "RewardsSet.Offer");
        }
    }
}
