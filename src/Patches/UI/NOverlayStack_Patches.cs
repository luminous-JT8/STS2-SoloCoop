using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.UI;

internal static class OverlaySwitchPolicy
{
    public static bool IsBlockingOverlay(NOverlayStack stack)
    {
        if (stack.ScreenCount <= 0)
        {
            return false;
        }

        // Allow switching character perspective while NRewardsScreen itself is the top overlay
        // so players can inspect another slot's HP/deck/relics/potions before claiming rewards.
        // Sub-modals pushed above NRewardsScreen (e.g. card/relic pickers) still block switching.
        return stack.Peek() is not NRewardsScreen;
    }
}

/// <summary>
/// Purpose: Report modal overlay presence to SwitchGuard when overlays are pushed.
/// Trigger: NOverlayStack.Push(IOverlayScreen)
/// Toggle: UIX-01A | PatchTargets Key: UIX-01A
/// </summary>
[HarmonyPatch]
internal static class NOverlayStack_Push_Patch
{
    private const string TargetKey = "UIX-01A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NOverlayStack __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SwitchGuard.NotifyFlowBlock(SwitchGuard.OverlayModal, OverlaySwitchPolicy.IsBlockingOverlay(__instance));
    }
}

/// <summary>
/// Purpose: Update modal overlay signal in SwitchGuard when overlays are removed.
/// Trigger: NOverlayStack.Remove(IOverlayScreen)
/// Toggle: UIX-01B | PatchTargets Key: UIX-01B
/// </summary>
[HarmonyPatch]
internal static class NOverlayStack_Remove_Patch
{
    private const string TargetKey = "UIX-01B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NOverlayStack __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        bool hasBlockingOverlay = OverlaySwitchPolicy.IsBlockingOverlay(__instance);
        SwitchGuard.NotifyFlowBlock(SwitchGuard.OverlayModal, hasBlockingOverlay);
        bool handSelecting = GameSessionBridge.CombatUiAdapter.ActiveHand is { IsInCardSelection: true };
        if (!hasBlockingOverlay && !handSelecting)
        {
            SwitchGuard.NotifyFlowBlock(SwitchGuard.CardSelectOpen, false);
            ControlAuthority.PopForeground(ForegroundSource.OverlaySelection);
        }
    }
}
