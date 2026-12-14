using System;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Rewards;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Rewards;

/// <summary>
/// Purpose: Guard RewardsSet.GenerateWithoutOffering against duplicate generation for the same room & player (RWD-01).
/// Trigger: RewardsSet.GenerateWithoutOffering()
/// Toggle: RWD-01 | PatchTargets Key: RWD-01
/// </summary>
[HarmonyPatch]
internal static class RewardsSet_GenerateWithoutOffering_Patch
{
    private const string TargetKey = "RWD-01";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(RewardsSet __instance, ref Task __result)
    {
        if (!SoloSession.IsActive || __instance.Room == null || __instance.Player == null)
        {
            return true;
        }

        int roomKey = RuntimeHelpers.GetHashCode(__instance.Room);
        if (!RewardDedupeGuard.TryMarkGenerated(roomKey, __instance.Player.NetId))
        {
            __result = Task.CompletedTask;
            return false;
        }

        return true;
    }
}

/// <summary>
/// Purpose: Align foreground control and serialize concurrent cross-slot RewardsSet.Offer() calls
/// (e.g. shared events PunchOff / WarHistorianRepy / BattlewornDummy.Resume) so multiple NRewardsScreens
/// never collide on NOverlayStack in the same frame (RWD-02).
/// Never copies or mirrors rewards across characters (INV-3).
/// Trigger: RewardsSet.Offer()
/// Toggle: RWD-02 | PatchTargets Key: RWD-02
/// </summary>
[HarmonyPatch]
internal static class RewardsSet_Offer_Patch
{
    private const string TargetKey = "RWD-02";

    /// <summary>
    /// 会话级串行奖励门控：每次快速 SL、保存退出或清理对局时原子轮换实例，
    /// 彻底避免奖励窗口被强行销毁（innerTask 未完成）导致静态信号量跨局永久死锁。
    /// </summary>
    private sealed class OfferGateSession
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public CancellationTokenSource Cts { get; } = new();
        public ulong? ActiveOfferNetId { get; set; }
    }

    private static OfferGateSession _session = new();

    [ThreadStatic]
    private static bool _bypassPrefix;

    public static void ResetGate()
    {
        RewardSerializationContext.ForceNonTerminal = false;
        OfferGateSession prev = Interlocked.Exchange(ref _session, new OfferGateSession());
        try
        {
            prev.Cts.Cancel();
        }
        catch
        {
            // 忽略取消通知异常
        }
    }

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(RewardsSet __instance, ref Task __result)
    {
        if (!SoloSession.IsActive || __instance.Player == null || _bypassPrefix)
        {
            return true;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(__instance.Player.NetId);
        if (slot == null)
        {
            return true;
        }

        OfferGateSession session = Volatile.Read(ref _session);

        // 同槽位嵌套重入直接对齐放行，避免自我等待死锁
        if (session.ActiveOfferNetId == __instance.Player.NetId)
        {
            if (!LocalContext.IsMe(__instance.Player))
            {
                ControlAuthority.ForceAlign(__instance.Player.NetId, "RewardsSet.Offer");
            }
            return true;
        }

        __result = OfferSerializedAsync(__instance, slot, session);
        return false;
    }

    private static async Task OfferSerializedAsync(RewardsSet set, SlotInfo slot, OfferGateSession session)
    {
        bool acquired = false;
        try
        {
            await session.Gate.WaitAsync(session.Cts.Token);
            acquired = true;

            if (!SoloSession.IsActive || set.Player == null
                || session.Cts.IsCancellationRequested
                || !ReferenceEquals(session, Volatile.Read(ref _session)))
            {
                return;
            }

            session.ActiveOfferNetId = set.Player.NetId;
            SoloLog.Event("reward-open", $"slot={slot.Index} player={set.Player.NetId} count={set.Rewards.Count}");
            if (!LocalContext.IsMe(set.Player))
            {
                ControlAuthority.ForceAlign(set.Player.NetId, "RewardsSet.Offer");
            }

            Task innerTask;
            _bypassPrefix = true;
            try
            {
                innerTask = set.Offer();
            }
            finally
            {
                _bypassPrefix = false;
            }

            await innerTask;
        }
        catch (OperationCanceledException)
        {
            // 会话清理或快速 SL 取消排队，安全退出
        }
        finally
        {
            if (acquired)
            {
                session.ActiveOfferNetId = null;
                session.Gate.Release();
            }
        }
    }
}
