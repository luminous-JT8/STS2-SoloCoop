using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Treasure;

/// <summary>
/// 宝箱房多人选物协调器：支持阵亡队友自动弃权开奖与 Blitz 多轮选物续接。
/// </summary>
internal static class TreasureSequenceHelper
{
    private static bool _isAutoSkippingDead;
    public static bool IsAutoSkippingDead => _isAutoSkippingDead;

    public static void StartRoundAndAutoSkipDead(TreasureRoomRelicSynchronizer sync)
    {
        if (sync.CurrentRelics == null || sync.CurrentRelics.Count == 0)
        {
            return;
        }

        SequenceToken token = SequenceCoordinator.BeginForAliveSlots(SequenceKind.Treasure);
        AutoSkipDeadSlots(sync);
        SequenceCoordinator.AdvanceControlIfActive(token);
    }

    private static void AutoSkipDeadSlots(TreasureRoomRelicSynchronizer sync)
    {
        if (sync.CurrentRelics == null || sync.CurrentRelics.Count == 0)
        {
            return;
        }

        SlotInfo? origin = ControlAuthority.CurrentSlot ?? SoloSession.Slots.BySlot(1);
        _isAutoSkippingDead = true;
        try
        {
            using (ControlAuthority.EnterSilentScope())
            {
                for (int s = 1; s <= SoloSession.PlayerCount; s++)
                {
                    SlotInfo? slot = SoloSession.Slots.BySlot(s);
                    if (slot == null || slot.IsAlive)
                    {
                        continue;
                    }

                    ControlAuthority.RequestSwitch(s, SwitchReason.ForceAlign);
                    sync.SkipRelicLocally();
                }

                if (origin != null)
                {
                    ControlAuthority.RequestSwitch(origin.Index, SwitchReason.ForceAlign);
                }
            }
        }
        finally
        {
            _isAutoSkippingDead = false;
        }
    }
}

/// <summary>
/// Purpose: Start per-character Treasure Room relic selection sequence.
/// Trigger: TreasureRoomRelicSynchronizer.BeginRelicPicking()
/// Toggle: TRS-01A | PatchTargets Key: TRS-01A
/// </summary>
[HarmonyPatch]
internal static class TreasureRoomRelicSynchronizer_BeginRelicPicking_Patch
{
    private const string TargetKey = "TRS-01A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(TreasureRoomRelicSynchronizer __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        TreasureSequenceHelper.StartRoundAndAutoSkipDead(__instance);
    }
}

/// <summary>
/// Purpose: Advance to the next pending local slot after picking a treasure relic.
/// Trigger: TreasureRoomRelicSynchronizer.PickRelicLocally(int?)
/// Toggle: TRS-01B | PatchTargets Key: TRS-01B
/// </summary>
[HarmonyPatch]
internal static class TreasureRoomRelicSynchronizer_PickRelicLocally_Patch
{
    private const string TargetKey = "TRS-01B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(TreasureRoomRelicSynchronizer __instance)
    {
        if (!SoloSession.IsActive || TreasureSequenceHelper.IsAutoSkippingDead)
        {
            return;
        }

        SequenceToken token = SequenceCoordinator.ActiveToken;
        if (token.IsValid && token.Kind == SequenceKind.Treasure && ControlAuthority.CurrentSlot != null)
        {
            SequenceCoordinator.MarkDone(token, ControlAuthority.CurrentSlot.Index);
            Callable.From(() =>
            {
                if (!SoloSession.IsActive)
                {
                    return;
                }

                if (!SequenceCoordinator.IsComplete(token))
                {
                    SequenceCoordinator.AdvanceControlIfActive(token);
                }
                else if (__instance.CurrentRelics is { Count: > 0 })
                {
                    // Blitz 模式存在第 2 轮宝箱选物，上一轮全员选完后自动开启下一轮序列
                    TreasureSequenceHelper.StartRoundAndAutoSkipDead(__instance);
                }
            }).CallDeferred();
        }
    }
}

/// <summary>
/// Purpose: Abort active treasure sequence cleanly when exiting the treasure room.
/// Trigger: TreasureRoomRelicSynchronizer.OnRoomExited()
/// Toggle: TRS-01C | PatchTargets Key: TRS-01C
/// </summary>
[HarmonyPatch]
internal static class TreasureRoomRelicSynchronizer_OnRoomExited_Patch
{
    private const string TargetKey = "TRS-01C";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        if (SequenceCoordinator.ActiveToken.Kind == SequenceKind.Treasure)
        {
            SequenceCoordinator.Abort("treasure-room-exited");
        }
    }
}
