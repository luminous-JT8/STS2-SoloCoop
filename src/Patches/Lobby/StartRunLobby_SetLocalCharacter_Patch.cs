using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using SoloCoop.Core;
using SoloCoop.Runtime.Lobby;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Lobby;

/// <summary>
/// Purpose: Route character selection in StartRunLobby to the currently edited slot (P1..P4).
/// Trigger: StartRunLobby.SetLocalCharacter(CharacterModel, bool)
/// Toggle: LBY-05 | PatchTargets Key: LBY-05
/// </summary>
[HarmonyPatch]
internal static class StartRunLobby_SetLocalCharacter_Patch
{
    private const string TargetKey = "LBY-05";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(StartRunLobby __instance, CharacterModel character, bool isRotatingDread)
    {
        if (!SoloSession.IsActive)
        {
            return true;
        }

        return SoloLobbyCoordinator.HandleCharacterSelection(__instance, character, isRotatingDread);
    }
}
