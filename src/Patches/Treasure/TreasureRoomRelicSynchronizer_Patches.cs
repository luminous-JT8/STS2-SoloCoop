using System.Reflection;
using Godot;
using HarmonyLib;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Treasure;

/// <summary>
/// Purpose: Start per-character Treasure Room relic selection sequence.
/// Trigger: TreasureRoomRelicSynchronizer.BeginRelicPicking()
/// Toggle: TRS-01A | PatchTargets Key: TRS-01A
/// </summary>
[HarmonyPatch]
internal static class TreasureRoomRelicSynchronizer_BeginRelicPicking_Patch
{
    private const string TargetKey = "TRS-01A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SequenceToken token = SequenceCoordinator.BeginForAliveSlots(SequenceKind.Treasure);
        SequenceCoordinator.AdvanceControlIfActive(token);
    }
}

/// <summary>
/// Purpose: Advance to the next pending local slot after picking a treasure relic.
/// Trigger: TreasureRoomRelicSynchronizer.PickRelicLocally(int?)
/// Toggle: TRS-01B | PatchTargets Key: TRS-01B
/// </summary>
[HarmonyPatch]
internal static class TreasureRoomRelicSynchronizer_PickRelicLocally_Patch
{
    private const string TargetKey = "TRS-01B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SequenceToken token = SequenceCoordinator.ActiveToken;
        if (token.IsValid && token.Kind == SequenceKind.Treasure && ControlAuthority.CurrentSlot != null)
        {
            SequenceCoordinator.MarkDone(token, ControlAuthority.CurrentSlot.Index);
            Callable.From(() => SequenceCoordinator.AdvanceControlIfActive(token)).CallDeferred();
        }
    }
}

/// <summary>
/// Purpose: Abort active treasure sequence cleanly when exiting the treasure room.
/// Trigger: TreasureRoomRelicSynchronizer.OnRoomExited()
/// Toggle: TRS-01C | PatchTargets Key: TRS-01C
/// </summary>
[HarmonyPatch]
internal static class TreasureRoomRelicSynchronizer_OnRoomExited_Patch
{
    private const string TargetKey = "TRS-01C";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        if (SequenceCoordinator.ActiveToken.Kind == SequenceKind.Treasure)
        {
            SequenceCoordinator.Abort("treasure-room-exited");
        }
    }
}
