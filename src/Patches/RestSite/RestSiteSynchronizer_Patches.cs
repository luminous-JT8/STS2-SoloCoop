using System.Collections;
using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.RestSite;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.RestSite;

/// <summary>
/// Purpose: Begin per-character Rest Site sequence (preserving Mend and all multiplayer options).
/// Trigger: RestSiteSynchronizer.BeginRestSite()
/// Toggle: RST-01A | PatchTargets Key: RST-01A
/// </summary>
[HarmonyPatch]
internal static class RestSiteSynchronizer_BeginRestSite_Patch
{
    private const string TargetKey = "RST-01A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SequenceToken token = SequenceCoordinator.BeginForAliveSlots(SequenceKind.RestSite);
        SequenceCoordinator.AdvanceControlIfActive(token);
    }
}

/// <summary>
/// 用途：等待篝火选项（含 Mend 选目标、Smith 选牌等异步选项）真正成功执行完毕且无剩余选项后，
/// 再标记当前槽位完成并切到下一位待决策角色，避免点击 Mend 后立即切人导致选项失效（RST-01B）。
/// 触发点：RestSiteSynchronizer.ChooseLocalOption(int)
/// </summary>
[HarmonyPatch]
internal static class RestSiteSynchronizer_ChooseLocalOption_Patch
{
    private const string TargetKey = "RST-01B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(RestSiteSynchronizer __instance, ref Task<bool> __result)
    {
        if (!SoloSession.IsActive || __result == null)
        {
            return;
        }

        SequenceToken token = SequenceCoordinator.ActiveToken;
        SlotInfo? actingSlot = ControlAuthority.CurrentSlot;
        if (!token.IsValid || token.Kind != SequenceKind.RestSite || actingSlot == null)
        {
            return;
        }

        __result = AwaitOptionAndAdvanceAsync(__result, __instance, token, actingSlot.Index, actingSlot.NetId);
    }

    /// <summary>
    /// 异步等待当前篝火选项完成：执行期间锁定防误切，成功且无剩余选项时再推进到下一位角色。
    /// </summary>
    private static async Task<bool> AwaitOptionAndAdvanceAsync(
        Task<bool> inner,
        RestSiteSynchronizer synchronizer,
        SequenceToken token,
        int actingSlotIndex,
        ulong actingNetId)
    {
        SwitchGuard.NotifyFlowBlock(SwitchGuard.ActionRunning, true);
        try
        {
            bool succeeded = await inner;
            if (!SoloSession.IsActive || !succeeded)
            {
                return succeeded;
            }

            // 若角色拥有可多次行动的遗物且仍有剩余篝火选项，保持当前角色不提前切走
            bool hasRemainingOptions = false;
            try
            {
                hasRemainingOptions = synchronizer.GetOptionsForPlayer(actingNetId).Count > 0;
            }
            catch
            {
                hasRemainingOptions = false;
            }

            if (!hasRemainingOptions)
            {
                SequenceCoordinator.MarkDone(token, actingSlotIndex);
                Callable.From(() => SequenceCoordinator.AdvanceControlIfActive(token)).CallDeferred();
            }

            return true;
        }
        finally
        {
            SwitchGuard.NotifyFlowBlock(SwitchGuard.ActionRunning, false);
        }
    }
}

/// <summary>
/// Purpose: Bind NRestSiteRoom to RestSiteRoomRebindAdapter so switching slots refreshes rest site options (RST-02).
/// Trigger: NRestSiteRoom._Ready()
/// Toggle: RST-02 | PatchTargets Key: RST-02
/// </summary>
[HarmonyPatch]
internal static class NRestSiteRoom__Ready_Patch
{
    private const string TargetKey = "RST-02";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NRestSiteRoom __instance)
    {
        GameSessionBridge.OnRestSiteRoomReady(__instance);
        if (!SoloSession.IsActive || __instance?.Characters == null)
        {
            return;
        }

        // 支持直接左键点击篝火旁围坐的原版队友角色模型切换该角色的篝火决策（Mend 瞄准时不拦截）
        foreach (NRestSiteCharacter character in __instance.Characters)
        {
            if (character?.Hitbox == null || character.Player == null)
            {
                continue;
            }

            NRestSiteCharacter captured = character;
            captured.Hitbox.GuiInput += @event =>
            {
                if (!SoloSession.IsActive || @event is not InputEventMouseButton mb
                    || mb.ButtonIndex != MouseButton.Left || mb.Pressed)
                {
                    return;
                }

                if (NTargetManager.Instance.IsInSelection
                    || NTargetManager.Instance.LastTargetingFinishedFrame == __instance.GetTree().GetFrame())
                {
                    return;
                }

                SlotInfo? slot = SoloSession.Slots.ByNetId(captured.Player.NetId);
                if (slot != null && slot.IsAlive && !SequenceCoordinator.IsDone(slot.Index))
                {
                    ControlAuthority.RequestSwitch(slot.Index, SwitchReason.HudClick);
                }
            };
        }
    }
}

/// <summary>
/// 用途：离开篝火房时自动为其余全部本地槽位（含阵亡角色或未选完直接点地图跳过的角色）完成篝火退出同步（RST-01C），
/// 防止 RestSiteRoom.Exit 中的 AfterAllRestSitesCompleted 永久挂起导致黑屏。
/// 触发点：RestSiteSynchronizer.BeforeLocalRestSiteExited()
/// </summary>
[HarmonyPatch]
internal static class RestSiteSynchronizer_BeforeLocalRestSiteExited_Patch
{
    private const string TargetKey = "RST-01C";

    private static readonly FieldInfo? RestSitesField =
        AccessTools.Field(typeof(RestSiteSynchronizer), "_restSites");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(RestSiteSynchronizer __instance)
    {
        if (!SoloSession.IsActive || VoteAutoCompleter.IsAutoFilling)
        {
            return;
        }

        VoteAutoCompleter.FillRemainingSlots(
            "rest-site-exit",
            _ => __instance.BeforeLocalRestSiteExited(),
            includeDead: true);

        // 兜底：若某个槽位初始 options 为空导致 BeforeLocalRestSiteExited 未触发 SetResult，在此确保全部完成
        if (RestSitesField?.GetValue(__instance) is IEnumerable entries)
        {
            FieldInfo? tcsField = null;
            foreach (object? entry in entries)
            {
                if (entry == null)
                {
                    continue;
                }

                tcsField ??= AccessTools.Field(entry.GetType(), "completionTaskSource");
                if (tcsField?.GetValue(entry) is TaskCompletionSource tcs)
                {
                    tcs.TrySetResult();
                }
            }
        }
    }
}
