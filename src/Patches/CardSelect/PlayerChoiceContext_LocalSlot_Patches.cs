using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.TestSupport;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.CardSelect;

/// <summary>
/// 用途：修复跨角色药水（如攻击药水、无色药水、技能药水、能力药水）及跨角色 Hook 触发选牌时，
/// HookPlayerChoiceContext._localPlayerId 仍停留在触发者而非选牌者，导致 RequestEnqueueHookAction 未调用、
/// 选牌界面无法弹出且药水白费的问题（SEL-03A）。
/// </summary>
[HarmonyPatch]
internal static class HookPlayerChoiceContext_SignalBegun_Patch
{
    private const string TargetKey = "SEL-03A";

    private static readonly AccessTools.FieldRef<HookPlayerChoiceContext, ulong>? LocalPlayerIdRef =
        ReflectionCache.GetFieldRef<HookPlayerChoiceContext, ulong>("_localPlayerId");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(HookPlayerChoiceContext __instance, Player chooser, PlayerChoiceOptions options)
    {
        if (!SoloSession.IsActive || __instance == null || chooser == null || LocalPlayerIdRef == null)
        {
            return;
        }

        // 所有本地槽位均由本机托管，将 _localPlayerId 对齐到选牌者，确保 Hook 动作正常入队执行
        if (SoloSession.Slots.ByNetId(chooser.NetId) != null)
        {
            LocalPlayerIdRef(__instance) = chooser.NetId;
        }
    }
}

/// <summary>
/// 用途：确保 HookPlayerChoiceContext 选牌结束时 _localPlayerId 与动作所属本地槽位一致，
/// 保证 RequestResumeActionAfterPlayerChoice 正常唤醒后续结算（SEL-03B）。
/// </summary>
[HarmonyPatch]
internal static class HookPlayerChoiceContext_SignalEnded_Patch
{
    private const string TargetKey = "SEL-03B";

    private static readonly AccessTools.FieldRef<HookPlayerChoiceContext, ulong>? LocalPlayerIdRef =
        ReflectionCache.GetFieldRef<HookPlayerChoiceContext, ulong>("_localPlayerId");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(HookPlayerChoiceContext __instance)
    {
        if (!SoloSession.IsActive || __instance?.GameAction == null || LocalPlayerIdRef == null)
        {
            return;
        }

        ulong ownerId = __instance.GameAction.OwnerId;
        if (SoloSession.Slots.ByNetId(ownerId) != null)
        {
            LocalPlayerIdRef(__instance) = ownerId;
        }
    }
}

/// <summary>
/// 用途：当 GameAction 选牌期间视角切换至其他本地槽位时，选牌结束后 Action.OwnerId != LocalContext.NetId
/// 会导致原版跳过 RequestResumeActionAfterPlayerChoice 而挂起，此处为所有本地槽位兜底唤醒（SEL-03C）。
/// </summary>
[HarmonyPatch]
internal static class GameActionPlayerChoiceContext_SignalEnded_Patch
{
    private const string TargetKey = "SEL-03C";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(GameActionPlayerChoiceContext __instance)
    {
        if (!SoloSession.IsActive || __instance?.Action == null || TestFlags.ShouldSendResumeForRemotePlayers)
        {
            return;
        }

        ulong ownerId = __instance.Action.OwnerId;
        if (ownerId != LocalContext.NetId && SoloSession.Slots.ByNetId(ownerId) != null)
        {
            RunManager.Instance?.ActionQueueSynchronizer?.RequestResumeActionAfterPlayerChoice(__instance.Action);
        }
    }
}
