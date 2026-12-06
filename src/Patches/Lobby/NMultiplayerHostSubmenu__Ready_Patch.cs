using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using SoloCoop.Core;
using SoloCoop.Runtime.Lobby;
using SoloCoop.UI;

namespace SoloCoop.Patches.Lobby;

/// <summary>
/// Purpose: Inject the "单人多角色 (Solo Co-op)" entry button into the Multiplayer Host submenu.
/// Trigger: NMultiplayerHostSubmenu._Ready()
/// Toggle: LBY-01 | PatchTargets Key: LBY-01
/// </summary>
[HarmonyPatch]
internal static class NMultiplayerHostSubmenu__Ready_Patch
{
    private const string TargetKey = "LBY-01";
    private const string ButtonName = "SoloCoopHostButton";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NMultiplayerHostSubmenu __instance)
    {
        if (__instance.FindChild(ButtonName, recursive: true, owned: false) != null)
        {
            return;
        }

        Control? container = __instance.GetNodeOrNull<Control>("%ButtonContainer");
        if (container == null)
        {
            SoloLog.Warn("LBY-01: %ButtonContainer not found on NMultiplayerHostSubmenu.");
            return;
        }

        bool compatible = ModEntry.LastAuditReport?.CriticalOk ?? true;
        Button btn = new()
        {
            Name = ButtonName,
            Text = compatible ? "单人多角色\n(Solo Co-op 2-4P)" : "单人多角色\n[版本不兼容]",
            CustomMinimumSize = new Vector2(210, 88),
            Disabled = !compatible,
        };
        StyleBoxFlat style = new()
        {
            BgColor = SlotTheme.GetColor(1).ToGodotColor(compatible ? 0.30f : 0.15f),
            BorderColor = compatible ? SlotTheme.FocusGold.ToGodotColor() : Colors.Red,
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
        };
        btn.AddThemeStyleboxOverride("normal", style);
        btn.Pressed += () => SoloLobbyCoordinator.LaunchFromHostSubmenu(__instance);
        container.AddChild(btn);
    }
}
