using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.UI;

internal static class OverlaySwitchPolicy
{
    /// <summary>
    /// 是否存在阻断“自动跳转”（如回合初/回合末自动切人）的覆盖层。
    /// 奖励主界面允许一切切换；其余弹窗均阻断自动跳转，防止打断选牌。
    /// </summary>
    public static bool IsBlockingOverlay(NOverlayStack? stack)
    {
        if (stack == null || !GodotObject.IsInstanceValid(stack) || stack.ScreenCount <= 0)
        {
            return false;
        }

        return stack.Peek() is not NRewardsScreen;
    }

    /// <summary>
    /// 是否存在阻断“玩家手动切视角”的强模态覆盖层。
    /// 战斗进行中的卡牌选择弹窗（如工具箱、发现、抽弃牌堆网格选牌）允许玩家手动切视角查看队友手牌/牌堆/遗物/药水。
    /// </summary>
    public static bool IsHardBlockingOverlay(NOverlayStack? stack)
    {
        if (!IsBlockingOverlay(stack))
        {
            return false;
        }

        IOverlayScreen? top = stack!.Peek();
        if (CombatManager.Instance.IsInProgress && top is ICardSelectionScreen)
        {
            return false;
        }

        return true;
    }

    public static bool IsChoiceOverlay(NOverlayStack? stack)
    {
        if (stack == null || !GodotObject.IsInstanceValid(stack) || stack.ScreenCount <= 0)
        {
            return false;
        }

        return stack.Peek() is ICardSelectionScreen or NChooseARelicSelection;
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
        SwitchGuard.NotifyFlowBlock(SwitchGuard.OverlayHardModal, OverlaySwitchPolicy.IsHardBlockingOverlay(__instance));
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
        SwitchGuard.NotifyFlowBlock(SwitchGuard.OverlayHardModal, OverlaySwitchPolicy.IsHardBlockingOverlay(__instance));
        bool handSelecting = HandSelectionBridge.HasPendingSelection(GameSessionBridge.CombatUiAdapter.ActiveHand);
        if (!hasBlockingOverlay && !handSelecting)
        {
            SwitchGuard.NotifyFlowBlock(SwitchGuard.CardSelectOpen, false);
            ControlAuthority.PopForeground(ForegroundSource.OverlaySelection);
        }
    }
}
