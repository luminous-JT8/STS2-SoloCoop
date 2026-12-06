using System;
using System.Reflection;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Combat;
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
