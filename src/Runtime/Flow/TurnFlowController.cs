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

    /// <summary>
    /// 玩家回合开始时（或抽牌前钩子触发时）重置已结束槽位并切换至第一位存活角色。
    /// 若传入有效的首选存活槽位（例如单人额外回合），则优先切至该槽位。
    /// </summary>
    public static void OnPlayerTurnStarted(int preferredSlot = -1)
    {
        EndedSlots.Clear();
        if (!SoloSession.IsActive)
        {
            return;
        }

        int targetSlot = -1;
        if (preferredSlot > 0)
        {
            SlotInfo? preferred = SoloSession.Slots.BySlot(preferredSlot);
            if (preferred != null && preferred.IsAlive)
            {
                targetSlot = preferredSlot;
            }
        }

        if (targetSlot <= 0)
        {
            targetSlot = FindFirstAliveSlot();
        }

        if (targetSlot > 0)
        {
            SoloLog.Event("turn-advance", $"phase=turn-start target={targetSlot}");
            ControlAuthority.RequestSwitch(targetSlot, SwitchReason.AutoAfterEndTurn);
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

    /// <summary>
    /// 当角色撤销结束回合（Undo End Turn）时同步移除已结束标记，
    /// 确保其他角色随后结束回合时能够正确自动切回该待行动槽位。
    /// </summary>
    public static void OnPlayerUndidEndTurn(ulong netId)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(netId);
        if (slot != null && EndedSlots.Remove(slot.Index))
        {
            SoloLog.Event("turn-advance", $"phase=undo-end-turn slot={slot.Index}");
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
