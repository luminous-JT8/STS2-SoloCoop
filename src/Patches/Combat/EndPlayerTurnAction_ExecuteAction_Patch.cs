using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.GameActions;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// Purpose: Advance control to the next alive pending slot after a local player ends their turn.
/// Trigger: EndPlayerTurnAction.ExecuteAction()
/// Toggle: CMB-02 | PatchTargets Key: CMB-02
/// </summary>
[HarmonyPatch]
internal static class EndPlayerTurnAction_ExecuteAction_Patch
{
    private const string TargetKey = "CMB-02";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(EndPlayerTurnAction __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        TurnFlowController.OnPlayerEndedTurn(__instance.OwnerId);
    }
}

/// <summary>
/// Purpose: In multiplayer, CombatManager.AfterAllPlayersReadyToEndTurn only enqueues
/// ReadyToBeginEnemyTurnAction for LocalContext.GetMe(). In SoloCoop, mark all other local
/// slots ready to begin enemy turn as soon as Phase 1 finishes so turn transition never deadlocks (CMB-02B).
/// Trigger: ReadyToBeginEnemyTurnAction.ExecuteAction()
/// Toggle: CMB-02B | PatchTargets Key: CMB-02B
/// </summary>
[HarmonyPatch]
internal static class ReadyToBeginEnemyTurnAction_ExecuteAction_Patch
{
    private const string TargetKey = "CMB-02B";

    private static readonly AccessTools.FieldRef<ReadyToBeginEnemyTurnAction, Player>? PlayerRef =
        ReflectionCache.GetFieldRef<ReadyToBeginEnemyTurnAction, Player>("_player");

    private static readonly AccessTools.FieldRef<ReadyToBeginEnemyTurnAction, Func<Task>?>? ActionRef =
        ReflectionCache.GetFieldRef<ReadyToBeginEnemyTurnAction, Func<Task>?>("_actionDuringEnemyTurn");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(ReadyToBeginEnemyTurnAction __instance)
    {
        if (!SoloSession.IsActive || PlayerRef == null)
        {
            return;
        }

        Player? actor = PlayerRef(__instance);
        ICombatState? combatState = actor?.Creature?.CombatState;
        if (combatState == null)
        {
            return;
        }

        Func<Task>? actionDuringEnemyTurn = ActionRef != null ? ActionRef(__instance) : null;
        foreach (Player other in combatState.Players)
        {
            if (other == null || ReferenceEquals(other, actor))
            {
                continue;
            }

            if (SoloSession.Slots.ByNetId(other.NetId) != null)
            {
                CombatManager.Instance.SetReadyToBeginEnemyTurn(other, actionDuringEnemyTurn);
            }
        }
    }
}

/// <summary>
/// 在玩家回合开始抽牌（SetupPlayerTurn）之前提前切回第一位存活角色，
/// 彻底消除“以角色2结束回合后，下一回合先闪现角色2手牌再跳回角色1”的视觉闪烁（CMB-08）。
/// </summary>
[HarmonyPatch]
internal static class Hook_BeforeSideTurnStart_Patch
{
    private const string TargetKey = "CMB-08";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(CombatSide side, IReadOnlyList<Creature>? participants)
    {
        if (!SoloSession.IsActive || side != CombatSide.Player)
        {
            return;
        }

        // 优先从本回合实际行动的参与者中选取槽位号最小的存活本地角色（兼容单人额外回合）
        int preferredSlot = -1;
        if (participants != null)
        {
            for (int i = 0; i < participants.Count; i++)
            {
                Creature? creature = participants[i];
                if (creature == null || !creature.IsAlive || creature.Player == null)
                {
                    continue;
                }

                SlotInfo? slot = SoloSession.Slots.ByNetId(creature.Player.NetId);
                if (slot != null && (preferredSlot < 0 || slot.Index < preferredSlot))
                {
                    preferredSlot = slot.Index;
                }
            }
        }

        TurnFlowController.OnPlayerTurnStarted(preferredSlot);
    }
}

/// <summary>
/// 同步多人模式下「撤销结束回合（TryUndoReadyToEndTurn）」到 TurnFlowController（CMB-02C），
/// 防止队友随后结束回合时漏切回已撤销结束回合的角色。
/// </summary>
[HarmonyPatch]
internal static class CombatManager_TryUndoReadyToEndTurn_Patch
{
    private const string TargetKey = "CMB-02C";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(CombatManager __instance, Player player)
    {
        if (!SoloSession.IsActive || player == null)
        {
            return;
        }

        if (!__instance.IsPlayerReadyToEndTurn(player))
        {
            TurnFlowController.OnPlayerUndidEndTurn(player.NetId);
        }
    }
}
