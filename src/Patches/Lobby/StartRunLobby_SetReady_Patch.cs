using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using SoloCoop.Core;
using SoloCoop.Runtime.Lobby;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Lobby;

/// <summary>
/// Purpose: Auto-ready pseudo-peers P2..Pn before Host ready triggers BeginRunForAllPlayersIfAllReady.
/// Trigger: StartRunLobby.SetReady(bool)
/// Toggle: LBY-06 | PatchTargets Key: LBY-06
/// </summary>
[HarmonyPatch]
internal static class StartRunLobby_SetReady_Patch
{
    private const string TargetKey = "LBY-06";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(bool ready)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SoloLobbyCoordinator.SyncPseudoPeersReady(ready);
    }
}
