using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class TurnFlowControllerTests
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
    public void TurnFlow_AdvancesAcrossAliveSlots_SkipsDead_AndResetsOnNewTurn()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNet net = new();
            FakeCtx ctx = new();
            SynchronizerRegistry.Clear();

            SoloSession.Begin(4, 100UL);
            SoloSession.AttachNetService(net);
            ulong p2 = SlotRegistry.CreatePseudoNetId(2);
            ulong p3 = SlotRegistry.CreatePseudoNetId(3);
            ulong p4 = SlotRegistry.CreatePseudoNetId(4);
            SoloSession.AttachPlayers(new IPlayerView[]
            {
                new FakePlayer(100UL, "IRONCLAD", IsAlive: true),
                new FakePlayer(p2, "IRONCLAD", IsAlive: false), // dead
                new FakePlayer(p3, "IRONCLAD", IsAlive: true),
                new FakePlayer(p4, "IRONCLAD", IsAlive: true),
            });

            ControlAuthority.SetContextAdapter(ctx);
            ControlAuthority.InitializeToFirstSlot();
            TurnFlowController.OnPlayerTurnStarted();
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);

            // P1 ends turn -> skips dead P2 -> lands on P3.
            TurnFlowController.OnPlayerEndedTurn(100UL);
            Assert.True(TurnFlowController.HasEndedTurn(1));
            Assert.Equal(3, ControlAuthority.CurrentSlot!.Index);

            // P3 ends turn -> lands on P4.
            TurnFlowController.OnPlayerEndedTurn(p3);
            Assert.Equal(4, ControlAuthority.CurrentSlot!.Index);

            // P4 ends turn -> all alive slots ended -> stays on P4 until enemy turn finishes.
            TurnFlowController.OnPlayerEndedTurn(p4);
            Assert.True(TurnFlowController.HasEndedTurn(4));
            Assert.Equal(4, ControlAuthority.CurrentSlot!.Index);

            // New player turn starts -> resets ended flags and returns to first alive slot (P1).
            TurnFlowController.OnPlayerTurnStarted();
            Assert.False(TurnFlowController.HasEndedTurn(1));
            Assert.False(TurnFlowController.HasEndedTurn(4));
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);
        }
        finally
        {
            TurnFlowController.Reset();
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void UndoEndTurn_ReopensSlotForAutoAdvance()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNet net = new();
            FakeCtx ctx = new();
            SynchronizerRegistry.Clear();

            SoloSession.Begin(2, 100UL);
            SoloSession.AttachNetService(net);
            ulong p2 = SlotRegistry.CreatePseudoNetId(2);
            SoloSession.AttachPlayers(new IPlayerView[]
            {
                new FakePlayer(100UL, "IRONCLAD", IsAlive: true),
                new FakePlayer(p2, "SILENT", IsAlive: true),
            });

            ControlAuthority.SetContextAdapter(ctx);
            ControlAuthority.InitializeToFirstSlot();
            TurnFlowController.OnPlayerTurnStarted();

            // P1 结束回合 -> 自动切 P2
            TurnFlowController.OnPlayerEndedTurn(100UL);
            Assert.True(TurnFlowController.HasEndedTurn(1));
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);

            // P1 撤销结束回合后，P2 结束回合时应重新自动切回 P1
            TurnFlowController.OnPlayerUndidEndTurn(100UL);
            Assert.False(TurnFlowController.HasEndedTurn(1));

            TurnFlowController.OnPlayerEndedTurn(p2);
            Assert.True(TurnFlowController.HasEndedTurn(2));
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);
        }
        finally
        {
            TurnFlowController.Reset();
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }
}
