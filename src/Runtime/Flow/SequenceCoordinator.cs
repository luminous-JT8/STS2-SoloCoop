using System;
using System.Collections.Generic;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Flow;

internal enum SequenceKind
{
    Event,
    RestSite,
    Treasure,
    Reward,
    TurnStartChoice,
}

internal readonly record struct SequenceToken(SequenceKind Kind, int Serial)
{
    public bool IsValid => Serial > 0;
}

/// <summary>
/// Unified per-character sequential workflow coordinator for Events, Rest Sites, Treasure Rooms,
/// Rewards, and Turn-Start Choices (Design Doc §2.4.2).
/// Pure C# so token expiry, idempotency, and progression are 100% unit-testable.
/// </summary>
internal static class SequenceCoordinator
{
    private static int _nextSerial;
    private static SequenceToken _activeToken;
    private static readonly List<int> OrderedSlots = new(4);
    private static readonly HashSet<int> CompletedSlots = new();

    public static SequenceToken ActiveToken => _activeToken;
    public static bool HasActiveSequence => _activeToken.IsValid && !IsComplete(_activeToken);
    public static IReadOnlyList<int> Slots => OrderedSlots;

    public static event Action<SequenceToken, int?>? SequenceChanged;

    public static SequenceToken Begin(SequenceKind kind, IReadOnlyList<int> slots)
    {
        _nextSerial++;
        _activeToken = new SequenceToken(kind, _nextSerial);
        OrderedSlots.Clear();
        CompletedSlots.Clear();

        for (int i = 0; i < slots.Count; i++)
        {
            if (!OrderedSlots.Contains(slots[i]))
            {
                OrderedSlots.Add(slots[i]);
            }
        }

        SoloLog.Event("sequence-begin", $"kind={kind} serial={_activeToken.Serial} slots={string.Join(",", OrderedSlots)}");
        SequenceChanged?.Invoke(_activeToken, NextPending(_activeToken));
        return _activeToken;
    }

    public static SequenceToken BeginForAliveSlots(SequenceKind kind)
    {
        List<int> alive = new(SoloSession.PlayerCount);
        for (int s = 1; s <= SoloSession.PlayerCount; s++)
        {
            SlotInfo? slot = SoloSession.Slots.BySlot(s);
            if (slot != null && slot.IsAlive)
            {
                alive.Add(s);
            }
        }

        return Begin(kind, alive);
    }

    /// <summary>
    /// Idempotently marks a slot complete for the given token and returns the next pending slot (or null if done).
    /// Stale tokens are silently ignored to prevent cross-room bleed.
    /// </summary>
    public static int? MarkDone(SequenceToken token, int slotIndex)
    {
        if (!token.IsValid || token != _activeToken)
        {
            return null;
        }

        if (!OrderedSlots.Contains(slotIndex))
        {
            return NextPending(token);
        }

        bool newlyAdded = CompletedSlots.Add(slotIndex);
        int? next = NextPending(token);
        if (newlyAdded)
        {
            SoloLog.Event("sequence-advance", $"kind={token.Kind} serial={token.Serial} done={slotIndex} next={next?.ToString() ?? "complete"}");
            SequenceChanged?.Invoke(token, next);
        }

        return next;
    }

    public static bool IsDone(int slotIndex) => CompletedSlots.Contains(slotIndex);

    public static int? NextPending(SequenceToken token)
    {
        if (!token.IsValid || token != _activeToken)
        {
            return null;
        }

        for (int i = 0; i < OrderedSlots.Count; i++)
        {
            int slot = OrderedSlots[i];
            if (!CompletedSlots.Contains(slot))
            {
                return slot;
            }
        }

        return null;
    }

    public static bool IsComplete(SequenceToken token)
    {
        return token.IsValid && token == _activeToken && NextPending(token) == null;
    }

    public static void Abort(string reason)
    {
        if (!_activeToken.IsValid)
        {
            return;
        }

        SequenceToken prev = _activeToken;
        _activeToken = default;
        OrderedSlots.Clear();
        CompletedSlots.Clear();
        SoloLog.Event("sequence-abort", $"kind={prev.Kind} serial={prev.Serial} reason={reason}");
        SequenceChanged?.Invoke(default, null);
    }

    public static void AdvanceControlIfActive(SequenceToken token)
    {
        if (!token.IsValid || token != _activeToken || !SoloSession.IsActive)
        {
            return;
        }

        int? next = NextPending(token);
        if (next.HasValue)
        {
            ControlAuthority.RequestSwitch(next.Value, SwitchReason.SequenceAdvance);
        }
    }
}
