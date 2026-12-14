using System;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.GameActions;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// Purpose: Align INV-1 ownership before UsePotionAction executes and guard ActionRunning signal in Finalizer (CMB-14).
/// Trigger: UsePotionAction.ExecuteAction()
/// Toggle: CMB-14 | PatchTargets Key: CMB-14
/// </summary>
[HarmonyPatch]
internal static class UsePotionAction_Watchdog_Patch
{
    private const string TargetKey = "CMB-14";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(UsePotionAction __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SwitchGuard.NotifyFlowBlock(SwitchGuard.ActionRunning, true);
        ControlAuthority.ForceAlign(__instance.OwnerId, "UsePotionAction");
    }

    private static void Postfix(ref Task __result)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        if (__result == null || __result.IsCompleted)
        {
            SwitchGuard.NotifyFlowBlock(SwitchGuard.ActionRunning, false);
            return;
        }

        __result = GuardAsync(__result);
    }

    private static async Task GuardAsync(Task inner)
    {
        try
        {
            await inner;
        }
        catch (Exception ex)
        {
            SoloLog.Error("UsePotionAction threw exception; released action-running guard", ex);
            throw;
        }
        finally
        {
            if (SoloSession.IsActive)
            {
                SwitchGuard.NotifyFlowBlock(SwitchGuard.ActionRunning, false);
            }
        }
    }
}
