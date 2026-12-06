using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// Purpose: Keep all friendly creatures' (players & pets) HP/Block bars permanently visible during combat.
/// Trigger: NCreatureStateDisplay.AnimateOut() & HideNameplate()
/// Toggle: CMB-10A / CMB-10B | PatchTargets Key: CMB-10A / CMB-10B
/// </summary>
[HarmonyPatch]
internal static class NCreatureStateDisplay_AnimateOut_Patch
{
    private const string TargetKey = "CMB-10A";

    private static readonly AccessTools.FieldRef<NCreatureStateDisplay, Creature?> CreatureRef =
        ReflectionCache.GetFieldRef<NCreatureStateDisplay, Creature?>("_creature")!;

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NCreatureStateDisplay __instance)
    {
        if (!SoloSession.IsActive || CreatureRef == null)
        {
            return true;
        }

        Creature? c = CreatureRef(__instance);
        if (c != null && (c.IsPlayer || c.PetOwner != null))
        {
            return false;
        }

        return true;
    }
}

[HarmonyPatch]
internal static class NCreatureStateDisplay_HideNameplate_Patch
{
    private const string TargetKey = "CMB-10B";

    private static readonly AccessTools.FieldRef<NCreatureStateDisplay, Creature?> CreatureRef =
        ReflectionCache.GetFieldRef<NCreatureStateDisplay, Creature?>("_creature")!;

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NCreatureStateDisplay __instance)
    {
        if (!SoloSession.IsActive || CreatureRef == null)
        {
            return true;
        }

        Creature? c = CreatureRef(__instance);
        if (c != null && (c.IsPlayer || c.PetOwner != null))
        {
            return false;
        }

        return true;
    }
}
