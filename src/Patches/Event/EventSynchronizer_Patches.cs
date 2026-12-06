using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Event;

/// <summary>
/// Purpose: Start a per-character Event sequence when entering a non-shared event (or shared event with manual vote).
/// Trigger: EventSynchronizer.BeginEvent(EventModel, bool, Action<EventModel>)
/// Toggle: EVT-01A | PatchTargets Key: EVT-01A
/// </summary>
[HarmonyPatch]
internal static class EventSynchronizer_BeginEvent_Patch
{
    private const string TargetKey = "EVT-01A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(EventSynchronizer __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        if (!__instance.IsShared || !SoloConfig.Current.SharedEventAutoFollow)
        {
            SequenceToken token = SequenceCoordinator.BeginForAliveSlots(SequenceKind.Event);
            SequenceCoordinator.AdvanceControlIfActive(token);
        }
    }
}

/// <summary>
/// Purpose: Handle both event modes on option submission:
/// - Shared event (with SharedEventAutoFollow=true): auto-vote same option for remaining slots;
/// - Independent event: mark current slot done and CallDeferred advance to the next pending slot.
/// Trigger: EventSynchronizer.ChooseLocalOption(int)
/// Toggle: EVT-01B | PatchTargets Key: EVT-01B
/// </summary>
[HarmonyPatch]
internal static class EventSynchronizer_ChooseLocalOption_Patch
{
    private const string TargetKey = "EVT-01B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(EventSynchronizer __instance, int index)
    {
        if (!SoloSession.IsActive || VoteAutoCompleter.IsAutoFilling)
        {
            return;
        }

        if (__instance.IsShared && SoloConfig.Current.SharedEventAutoFollow)
        {
            VoteAutoCompleter.FillRemainingSlots(
                "shared-event",
                _ => __instance.ChooseLocalOption(index),
                includeDead: false);
            return;
        }

        SequenceToken token = SequenceCoordinator.ActiveToken;
        if (token.IsValid && token.Kind == SequenceKind.Event && ControlAuthority.CurrentSlot != null)
        {
            SequenceCoordinator.MarkDone(token, ControlAuthority.CurrentSlot.Index);
            Callable.From(() => SequenceCoordinator.AdvanceControlIfActive(token)).CallDeferred();
        }
    }
}
