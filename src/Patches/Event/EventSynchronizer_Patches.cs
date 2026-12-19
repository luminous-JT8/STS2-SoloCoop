using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Event;

internal static class EventSyncCompat
{
    /// <summary>
    /// 跨版本（v0.114.0 / v0.115.0+）安全获取指定 NetId 玩家的独立 EventModel，避免调用签名变更的 EventSynchronizer.Events。
    /// </summary>
    public static EventModel? TryGetEventForNetId(EventSynchronizer? sync, ulong netId)
    {
        if (sync == null)
        {
            return null;
        }

        try
        {
            Player? player = RunManager.Instance?.DebugOnlyGetState()?.GetPlayer(netId);
            return player != null ? sync.GetEventForPlayer(player) : null;
        }
        catch
        {
            return null;
        }
    }
}

/// <summary>
/// Purpose: Start a per-character Event sequence when entering a non-shared event (or shared event with manual vote).
/// Trigger: EventSynchronizer.BeginEvent(EventModel, bool, Action<EventModel>)
/// Toggle: EVT-01A | PatchTargets Key: EVT-01A
/// </summary>
[HarmonyPatch]
internal static class EventSynchronizer_BeginEvent_Patch
{
    private const string TargetKey = "EVT-01A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(EventSynchronizer __instance, EventModel canonicalEvent, bool isPrefinished)
    {
        // 读档恢复已完成的先古事件（isPrefinished=true）时不重复启动多角色待办序列，直接点一次继续即可离开
        if (!SoloSession.IsActive || isPrefinished || canonicalEvent is TheArchitect)
        {
            return;
        }

        if (!__instance.IsShared || !SoloConfig.Current.SharedEventAutoFollow)
        {
            SequenceToken token = SequenceCoordinator.BeginForAliveSlots(SequenceKind.Event);
            SequenceCoordinator.AdvanceControlIfActive(token);
        }
    }
}

/// <summary>
/// Purpose: Handle both event modes on option submission:
/// - Shared event (with SharedEventAutoFollow=true): auto-vote same option for remaining slots;
/// - Independent event: mark current slot done and CallDeferred advance to the next pending slot.
/// Trigger: EventSynchronizer.ChooseLocalOption(int)
/// Toggle: EVT-01B | PatchTargets Key: EVT-01B
/// </summary>
[HarmonyPatch]
internal static class EventSynchronizer_ChooseLocalOption_Patch
{
    private const string TargetKey = "EVT-01B";

    private static readonly AccessTools.FieldRef<EventSynchronizer, List<Task>>? PendingTasksRef =
        ReflectionCache.GetFieldRef<EventSynchronizer, List<Task>>("_pendingOptionTasks");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(EventSynchronizer __instance, int index)
    {
        if (!SoloSession.IsActive || VoteAutoCompleter.IsAutoFilling)
        {
            return;
        }

        if (__instance.IsShared && SoloConfig.Current.SharedEventAutoFollow)
        {
            // 原版共享事件 _playerVotes 包含全体玩家（含阵亡角色），必须 includeDead: true 否则缺票死锁
            VoteAutoCompleter.FillRemainingSlots(
                "shared-event",
                _ => __instance.ChooseLocalOption(index),
                includeDead: true);
            return;
        }

        SequenceToken token = SequenceCoordinator.ActiveToken;
        SlotInfo? actingSlot = ControlAuthority.CurrentSlot;
        if (!token.IsValid || token.Kind != SequenceKind.Event || actingSlot == null)
        {
            return;
        }

        // 手动共享事件投票模式（SharedEventAutoFollow=false）：投完当前槽位立即推进到下一未投票角色
        if (__instance.IsShared)
        {
            SequenceCoordinator.MarkDone(token, actingSlot.Index);
            Callable.From(() => SequenceCoordinator.AdvanceControlIfActive(token)).CallDeferred();
            return;
        }

        EventModel? playerEvent = EventSyncCompat.TryGetEventForNetId(__instance, actingSlot.NetId);
        List<Task>? pending = PendingTasksRef?.Invoke(__instance);
        Task? latestTask = pending is { Count: > 0 } ? pending[^1] : null;
        _ = TaskHelper.RunSafely(AwaitEventOptionAndAdvanceAsync(latestTask, playerEvent, token, actingSlot.Index));
    }

    /// <summary>
    /// 等待当前事件选项异步结算完毕（含删牌/升级选牌及多页跳转），仅在该角色事件真正完成（IsFinished）时推进到下一位。
    /// </summary>
    private static async Task AwaitEventOptionAndAdvanceAsync(
        Task? optionTask,
        EventModel? playerEvent,
        SequenceToken token,
        int actingSlotIndex)
    {
        if (optionTask != null)
        {
            try
            {
                await optionTask;
            }
            catch
            {
                // 原版 ChooseOrFinish 已处理异常并调用 FinishAfterFault
            }
        }

        if (!SoloSession.IsActive)
        {
            return;
        }

        if (playerEvent == null || playerEvent.IsFinished)
        {
            SequenceCoordinator.MarkDone(token, actingSlotIndex);
            Callable.From(() => SequenceCoordinator.AdvanceControlIfActive(token)).CallDeferred();
        }
    }
}

/// <summary>
/// Purpose: Serialize per-player shared event option execution outside VoteAutoCompleter's SilentScope
/// so shared events that open card pickers or custom rewards (e.g. MorphicGrove, PunchOff, WarHistorianRepy)
/// prompt each party member sequentially instead of stacking multiple overlays at once.
/// Trigger: EventSynchronizer.ChooseOptionForSharedEvent(uint)
/// Toggle: EVT-01C | PatchTargets Key: EVT-01C
/// </summary>
[HarmonyPatch]
internal static class EventSynchronizer_ChooseOptionForSharedEvent_Patch
{
    private const string TargetKey = "EVT-01C";

    private static readonly AccessTools.FieldRef<EventSynchronizer, uint>? PageIndexRef =
        ReflectionCache.GetFieldRef<EventSynchronizer, uint>("_pageIndex");

    private static readonly AccessTools.FieldRef<EventSynchronizer, List<Task>>? PendingTasksRef =
        ReflectionCache.GetFieldRef<EventSynchronizer, List<Task>>("_pendingOptionTasks");

    private static readonly MethodInfo? ClearPlayerVotesMethod =
        ReflectionCache.GetMethod(typeof(EventSynchronizer), "ClearPlayerVotes", Type.EmptyTypes);

    private static readonly MethodInfo? ChooseOptionForEventMethod =
        ReflectionCache.GetMethod(typeof(EventSynchronizer), "ChooseOptionForEvent", new[] { typeof(Player), typeof(int) });

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(EventSynchronizer __instance, uint optionIndex)
    {
        if (!SoloSession.IsActive || !__instance.IsShared ||
            PageIndexRef == null || PendingTasksRef == null ||
            ClearPlayerVotesMethod == null || ChooseOptionForEventMethod == null)
        {
            return true;
        }

        IReadOnlyList<Player>? players = RunManager.Instance?.DebugOnlyGetState()?.Players;
        if (players == null || players.Count <= 1)
        {
            return true;
        }

        ClearPlayerVotesMethod.Invoke(__instance, null);
        PageIndexRef(__instance)++;
        Task serialTask = TaskHelper.RunSafely(ExecuteSharedOptionSequentiallyAsync(__instance, players, (int)optionIndex));
        PendingTasksRef(__instance).Add(serialTask);
        return false;
    }

    private static async Task ExecuteSharedOptionSequentiallyAsync(
        EventSynchronizer sync,
        IReadOnlyList<Player> players,
        int optionIndex)
    {
        if (VoteAutoCompleter.IsAutoFilling)
        {
            await Task.Yield();
        }

        SlotInfo? origin = ControlAuthority.CurrentSlot;
        List<Task> pending = PendingTasksRef!(sync);
        object[] args = new object[2];

        foreach (Player player in players)
        {
            if (!SoloSession.IsActive)
            {
                break;
            }

            int beforeCount = pending.Count;
            args[0] = player;
            args[1] = optionIndex;
            ChooseOptionForEventMethod!.Invoke(sync, args);

            Task? addedTask = pending.Count > beforeCount ? pending[^1] : null;
            if (addedTask != null && !addedTask.IsCompleted)
            {
                try
                {
                    await addedTask;
                }
                catch
                {
                    // 原版 ChooseOrFinish 已捕获并兜底 FinishAfterFault
                }
            }
        }

        if (SoloSession.IsActive)
        {
            // 若原主控槽位在事件结算期间阵亡，则回退切换至首位存活槽位
            if (origin != null && origin.IsAlive)
            {
                ControlAuthority.RequestSwitch(origin.Index, SwitchReason.SequenceAdvance);
            }
            else
            {
                ControlAuthority.SwitchToFirstAliveSlot(SwitchReason.SequenceAdvance);
            }
        }
    }
}
