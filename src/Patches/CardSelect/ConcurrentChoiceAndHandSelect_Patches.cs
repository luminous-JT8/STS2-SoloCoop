using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.CardSelection;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Actions;
using MegaCrit.Sts2.Core.GameActions;
using MegaCrit.Sts2.Core.GameActions.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using SoloCoop.Core;
using SoloCoop.Patches.UI;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.CardSelect;

/// <summary>
/// 用途：在手牌选牌启动瞬间登记选牌拥有者槽位与原始选牌模式（SEL-02），
/// 支持选牌期间自由切换至队友视角查看手牌/牌堆/遗物/药水并在切回时无损恢复。
/// </summary>
[HarmonyPatch]
internal static class NPlayerHand_SelectCards_Patch
{
    private const string TargetKey = "SEL-02";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(CardSelectorPrefs prefs, AbstractModel? source, NPlayerHand.Mode mode)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        ulong ownerNetId = LocalContext.NetId ?? ControlAuthority.CurrentNetId;
        if (ownerNetId != 0UL)
        {
            ControlAuthority.ForceAlign(ownerNetId, "NPlayerHand.SelectCards");
            HandSelectionBridge.BeginSelection(ownerNetId, mode, prefs);
        }
    }
}

/// <summary>
/// 用途：多角色回合初同时触发选牌效果（如工具箱、赌徒筹码、烘焙手套、放电异虾注能选牌卡）时，
/// 串行化尚未启动的 GenericHookGameAction，防止同一帧弹出多个选牌界面覆盖单例 NPlayerHand._selectionCompletionSource（ACT-01）。
/// </summary>
[HarmonyPatch]
internal static class ActionQueueSet_GetReadyAction_Patch
{
    private const string TargetKey = "ACT-01";

    private static readonly FieldInfo? ActionQueuesField =
        AccessTools.Field(typeof(ActionQueueSet), "_actionQueues");

    private static FieldInfo? _queueActionsField;
    private static Func<ActionQueueSet, IList?>? _getQueuesDelegate;
    private static Func<object, IList<GameAction>?>? _getActionsDelegate;

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(ActionQueueSet __instance, ref GameAction? __result)
    {
        if (!SoloSession.IsActive || __result is not GenericHookGameAction { State: GameActionState.WaitingForExecution })
        {
            return;
        }

        if (HandSelectionBridge.HasPendingSelection(GameSessionBridge.CombatUiAdapter.ActiveHand)
            || OverlaySwitchPolicy.IsChoiceOverlay(NOverlayStack.Instance)
            || HasAnyQueueGatheringChoice(__instance))
        {
            __result = null;
        }
    }

    private static bool HasAnyQueueGatheringChoice(ActionQueueSet queueSet)
    {
        if (_getQueuesDelegate == null && ActionQueuesField != null)
        {
            // 缓存读取 _actionQueues 的强类型委托，消除高频 GetReadyAction 的反射 Invoke 开销
            FieldInfo fi = ActionQueuesField;
            _getQueuesDelegate = qs => fi.GetValue(qs) as IList;
        }

        IList? queues = _getQueuesDelegate?.Invoke(queueSet);
        if (queues == null)
        {
            return false;
        }

        for (int i = 0; i < queues.Count; i++)
        {
            object? queue = queues[i];
            if (queue == null)
            {
                continue;
            }

            if (_getActionsDelegate == null)
            {
                _queueActionsField ??= AccessTools.Field(queue.GetType(), "actions");
                if (_queueActionsField != null)
                {
                    FieldInfo af = _queueActionsField;
                    _getActionsDelegate = q => af.GetValue(q) as IList<GameAction>;
                }
            }

            IList<GameAction>? actions = _getActionsDelegate?.Invoke(queue);
            if (actions is { Count: > 0 } && actions[0].State == GameActionState.GatheringPlayerChoice)
            {
                return true;
            }
        }

        return false;
    }
}
