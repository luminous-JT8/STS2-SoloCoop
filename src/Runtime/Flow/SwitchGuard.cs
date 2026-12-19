using System;
using System.Collections.Generic;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Flow;

internal readonly record struct GuardState(bool CanSwitch, string ActiveSignals);

internal readonly record struct PendingSwitch(int SlotIndex, SwitchReason Reason, double ElapsedSec);

/// <summary>
/// Prevents unsafe mid-animation / mid-drag / mid-modal control switches (Design Doc §2.4.1).
/// Supports deferred switch retry with 4.0s timeout fallback that never force-switches over live blockers.
/// </summary>
internal static class SwitchGuard
{
    public const string CardDrag = "card-drag";
    public const string Targeting = "targeting";
    public const string CardSelectOpen = "card-select-open";
    public const string ActionRunning = "action-running";
    public const string OverlayModal = "overlay-modal";
    public const string OverlayHardModal = "overlay-hard-modal";

    public const double DeferTimeoutSec = 4.0;

    public static bool IsManualReason(SwitchReason reason) =>
        reason is SwitchReason.Hotkey or SwitchReason.HudClick or SwitchReason.GhostCardClick or SwitchReason.ShopTab;

    private static readonly HashSet<string> ManualSignals = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, Func<bool>> LiveProbes = new(StringComparer.OrdinalIgnoreCase);
    private static PendingSwitch? _pending;

    public static bool HasPendingSwitch => _pending.HasValue;

    public static void NotifyFlowBlock(string signal, bool active)
    {
        if (string.IsNullOrWhiteSpace(signal))
        {
            return;
        }

        if (active)
        {
            ManualSignals.Add(signal);
        }
        else
        {
            ManualSignals.Remove(signal);
            ReevaluatePending();
        }
    }

    public static void ReevaluatePending()
    {
        if (_pending.HasValue && SoloSession.IsActive)
        {
            Tick(0.0);
        }
    }

    public static void RegisterLiveProbe(string signal, Func<bool> probe)
    {
        LiveProbes[signal] = probe;
    }

    public static void UnregisterLiveProbe(string signal)
    {
        LiveProbes.Remove(signal);
    }

    public static void ClearLiveProbes()
    {
        LiveProbes.Clear();
    }

    public static GuardState Evaluate() => EvaluateFor(SwitchReason.AutoAfterEndTurn);

    /// <summary>
    /// 按切换原因评估守卫：玩家手动切视角（快捷键/点击队伍栏）可在手牌选牌或选牌弹窗期间自由查看队友状态；
    /// 自动推进（如回合初/回合末自动跳转）仍受 CardSelectOpen 与 OverlayModal 拦截，防止打断选牌。
    /// </summary>
    public static GuardState EvaluateFor(SwitchReason reason)
    {
        bool allowDuringSelection = IsManualReason(reason);
        List<string>? active = null;

        foreach (string sig in ManualSignals)
        {
            if (allowDuringSelection && (string.Equals(sig, CardSelectOpen, StringComparison.OrdinalIgnoreCase)
                || string.Equals(sig, OverlayModal, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            active ??= new List<string>();
            active.Add(sig);
        }

        foreach (KeyValuePair<string, Func<bool>> kvp in LiveProbes)
        {
            if (allowDuringSelection && (string.Equals(kvp.Key, CardSelectOpen, StringComparison.OrdinalIgnoreCase)
                || string.Equals(kvp.Key, OverlayModal, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            try
            {
                if (kvp.Value())
                {
                    active ??= new List<string>();
                    if (!active.Contains(kvp.Key))
                    {
                        active.Add(kvp.Key);
                    }
                }
            }
            catch (Exception ex)
            {
                SoloLog.Warn($"SwitchGuard live probe '{kvp.Key}' threw: {ex.Message}");
            }
        }

        if (active == null || active.Count == 0)
        {
            return new GuardState(true, string.Empty);
        }

        return new GuardState(false, string.Join(",", active));
    }

    public static void DeferSwitch(int slotIndex, SwitchReason reason)
    {
        _pending = new PendingSwitch(slotIndex, reason, 0.0);
    }

    public static void ClearPending()
    {
        _pending = null;
    }

    public static void Tick(double deltaSec)
    {
        if (!_pending.HasValue || !SoloSession.IsActive)
        {
            return;
        }

        PendingSwitch current = _pending.Value;
        GuardState state = EvaluateFor(current.Reason);
        if (state.CanSwitch)
        {
            _pending = null;
            ControlAuthority.RequestSwitch(current.SlotIndex, current.Reason);
            return;
        }

        double elapsed = current.ElapsedSec + Math.Max(0.0, deltaSec);
        if (elapsed < DeferTimeoutSec)
        {
            _pending = current with { ElapsedSec = elapsed };
            return;
        }

        // Timeout fallback: clear potentially stale manual signals, re-evaluate live probes.
        SoloLog.Event("guard-timeout", $"slot={current.SlotIndex} signals={state.ActiveSignals}");
        ManualSignals.Clear();

        GuardState afterCleanup = EvaluateFor(current.Reason);
        _pending = null;
        if (afterCleanup.CanSwitch)
        {
            ControlAuthority.RequestSwitch(current.SlotIndex, current.Reason);
        }
        else
        {
            SoloLog.Warn($"SwitchGuard dropped pending switch to slot {current.SlotIndex}; live blocker still active: {afterCleanup.ActiveSignals}");
        }
    }

    public static void ClearAll()
    {
        ManualSignals.Clear();
        _pending = null;
    }
}
