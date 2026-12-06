using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Net;

/// <summary>
/// Purpose: Suppress remote player intent bubbles in SoloCoop sessions.
/// Trigger: NMultiplayerPlayerIntentHandler.Create(Player)
/// Toggle: NET-04B | PatchTargets Key: NET-04B
/// </summary>
[HarmonyPatch]
internal static class NMultiplayerPlayerIntentHandler_Create_Patch
{
    private const string TargetKey = "NET-04B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(ref NMultiplayerPlayerIntentHandler? __result)
    {
        if (!SoloSession.IsActive)
        {
            return true;
        }

        __result = null;
        return false;
    }
}
