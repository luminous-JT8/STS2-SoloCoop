using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using SoloCoop.Core;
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
