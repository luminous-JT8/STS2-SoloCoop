using System.Collections.Generic;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Flow;

/// <summary>
/// Manages per-turn auto-advancement across alive local slots (Design Doc §2.4.4).
/// Pure C# without sts2.dll dependency so turn transitions are unit-testable out-of-process.
/// </summary>
internal static class TurnFlowController
{
    private static readonly HashSet<int> EndedSlots = new();

    public static bool HasEndedTurn(int slotIndex) => EndedSlots.Contains(slotIndex);

    public static void OnPlayerTurnStarted()
    {
        EndedSlots.Clear();
        if (!SoloSession.IsActive)
        {
            return;
        }

        int firstAlive = FindFirstAliveSlot();
        if (firstAlive > 0)
        {
            SoloLog.Event("turn-advance", $"phase=turn-start target={firstAlive}");
            ControlAuthority.RequestSwitch(firstAlive, SwitchReason.AutoAfterEndTurn);
        }
    }

    public static void OnPlayerEndedTurn(ulong endedNetId)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SlotInfo? ended = SoloSession.Slots.ByNetId(endedNetId);
        if (ended == null)
        {
            return;
        }

        EndedSlots.Add(ended.Index);

        int next = FindNextPendingAliveSlot(ended.Index);
        if (next > 0)
        {
            SoloLog.Event("turn-advance", $"phase=after-end-turn ended={ended.Index} next={next}");
            ControlAuthority.RequestSwitch(next, SwitchReason.AutoAfterEndTurn);
        }
        else
        {
            SoloLog.Event("turn-advance", $"phase=all-ended ended={ended.Index}");
        }
    }

    public static void Reset()
    {
        EndedSlots.Clear();
    }

    private static int FindFirstAliveSlot()
    {
        for (int s = 1; s <= SoloSession.PlayerCount; s++)
        {
            SlotInfo? slot = SoloSession.Slots.BySlot(s);
            if (slot != null && slot.IsAlive)
            {
                return s;
            }
        }

        return -1;
    }

    private static int FindNextPendingAliveSlot(int fromSlot)
    {
        int count = SoloSession.PlayerCount;
        for (int step = 1; step <= count; step++)
        {
            int candidate = ((fromSlot - 1 + step) % count) + 1;
            if (EndedSlots.Contains(candidate))
            {
                continue;
            }

            SlotInfo? slot = SoloSession.Slots.BySlot(candidate);
            if (slot != null && slot.IsAlive)
            {
                return candidate;
            }
        }

        return -1;
    }
}
