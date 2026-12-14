using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Event;

/// <summary>
/// Purpose: Bind active NEventRoom into EventRoomRebindAdapter so switching slots swaps the visible EventModel/options.
/// Trigger: NEventRoom._Ready()
/// Toggle: EVT-02 | PatchTargets Key: EVT-02
/// </summary>
[HarmonyPatch]
internal static class NEventRoom__Ready_Patch
{
    private const string TargetKey = "EVT-02";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NEventRoom __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        GameSessionBridge.OnEventRoomReady(__instance);
    }
}

/// <summary>
/// Purpose: Prevent clicking "Proceed" on a finished slot's independent event from exiting the room
/// while other alive party members have not finished their independent event yet; instead advance to the next pending slot.
/// Trigger: NEventRoom.OptionButtonClicked(EventOption, int)
/// Toggle: EVT-03 | PatchTargets Key: EVT-03
/// </summary>
[HarmonyPatch]
internal static class NEventRoom_OptionButtonClicked_Patch
{
    private const string TargetKey = "EVT-03";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(EventOption? option)
    {
        if (!SoloSession.IsActive || option is not { IsProceed: true })
        {
            return true;
        }

        SequenceToken token = SequenceCoordinator.ActiveToken;
        if (!token.IsValid || token.Kind != SequenceKind.Event)
        {
            return true;
        }

        if (ControlAuthority.CurrentSlot is { } cur)
        {
            EventModel? curEvent = EventSyncCompat.TryGetEventForNetId(RunManager.Instance?.EventSynchronizer, cur.NetId);
            if (curEvent is { IsFinished: true })
            {
                SequenceCoordinator.MarkDone(token, cur.Index);
            }
        }

        if (!SequenceCoordinator.IsComplete(token))
        {
            SequenceCoordinator.AdvanceControlIfActive(token);
            return false;
        }

        return true;
    }
}
