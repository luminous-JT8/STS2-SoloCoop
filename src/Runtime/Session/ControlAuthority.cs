using System;
using System.Collections.Generic;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;

namespace SoloCoop.Runtime.Session;

internal enum SwitchResult
{
    Switched,
    NoOp,
    Deferred,
    Rejected,
}

internal enum SwitchReason
{
    Hotkey,
    HudClick,
    GhostCardClick,
    AutoAfterEndTurn,
    SequenceAdvance,
    ChooserForeground,
    RewardItemClick,
    ShopTab,
    Restore,
    ForceAlign,
}

internal interface ILocalContextAdapter
{
    ulong? GetNetId();
    void SetNetId(ulong netId);
}

internal interface IRebindAdapter
{
    string Key { get; }

    /// <summary>
    /// 指示在静默自动投票（SilentScope）期间是否仍需重绑（仅纯数据同步器需为 true，重型 Godot UI 适配器应为 false）。
    /// </summary>
    bool RebindDuringSilentScope => false;

    bool TryRebind(ulong targetNetId);
}

/// <summary>
/// Centralized registry of components caching "local player" references (Design Doc §2.2.4).
/// Each adapter runs in isolation so one failure only degrades that subsystem.
/// </summary>
internal static class SynchronizerRegistry
{
    private static readonly List<IRebindAdapter> Adapters = new();

    public static void Register(IRebindAdapter adapter)
    {
        for (int i = 0; i < Adapters.Count; i++)
        {
            if (string.Equals(Adapters[i].Key, adapter.Key, StringComparison.OrdinalIgnoreCase))
            {
                Adapters[i] = adapter;
                return;
            }
        }

        Adapters.Add(adapter);
    }

    public static void RebindAll(ulong targetNetId, bool silentOnly = false)
    {
        for (int i = 0; i < Adapters.Count; i++)
        {
            IRebindAdapter adapter = Adapters[i];
            if (silentOnly && !adapter.RebindDuringSilentScope)
            {
                continue;
            }

            try
            {
                if (!adapter.TryRebind(targetNetId))
                {
                    SoloLog.Trace($"RebindAdapter {adapter.Key} skipped/deferred for netId={targetNetId}.");
                }
            }
            catch (Exception ex)
            {
                SoloLog.Warn($"RebindAdapter {adapter.Key} failed for netId={targetNetId}: {ex.Message}");
            }
        }
    }

    public static void Clear()
    {
        Adapters.Clear();
    }
}

/// <summary>
/// Single authority for switching the controlled local slot P1..P4 (Design Doc §2.2.3).
/// Guarantees INV-1: LoopbackNetService.CurrentSenderId == LocalContext.NetId == CurrentSlot.NetId.
/// </summary>
internal enum ForegroundSource
{
    Any = 0,
    HandSelection = 1,
    OverlaySelection = 2,
}

internal static class ControlAuthority
{
    private readonly record struct ForegroundEntry(int RestoreSlot, int ChooserSlot, ForegroundSource Source);

    private sealed class SilentScopeLease : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_silentDepth > 0)
            {
                _silentDepth--;
            }
        }
    }

    private static readonly Stack<ForegroundEntry> ForegroundStack = new();
    private static ILocalContextAdapter? _contextAdapter;
    private static int _silentDepth;

    public static SlotInfo? CurrentSlot { get; private set; }
    public static ulong CurrentNetId => CurrentSlot?.NetId ?? 0UL;
    public static bool IsSilent => _silentDepth > 0;
    public static bool HasForeground => ForegroundStack.Count > 0;

    public static event Action<SlotInfo?, SlotInfo, SwitchReason>? ControlChanged;

    public static void SetContextAdapter(ILocalContextAdapter adapter)
    {
        _contextAdapter = adapter;
    }

    public static void InitializeToFirstSlot()
    {
        ForegroundStack.Clear();
        _silentDepth = 0;

        SlotInfo? first = SoloSession.Slots.BySlot(1);
        if (first == null)
        {
            CurrentSlot = null;
            return;
        }

        CurrentSlot = first;
        SoloSession.NetHandle?.SetSender(first.NetId);
        _contextAdapter?.SetNetId(first.NetId);
    }

    public static void Reset()
    {
        CurrentSlot = null;
        ForegroundStack.Clear();
        _silentDepth = 0;
        SwitchGuard.ClearAll();
    }

    public static IDisposable EnterSilentScope()
    {
        _silentDepth++;
        return new SilentScopeLease();
    }

    /// <summary>
    /// Executes the canonical 9-step switch pipeline (Design Doc §2.2.3).
    /// </summary>
    public static SwitchResult RequestSwitch(int slotIndex, SwitchReason reason)
    {
        if (!SoloSession.IsActive)
        {
            return SwitchResult.Rejected;
        }

        SlotInfo? target = SoloSession.Slots.BySlot(slotIndex);
        if (target == null)
        {
            SoloLog.Event("switch-rejected", $"slot={slotIndex} reason={reason} cause=unknown-slot");
            return SwitchResult.Rejected;
        }

        // Step 1: Idempotent dedup
        if (CurrentSlot != null && CurrentSlot.Index == target.Index)
        {
            AssertConsistent("noop:" + reason);
            return SwitchResult.NoOp;
        }

        // Step 2: Liveness check (allow ForceAlign/Restore/ChooserForeground even on edge transitions)
        bool bypassLiveness = reason is SwitchReason.ForceAlign or SwitchReason.Restore or SwitchReason.ChooserForeground;
        if (!bypassLiveness && !target.IsAlive)
        {
            SoloLog.Event("switch-rejected", $"slot={slotIndex} reason={reason} cause=dead");
            return SwitchResult.Rejected;
        }

        // Step 3: SwitchGuard check
        bool bypassGuard = reason is SwitchReason.ForceAlign or SwitchReason.ChooserForeground or SwitchReason.Restore;
        if (!bypassGuard && !IsSilent)
        {
            GuardState guard = SwitchGuard.EvaluateFor(reason);
            if (!guard.CanSwitch)
            {
                SwitchGuard.DeferSwitch(slotIndex, reason);
                SoloLog.Event("switch-deferred", $"slot={slotIndex} reason={reason} signals={guard.ActiveSignals}");
                return SwitchResult.Deferred;
            }
        }

        if (SwitchGuard.IsManualReason(reason))
        {
            SwitchGuard.ClearPending();
        }

        // Step 4-6: Update sender, LocalContext, and synchronizers in fixed order
        // 静默作用域内仅切换数据同步器（跳过 TopBar/CombatUi/EventRoom 等重型 UI 节点重建，消除进房与投票卡顿）
        SlotInfo? prev = CurrentSlot;
        SoloSession.NetHandle?.SetSender(target.NetId);
        _contextAdapter?.SetNetId(target.NetId);
        SynchronizerRegistry.RebindAll(target.NetId, silentOnly: IsSilent);

        // Step 7: Commit current slot & notify UI (unless silent)
        CurrentSlot = target;
        SoloLog.Event("switch", $"from={prev?.Index ?? 0} to={target.Index} netId={target.NetId} reason={reason} silent={IsSilent}");

        if (!IsSilent)
        {
            Action<SlotInfo?, SlotInfo, SwitchReason>? handlers = ControlChanged;
            if (handlers != null)
            {
                foreach (Delegate d in handlers.GetInvocationList())
                {
                    try
                    {
                        ((Action<SlotInfo?, SlotInfo, SwitchReason>)d)(prev, target, reason);
                    }
                    catch (Exception ex)
                    {
                        SoloLog.Warn($"ControlChanged listener {d.Method.DeclaringType?.Name}.{d.Method.Name} threw: {ex.Message}");
                    }
                }
            }
        }

        // Step 9: Assert INV-1
        AssertConsistent("switch:" + reason);
        return SwitchResult.Switched;
    }

    public static SwitchResult SwitchRelative(int delta, SwitchReason reason)
    {
        if (!SoloSession.IsActive || SoloSession.PlayerCount <= 0)
        {
            return SwitchResult.Rejected;
        }

        int start = CurrentSlot?.Index ?? 1;
        for (int step = 1; step <= SoloSession.PlayerCount; step++)
        {
            int candidate = ((start - 1 + delta * step) % SoloSession.PlayerCount + SoloSession.PlayerCount) % SoloSession.PlayerCount + 1;
            SlotInfo? info = SoloSession.Slots.BySlot(candidate);
            if (info != null && info.IsAlive)
            {
                return RequestSwitch(candidate, reason);
            }
        }

        return SwitchResult.NoOp;
    }

    public static void ForceAlign(ulong netId, string source)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SlotInfo? target = SoloSession.Slots.ByNetId(netId);
        if (target == null)
        {
            SoloLog.Warn($"ForceAlign ignored unknown netId={netId} (source={source}).");
            return;
        }

        if (CurrentSlot == null || CurrentSlot.Index != target.Index)
        {
            RequestSwitch(target.Index, SwitchReason.ForceAlign);
        }
        else
        {
            AssertConsistent(source);
        }
    }

    public static SwitchResult SwitchToFirstAliveSlot(SwitchReason reason)
    {
        if (!SoloSession.IsActive || SoloSession.PlayerCount <= 0)
        {
            return SwitchResult.Rejected;
        }

        for (int s = 1; s <= SoloSession.PlayerCount; s++)
        {
            SlotInfo? info = SoloSession.Slots.BySlot(s);
            if (info != null && info.IsAlive)
            {
                return RequestSwitch(s, reason);
            }
        }

        return RequestSwitch(1, reason);
    }

    public static void PushForeground(
        int slotIndex,
        SwitchReason reason = SwitchReason.ChooserForeground,
        ForegroundSource source = ForegroundSource.Any)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        int prevSlot = CurrentSlot?.Index ?? 1;
        ForegroundStack.Push(new ForegroundEntry(prevSlot, slotIndex, source));
        SoloLog.Event("chooser-foreground", $"prev={prevSlot} target={slotIndex} source={source}");
        RequestSwitch(slotIndex, reason);
    }

    public static void PopForeground(ForegroundSource source = ForegroundSource.Any)
    {
        if (!SoloSession.IsActive || ForegroundStack.Count == 0)
        {
            return;
        }

        ForegroundEntry top = ForegroundStack.Peek();
        if (source != ForegroundSource.Any && top.Source != ForegroundSource.Any && top.Source != source)
        {
            return;
        }

        ForegroundStack.Pop();
        // 若玩家在选牌期间已手动切到了其他队友视角，尊重玩家选择，不强行跳回旧槽位
        if (CurrentSlot != null && CurrentSlot.Index != top.ChooserSlot && top.ChooserSlot > 0)
        {
            SoloLog.Event("chooser-restore-kept", $"kept={CurrentSlot.Index} chooser={top.ChooserSlot} source={source}");
            return;
        }

        SoloLog.Event("chooser-restore", $"restore={top.RestoreSlot} source={source}");
        RequestSwitch(top.RestoreSlot, SwitchReason.Restore);
    }

    public static void AssertConsistent(string source)
    {
        if (!SoloSession.IsActive || CurrentSlot == null)
        {
            return;
        }

        ulong expected = CurrentSlot.NetId;
        bool fixedAny = false;

        if (SoloSession.NetHandle != null && SoloSession.NetHandle.CurrentSenderId != expected)
        {
            SoloSession.NetHandle.SetSender(expected);
            fixedAny = true;
        }

        if (_contextAdapter != null && _contextAdapter.GetNetId() != expected)
        {
            _contextAdapter.SetNetId(expected);
            fixedAny = true;
        }

        if (fixedAny)
        {
            SoloLog.Event("consistency-fix", $"source={source} alignedTo={expected} slot={CurrentSlot.Index}");
        }
    }
}
