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

    public static void RebindAll(ulong targetNetId)
    {
        for (int i = 0; i < Adapters.Count; i++)
        {
            IRebindAdapter adapter = Adapters[i];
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
internal static class ControlAuthority
{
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

    private static readonly Stack<int> ForegroundStack = new();
    private static ILocalContextAdapter? _contextAdapter;
    private static int _silentDepth;

    public static SlotInfo? CurrentSlot { get; private set; }
    public static ulong CurrentNetId => CurrentSlot?.NetId ?? 0UL;
    public static bool IsSilent => _silentDepth > 0;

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
            GuardState guard = SwitchGuard.Evaluate();
            if (!guard.CanSwitch)
            {
                SwitchGuard.DeferSwitch(slotIndex, reason);
                SoloLog.Event("switch-deferred", $"slot={slotIndex} reason={reason} signals={guard.ActiveSignals}");
                return SwitchResult.Deferred;
            }
        }

        // Step 4-6: Update sender, LocalContext, and synchronizers in fixed order
        SlotInfo? prev = CurrentSlot;
        SoloSession.NetHandle?.SetSender(target.NetId);
        _contextAdapter?.SetNetId(target.NetId);
        SynchronizerRegistry.RebindAll(target.NetId);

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

    public static void PushForeground(int slotIndex, SwitchReason reason = SwitchReason.ChooserForeground)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        int prevSlot = CurrentSlot?.Index ?? 1;
        ForegroundStack.Push(prevSlot);
        SoloLog.Event("chooser-foreground", $"prev={prevSlot} target={slotIndex}");
        RequestSwitch(slotIndex, reason);
    }

    public static void PopForeground()
    {
        if (!SoloSession.IsActive || ForegroundStack.Count == 0)
        {
            return;
        }

        int restoreSlot = ForegroundStack.Pop();
        SoloLog.Event("chooser-restore", $"restore={restoreSlot}");
        RequestSwitch(restoreSlot, SwitchReason.Restore);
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
