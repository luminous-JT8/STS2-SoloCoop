using System;
using System.Reflection;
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

    private static Exception? Finalizer(Exception? __exception)
    {
        if (SoloSession.IsActive)
        {
            SwitchGuard.NotifyFlowBlock(SwitchGuard.ActionRunning, false);
            if (__exception != null)
            {
                SoloLog.Error("UsePotionAction threw exception; released action-running guard", __exception);
            }
        }

        return __exception;
    }
}
