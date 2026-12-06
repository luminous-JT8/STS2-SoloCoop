using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Combat;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// Purpose: Bind NCombatUi to CombatUiRebindAdapter, PartyHudStrip, and live SwitchGuard probes when combat UI activates.
/// Trigger: NCombatUi.Activate(CombatState)
/// Toggle: CMB-07 | PatchTargets Key: CMB-07
/// </summary>
[HarmonyPatch]
internal static class NCombatUi_Activate_Patch
{
    private const string TargetKey = "CMB-07";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NCombatUi __instance, CombatState state)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        GameSessionBridge.OnCombatUiActivated(__instance, state);
    }
}
