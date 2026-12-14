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

    private sealed record FakePlayer(ulong NetId, string CharacterId, bool IsAlive) : IPlayerView;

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

    [Fact]
    public void EventSequence_AdvancesToRemainingAliveSlot_UntilAllComplete()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            SoloSession.Begin(2, 100UL);
            SoloSession.AttachNetService(new FakeNet());
            ControlAuthority.SetContextAdapter(new FakeCtx());
            ControlAuthority.InitializeToFirstSlot();

            // 模拟进入独立事件（如桥事件 SlipperyBridge）：启动存活槽位 Event 序列并对齐 P1
            SequenceToken token = SequenceCoordinator.BeginForAliveSlots(SequenceKind.Event);
            SequenceCoordinator.AdvanceControlIfActive(token);
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);
            Assert.False(SequenceCoordinator.IsComplete(token));

            // P1 完成删牌决策后标记完成并推进控制权 -> 自动切到 P2
            SequenceCoordinator.MarkDone(token, 1);
            SequenceCoordinator.AdvanceControlIfActive(token);
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);
            Assert.False(SequenceCoordinator.IsComplete(token));

            // 若玩家手动切回 P1 并误点“继续（Proceed）”，EVT-03 守卫调用 AdvanceControlIfActive 应自动跳回未完成的 P2
            ControlAuthority.RequestSwitch(1, SwitchReason.HudClick);
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);
            SequenceCoordinator.AdvanceControlIfActive(token);
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);

            // P2 也完成事件决策后，序列才算全部完成，此时允许离开事件房间
            SequenceCoordinator.MarkDone(token, 2);
            Assert.True(SequenceCoordinator.IsComplete(token));
        }
        finally
        {
            SequenceCoordinator.Abort("test-cleanup");
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void VoteAutoCompleter_IncludesDeadSlotsAndAlignsNetSender_OnRoomExitBarriers()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNet net = new();
            FakeCtx ctx = new();
            SoloSession.BeginFromSave(new[] { 100UL, 101UL, 102UL }, SoloMode.Standard);
            SoloSession.AttachNetService(net);
            SoloSession.AttachPlayers(new IPlayerView[]
            {
                new FakePlayer(100UL, "IRONCLAD", IsAlive: true),
                new FakePlayer(101UL, "SILENT", IsAlive: false), // P2 已阵亡，但原版商店/篝火退出屏障仍等待其槽位完成
                new FakePlayer(102UL, "FOOL", IsAlive: true),
            });
            Assert.False(SoloSession.Slots.BySlot(2)!.IsAlive);
            ControlAuthority.SetContextAdapter(ctx);
            ControlAuthority.InitializeToFirstSlot();

            List<(int Slot, ulong Sender, ulong? LocalId)> exited = new();
            VoteAutoCompleter.FillRemainingSlots(
                "merchant-exit",
                slot => exited.Add((slot.Index, net.CurrentSenderId, ctx.GetNetId())),
                includeDead: true);

            // 验证 P2（阵亡）与 P3（存活）均被同步提交，且提交时 NetService.NetId 与 LocalContext.NetId 完全一致
            Assert.Equal(2, exited.Count);
            Assert.Equal((2, 101UL, 101UL), exited[0]);
            Assert.Equal((3, 102UL, 102UL), exited[1]);
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);
            Assert.Equal(100UL, net.CurrentSenderId);
        }
        finally
        {
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }
}
