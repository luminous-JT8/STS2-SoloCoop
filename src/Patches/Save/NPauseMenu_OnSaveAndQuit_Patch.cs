using System.Reflection;
using HarmonyLib;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Save;

/// <summary>
/// Purpose: Cleanly abort active sequences and clear transient guards before Save & Quit / Restart Room (SAV-03).
/// Trigger: NPauseMenu.OnSaveAndQuitButtonPressed(NButton)
/// Toggle: SAV-03 | PatchTargets Key: SAV-03
/// </summary>
[HarmonyPatch]
internal static class NPauseMenu_OnSaveAndQuit_Patch
{
    private const string TargetKey = "SAV-03";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SequenceCoordinator.Abort("pause-save-and-quit");
        TurnFlowController.Reset();
        RewardDedupeGuard.Clear();
        Rewards.RewardsSet_Offer_Patch.ResetGate();
        SwitchGuard.ClearAll();
        SoloLog.Info("Cleaned transient SoloCoop state before Save & Quit / Restart.");
    }
}
