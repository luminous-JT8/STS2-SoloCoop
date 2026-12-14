using System;
using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using SoloCoop.Core;
using SoloCoop.Runtime.Lobby;
using SoloCoop.Runtime.Session;
using SoloCoop.UI;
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

/// <summary>
/// 用途：允许直接点击大厅右侧原版队友卡片（NRemoteLobbyPlayer）切换当前编辑的角色槽位并高亮反馈（LBY-07）。
/// </summary>
[HarmonyPatch]
internal static class NRemoteLobbyPlayer__Ready_Patch
{
    private const string TargetKey = "LBY-07";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NRemoteLobbyPlayer __instance)
    {
        if (!SoloSession.IsActive || __instance == null)
        {
            return;
        }

        __instance.MouseFilter = Control.MouseFilterEnum.Stop;
        __instance.MouseDefaultCursorShape = Control.CursorShape.PointingHand;

        void RefreshHighlight()
        {
            if (!GodotObject.IsInstanceValid(__instance))
            {
                return;
            }

            SlotInfo? slot = SoloSession.Slots.ByNetId(__instance.PlayerId);
            bool isEditing = slot != null && SoloLobbyCoordinator.EditingSlot == slot.Index;
            __instance.Modulate = isEditing ? new Color(1.12f, 1.06f, 0.88f, 1f) : Colors.White;
        }

        Action refreshAction = RefreshHighlight;
        SoloLobbyCoordinator.LobbyUiChanged += refreshAction;
        __instance.TreeExited += () => SoloLobbyCoordinator.LobbyUiChanged -= refreshAction;

        __instance.GuiInput += @event =>
        {
            if (!SoloSession.IsActive || @event is not InputEventMouseButton mb
                || mb.ButtonIndex != MouseButton.Left || mb.Pressed)
            {
                return;
            }

            SlotInfo? slot = SoloSession.Slots.ByNetId(__instance.PlayerId);
            if (slot != null)
            {
                SoloLobbyCoordinator.SetEditingSlot(slot.Index);
                __instance.GetViewport()?.SetInputAsHandled();
            }
        };

        RefreshHighlight();
    }
}
