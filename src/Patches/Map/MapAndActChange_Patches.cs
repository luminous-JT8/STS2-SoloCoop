using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Map;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Map;

/// <summary>
/// Purpose: Auto-cast matching map node votes for all remaining local slots when the controlled slot clicks a node.
/// Trigger: MapSelectionSynchronizer.OnLocalPlayerVotedFor(MapCoord)
/// Toggle: MAP-01 | PatchTargets Key: MAP-01
/// </summary>
[HarmonyPatch]
internal static class MapSelectionSynchronizer_OnLocalPlayerVotedFor_Patch
{
    private const string TargetKey = "MAP-01";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(MapSelectionSynchronizer __instance, MapCoord coord)
    {
        if (!SoloSession.IsActive || VoteAutoCompleter.IsAutoFilling)
        {
            return;
        }

        VoteAutoCompleter.FillRemainingSlots(
            "map-node",
            _ => __instance.OnLocalPlayerVotedFor(coord),
            includeDead: true);
    }
}

/// <summary>
/// Purpose: Reset active sequences and return focus to first alive slot when entering a new map room.
/// Trigger: MapSelectionSynchronizer.BeforeBeginningMoveToNewMapCoord()
/// Toggle: MAP-04 | PatchTargets Key: MAP-04
/// </summary>
[HarmonyPatch]
internal static class MapSelectionSynchronizer_BeforeMove_Patch
{
    private const string TargetKey = "MAP-04";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SequenceCoordinator.Abort("map-room-transition");
        ControlAuthority.SwitchToFirstAliveSlot(SwitchReason.Restore);
    }
}

/// <summary>
/// Purpose: Auto-ready all remaining local slots for Act transition once the controlled slot clicks proceed.
/// Trigger: ActChangeSynchronizer.SetLocalPlayerReady()
/// Toggle: MAP-02 | PatchTargets Key: MAP-02
/// </summary>
[HarmonyPatch]
internal static class ActChangeSynchronizer_SetLocalPlayerReady_Patch
{
    private const string TargetKey = "MAP-02";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(ActChangeSynchronizer __instance)
    {
        if (!SoloSession.IsActive || VoteAutoCompleter.IsAutoFilling)
        {
            return;
        }

        VoteAutoCompleter.FillRemainingSlots(
            "act-change",
            _ => __instance.SetLocalPlayerReady(),
            includeDead: true);
    }
}
