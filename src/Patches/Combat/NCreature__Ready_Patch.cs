using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Combat;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.Badges;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// Purpose: Attach slot color badge and focus ring to every friendly player/pet NCreature node.
/// Trigger: NCreature._Ready()
/// Toggle: CMB-11 | PatchTargets Key: CMB-11
/// </summary>
[HarmonyPatch]
internal static class NCreature__Ready_Patch
{
    private const string TargetKey = "CMB-11";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NCreature __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SlotBadgeDecorator.Attach(__instance);
    }
}
