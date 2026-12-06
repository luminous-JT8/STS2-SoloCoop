using System;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Flow;

/// <summary>
/// Auto-completes unanimous local votes (Map nodes, Act transitions, Shared Events) inside SilentScope
/// with strict re-entrancy protection so recursive Harmony Postfix invocations never loop (Design Doc §2.4.3).
/// </summary>
internal static class VoteAutoCompleter
{
    private static bool _isAutoFilling;

    public static bool IsAutoFilling => _isAutoFilling;

    /// <summary>
    /// Executes submitAction once for every remaining alive local slot (excluding the already-submitted origin slot),
    /// switching sender + LocalContext silently for each slot and restoring the origin slot afterward.
    /// </summary>
    public static void FillRemainingSlots(string voteKind, Action<SlotInfo> submitAction, bool includeDead = false)
    {
        if (!SoloSession.IsActive || _isAutoFilling)
        {
            return;
        }

        SlotInfo? origin = ControlAuthority.CurrentSlot ?? SoloSession.Slots.BySlot(1);
        if (origin == null)
        {
            return;
        }

        _isAutoFilling = true;
        int filled = 0;
        try
        {
            using (ControlAuthority.EnterSilentScope())
            {
                for (int s = 1; s <= SoloSession.PlayerCount; s++)
                {
                    if (s == origin.Index)
                    {
                        continue;
                    }

                    SlotInfo? slot = SoloSession.Slots.BySlot(s);
                    if (slot == null || (!includeDead && !slot.IsAlive))
                    {
                        continue;
                    }

                    ControlAuthority.RequestSwitch(slot.Index, SwitchReason.ForceAlign);
                    submitAction(slot);
                    filled++;
                }

                ControlAuthority.RequestSwitch(origin.Index, SwitchReason.ForceAlign);
            }

            SoloLog.Event("vote-autofill", $"kind={voteKind} origin={origin.Index} filled={filled}");
        }
        finally
        {
            _isAutoFilling = false;
        }
    }
}
