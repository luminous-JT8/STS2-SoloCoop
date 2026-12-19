using System;
using System.Collections.Generic;
using SoloCoop.Core;
using SoloCoop.Input;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class ControlAuthorityAndGuardTests
{
    private sealed class FakeNetHandle : ILoopbackSessionHandle
    {
        public ulong CurrentSenderId { get; private set; }
        public void SetSender(ulong netId) => CurrentSenderId = netId;
        public void Shutdown() { }
    }

    private sealed class FakeContextAdapter : ILocalContextAdapter
    {
        public ulong? Value { get; private set; }
        public ulong? GetNetId() => Value;
        public void SetNetId(ulong netId) => Value = netId;
    }

    private sealed record FakePlayer(ulong NetId, string CharacterId, bool IsAlive) : IPlayerView;

    private sealed class RecordingAdapter : IRebindAdapter
    {
        public string Key { get; }
        public bool RebindDuringSilentScope { get; }
        public List<ulong> Seen { get; } = new();
        private readonly bool _throwOnRebind;

        public RecordingAdapter(string key, bool throwOnRebind = false, bool rebindDuringSilent = false)
        {
            Key = key;
            _throwOnRebind = throwOnRebind;
            RebindDuringSilentScope = rebindDuringSilent;
        }

        public bool TryRebind(ulong targetNetId)
        {
            if (_throwOnRebind)
            {
                throw new InvalidOperationException("Simulated adapter error");
            }

            Seen.Add(targetNetId);
            return true;
        }
    }

    [Fact]
    public void RequestSwitch_MaintainsInv1_SkipsDead_AndIsolatesBrokenAdapter()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNetHandle net = new();
            FakeContextAdapter ctx = new();
            RecordingAdapter broken = new("Broken", throwOnRebind: true);
            RecordingAdapter healthy = new("Healthy");

            SynchronizerRegistry.Clear();
            SynchronizerRegistry.Register(broken);
            SynchronizerRegistry.Register(healthy);

            SoloSession.Begin(3, 100UL);
            SoloSession.AttachNetService(net);
            SoloSession.AttachPlayers(new IPlayerView[]
            {
                new FakePlayer(100UL, "IRONCLAD", IsAlive: true),
                new FakePlayer(SlotRegistry.CreatePseudoNetId(2), "SILENT", IsAlive: false),
                new FakePlayer(SlotRegistry.CreatePseudoNetId(3), "DEFECT", IsAlive: true),
            });

            ControlAuthority.SetContextAdapter(ctx);
            ControlAuthority.InitializeToFirstSlot();

            // Switching to dead P2 is rejected.
            Assert.Equal(SwitchResult.Rejected, ControlAuthority.RequestSwitch(2, SwitchReason.Hotkey));
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);

            // SwitchRelative(+1) skips dead P2 and lands on P3.
            Assert.Equal(SwitchResult.Switched, ControlAuthority.SwitchRelative(1, SwitchReason.Hotkey));
            Assert.Equal(3, ControlAuthority.CurrentSlot!.Index);
            ulong p3 = SlotRegistry.CreatePseudoNetId(3);
            Assert.Equal(p3, net.CurrentSenderId);
            Assert.Equal(p3, ctx.GetNetId());
            Assert.Contains(p3, healthy.Seen);

            // Re-requesting same slot is NoOp.
            Assert.Equal(SwitchResult.NoOp, ControlAuthority.RequestSwitch(3, SwitchReason.Hotkey));
        }
        finally
        {
            ControlAuthority.Reset();
            SynchronizerRegistry.Clear();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void SwitchGuard_DefersUntilCleared_AndNeverForceSwitchesOverLiveProbe()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNetHandle net = new();
            FakeContextAdapter ctx = new();
            SynchronizerRegistry.Clear();

            SoloSession.Begin(2, 100UL);
            SoloSession.AttachNetService(net);
            ControlAuthority.SetContextAdapter(ctx);
            ControlAuthority.InitializeToFirstSlot();

            // Manual blocker defers switch, then releases cleanly.
            SwitchGuard.NotifyFlowBlock(SwitchGuard.ActionRunning, true);
            Assert.Equal(SwitchResult.Deferred, ControlAuthority.RequestSwitch(2, SwitchReason.HudClick));
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);

            SwitchGuard.NotifyFlowBlock(SwitchGuard.ActionRunning, false);
            SwitchGuard.Tick(0.05);
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);

            // Live blocker active: even after 5s timeout, SwitchGuard drops pending switch instead of force-switching.
            bool liveDrag = true;
            SwitchGuard.RegisterLiveProbe(SwitchGuard.CardDrag, () => liveDrag);
            Assert.Equal(SwitchResult.Deferred, ControlAuthority.RequestSwitch(1, SwitchReason.Hotkey));
            SwitchGuard.Tick(5.0);
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);
            Assert.False(SwitchGuard.HasPendingSwitch);
        }
        finally
        {
            SwitchGuard.ClearLiveProbes();
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void PushAndPopForeground_RestoresOriginalSlot()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNetHandle net = new();
            FakeContextAdapter ctx = new();
            SoloSession.Begin(3, 100UL);
            SoloSession.AttachNetService(net);
            ControlAuthority.SetContextAdapter(ctx);
            ControlAuthority.InitializeToFirstSlot();

            ControlAuthority.RequestSwitch(2, SwitchReason.Hotkey);
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);

            ControlAuthority.PushForeground(1, SwitchReason.ChooserForeground);
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);

            ControlAuthority.PopForeground();
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);
        }
        finally
        {
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void HotkeyRouter_RespectsModeAAndModeB()
    {
        // Mode A: bare Digit1 does not switch (preserves card hotkey), Alt+Digit1 and F1 do.
        Assert.Equal(HotkeyIntent.None, HotkeyRouter.MapKey(SoloKey.Digit1, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchSlot1, HotkeyRouter.MapKey(SoloKey.Digit1, true, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchSlot2, HotkeyRouter.MapKey(SoloKey.X, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchSlot3, HotkeyRouter.MapKey(SoloKey.Kp3, false, false, HotkeyMode.PreserveCardDigits));

        // Mode B: bare Digit1 switches directly.
        Assert.Equal(HotkeyIntent.SwitchSlot1, HotkeyRouter.MapKey(SoloKey.Digit1, false, false, HotkeyMode.DirectDigits));
        Assert.Equal(HotkeyIntent.SwitchNext, HotkeyRouter.MapKey(SoloKey.Tab, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchPrev, HotkeyRouter.MapKey(SoloKey.Tab, false, true, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.ToggleGhostHands, HotkeyRouter.MapKey(SoloKey.F8, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.ToggleSquadOverview, HotkeyRouter.MapKey(SoloKey.F9, false, false, HotkeyMode.PreserveCardDigits));
    }

    [Fact]
    public void SilentScope_SkipsUiAdapters_And_ForegroundSource_PreventsMismatchedPop()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNetHandle net = new();
            FakeContextAdapter ctx = new();
            RecordingAdapter dataSync = new("DataSync", rebindDuringSilent: true);
            RecordingAdapter heavyUi = new("HeavyUi", rebindDuringSilent: false);

            SynchronizerRegistry.Clear();
            SynchronizerRegistry.Register(dataSync);
            SynchronizerRegistry.Register(heavyUi);

            SoloSession.Begin(3, 100UL);
            SoloSession.AttachNetService(net);
            ControlAuthority.SetContextAdapter(ctx);
            SoloSession.AttachPlayers(new IPlayerView[]
            {
                new FakePlayer(100UL, "IRONCLAD", false), // P1 已阵亡
                new FakePlayer(SlotRegistry.CreatePseudoNetId(2), "SILENT", true),
                new FakePlayer(SlotRegistry.CreatePseudoNetId(3), "DEFECT", true),
            });
            ControlAuthority.InitializeToFirstSlot();

            // 静默自动投票只重绑数据同步器，0 次重型 UI 重绑
            VoteAutoCompleter.FillRemainingSlots("map-node", _ => { }, includeDead: true);
            Assert.NotEmpty(dataSync.Seen);
            Assert.Empty(heavyUi.Seen);

            // SwitchToFirstAliveSlot 应自动跳过阵亡的 P1 切到存活的 P2
            ControlAuthority.SwitchToFirstAliveSlot(SwitchReason.Restore);
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);

            // 手牌选牌期间关闭无关遮罩（OverlaySelection）不应误弹 HandSelection 前景栈
            ControlAuthority.PushForeground(3, SwitchReason.ChooserForeground, ForegroundSource.HandSelection);
            Assert.Equal(3, ControlAuthority.CurrentSlot!.Index);
            ControlAuthority.PopForeground(ForegroundSource.OverlaySelection);
            Assert.Equal(3, ControlAuthority.CurrentSlot!.Index);
            ControlAuthority.PopForeground(ForegroundSource.HandSelection);
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);
        }
        finally
        {
            SynchronizerRegistry.Clear();
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void CardSelectionGuard_AllowsManualSwitch_BlocksAutoTurnSwitch_AndRespectsUserPerspective()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            FakeNetHandle net = new();
            FakeContextAdapter ctx = new();
            SynchronizerRegistry.Clear();

            SoloSession.BeginFromSave(new ulong[] { 100UL, 101UL }, SoloMode.Standard);
            SoloSession.AttachNetService(net);
            SoloSession.AttachPlayers(new IPlayerView[]
            {
                new FakePlayer(100UL, "FOOL", true),
                new FakePlayer(101UL, "SILENT", true),
            });
            ControlAuthority.SetContextAdapter(ctx);
            ControlAuthority.InitializeToFirstSlot();

            // P2 回合初触发烘焙手套/赌徒筹码/工具箱选牌：自动前置到 P2
            ControlAuthority.PushForeground(2, SwitchReason.ChooserForeground, ForegroundSource.HandSelection);
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);

            bool selecting = true;
            SwitchGuard.RegisterLiveProbe(SwitchGuard.CardSelectOpen, () => selecting);

            // 自动回合推进不得抢走正在选牌的 P2 视角
            Assert.Equal(SwitchResult.Deferred, ControlAuthority.RequestSwitch(1, SwitchReason.AutoAfterEndTurn));
            Assert.Equal(2, ControlAuthority.CurrentSlot!.Index);

            // 玩家主动点击队伍面板或按快捷键查看队友 P1 手牌/遗物时应立即放行，并清理过期自动挂起
            Assert.Equal(SwitchResult.Switched, ControlAuthority.RequestSwitch(1, SwitchReason.HudClick));
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);
            Assert.False(SwitchGuard.HasPendingSwitch);

            // 玩家切回 P2 完成选牌后，PopForeground 正常恢复到初始主控槽位 P1
            Assert.Equal(SwitchResult.Switched, ControlAuthority.RequestSwitch(2, SwitchReason.Hotkey));
            selecting = false;
            ControlAuthority.PopForeground(ForegroundSource.HandSelection);
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);

            // 强模态弹窗（如商店删牌）期间仍拦截手动切换
            SwitchGuard.NotifyFlowBlock(SwitchGuard.OverlayHardModal, true);
            Assert.Equal(SwitchResult.Deferred, ControlAuthority.RequestSwitch(2, SwitchReason.Hotkey));
            Assert.Equal(1, ControlAuthority.CurrentSlot!.Index);
        }
        finally
        {
            SwitchGuard.ClearLiveProbes();
            ControlAuthority.Reset();
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }
}
