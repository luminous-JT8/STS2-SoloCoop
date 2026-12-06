using System.Collections.Generic;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class SequenceAndVoteTests
{
    private sealed class FakeNet : ILoopbackSessionHandle
    {
        public ulong CurrentSenderId { get; private set; }
        public void SetSender(ulong netId) => CurrentSenderId = netId;
        public void Shutdown() { }
    }

    private sealed class FakeCtx : ILocalContextAdapter
    {
        private ulong? _id;
        public ulong? GetNetId() => _id;
        public void SetNetId(ulong netId) => _id = netId;
    }

    [Fact]
    public void SequenceCoordinator_EnforcesIdempotencyAndDropsStaleTokens()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            SequenceToken t1 = SequenceCoordinator.Begin(SequenceKind.RestSite, new[] { 1, 2, 3 });
            Assert.Equal(1, SequenceCoordinator.NextPending(t1));

            // Idempotent repeat MarkDone does not skip ahead.
            Assert.Equal(2, SequenceCoordinator.MarkDone(t1, 1));
            Assert.Equal(2, SequenceCoordinator.MarkDone(t1, 1));
            Assert.Equal(3, SequenceCoordinator.MarkDone(t1, 2));

            // Starting a new sequence invalidates t1.
            SequenceToken t2 = SequenceCoordinator.Begin(SequenceKind.Treasure, new[] { 1, 2 });
            Assert.Null(SequenceCoordinator.MarkDone(t1, 3));
            Assert.Equal(1, SequenceCoordinator.NextPending(t2));
            Assert.Equal(2, SequenceCoordinator.MarkDone(t2, 1));
            Assert.Null(SequenceCoordinator.MarkDone(t2, 2));
            Assert.True(SequenceCoordinator.IsComplete(t2));
        }
        finally
        {
            SequenceCoordinator.Abort("test-cleanup");
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void VoteAutoCompleter_FillsRemainingSlotsSilently_AndRestoresOrigin()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNet net = new();
            FakeCtx ctx = new();
            int uiNotifications = 0;
            void OnChanged(SlotInfo? a, SlotInfo b, SwitchReason r) => uiNotifications++;

            ControlAuthority.ControlChanged += OnChanged;
            try
            {
                SoloSession.Begin(3, 100UL);
                SoloSession.AttachNetService(net);
                ControlAuthority.SetContextAdapter(ctx);
                ControlAuthority.InitializeToFirstSlot();
                ControlAuthority.RequestSwitch(2, SwitchReason.Hotkey);
                uiNotifications = 0;

                List<int> submittedSlots = new();
                VoteAutoCompleter.FillRemainingSlots("map-node", slot =>
                {
                    submittedSlots.Add(slot.Index);
                    // Simulate recursive Harmony Postfix call -> must be ignored!
                    VoteAutoCompleter.FillRemainingSlots("map-node", _ => submittedSlots.Add(99));
                });

                Assert.Equal(new[] { 1, 3 }, submittedSlots);
                Assert.Equal(2, ControlAuthority.CurrentSlot!.Index); // restored to origin P2
                Assert.Equal(0, uiNotifications); // SilentScope suppressed UI flicker
            }
            finally
            {
                ControlAuthority.ControlChanged -= OnChanged;
            }
        }
        finally
        {
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }
}
