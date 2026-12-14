using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Multiplayer;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.PartyHud;

namespace SoloCoop.Patches.UI;

/// <summary>
/// 增强原版左侧多人队友状态栏（NMultiplayerPlayerState）：
/// 1. 战斗中全体角色实时展示能量/星数/手牌张数，战斗结束全员干净收起，根除状态撕裂与委托泄漏；
/// 2. 左键点击存活后台队友直接切换操控视角，再次点击当前主控角色或右键点击任意角色打开原版队友牌组/遗物详情。
/// </summary>
[HarmonyPatch]
internal static class NMultiplayerPlayerState__Ready_Patch
{
    private const string TargetKey = "UIX-03A";
    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NMultiplayerPlayerState __instance)
    {
        if (!SoloSession.IsActive || __instance == null)
        {
            return;
        }

        SoloNativePlayerStateTracker.Attach(__instance);
    }
}

[HarmonyPatch]
internal static class NMultiplayerPlayerState_OnCombatSetUp_Patch
{
    private const string TargetKey = "UIX-03B";
    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NMultiplayerPlayerState __instance)
    {
        if (!SoloSession.IsActive || __instance == null)
        {
            return true;
        }

        SoloNativePlayerStateTracker.Attach(__instance)?.BindCombatState();
        return false;
    }
}

[HarmonyPatch]
internal static class NMultiplayerPlayerState_OnCombatEnded_Patch
{
    private const string TargetKey = "UIX-03C";
    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NMultiplayerPlayerState __instance)
    {
        if (!SoloSession.IsActive || __instance == null)
        {
            return true;
        }

        SoloNativePlayerStateTracker.Attach(__instance)?.UnbindCombatState();
        return false;
    }
}

[HarmonyPatch]
internal static class NMultiplayerPlayerState_OnRelease_Patch
{
    private const string TargetKey = "UIX-03D";
    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NMultiplayerPlayerState __instance)
    {
        if (!SoloSession.IsActive || __instance?.Player == null)
        {
            return true;
        }

        if (NTargetManager.Instance.IsInSelection
            || NTargetManager.Instance.LastTargetingFinishedFrame == __instance.GetTree().GetFrame())
        {
            return true;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(__instance.Player.NetId);
        if (slot != null && slot.IsAlive && ControlAuthority.CurrentSlot?.Index != slot.Index)
        {
            ControlAuthority.RequestSwitch(slot.Index, SwitchReason.HudClick);
            return false;
        }

        return true;
    }
}
