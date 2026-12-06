using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using SoloCoop.Core;
using SoloCoop.Runtime.Lobby;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.Lobby;

namespace SoloCoop.Patches.Lobby;

/// <summary>
/// Purpose: Bootstrap local pseudo-peers and attach SquadDockBar when entering character select in SoloCoop.
/// Trigger: NCharacterSelectScreen.InitializeMultiplayerAsHost(INetGameService, int)
/// Toggle: LBY-03 | PatchTargets Key: LBY-03
/// </summary>
[HarmonyPatch]
internal static class NCharacterSelectScreen_InitializeMultiplayerAsHost_Patch
{
    private const string TargetKey = "LBY-03";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NCharacterSelectScreen __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SoloLobbyCoordinator.OnCharacterSelectInitialized(__instance);
        SquadDockBar.Attach(__instance);
    }
}
