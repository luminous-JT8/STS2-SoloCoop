using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// Purpose: Bind NTopBar and attach all run Players to SoloSession / ControlAuthority on run start.
/// Trigger: NTopBar.Initialize(IRunState)
/// Toggle: CMB-09 | PatchTargets Key: CMB-09
/// </summary>
[HarmonyPatch]
internal static class NTopBar_Initialize_Patch
{
    private const string TargetKey = "CMB-09";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NTopBar __instance, IRunState runState)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        GameSessionBridge.OnTopBarInitialized(__instance, runState);
    }
}
