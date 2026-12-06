using System.Reflection;
using HarmonyLib;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Save;

/// <summary>
/// Purpose: Clean up SoloSession, ControlAuthority, and UI adapters when leaving a run.
/// Trigger: RunManager.CleanUp(bool)
/// Toggle: SAV-04 | PatchTargets Key: SAV-04
/// </summary>
[HarmonyPatch]
internal static class RunManager_CleanUp_Patch
{
    private const string TargetKey = "SAV-04";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        GameSessionBridge.OnRunCleanedUp();
    }
}
