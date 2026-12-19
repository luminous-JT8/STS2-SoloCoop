using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.CardSelect;

/// <summary>
/// Purpose: Treat every local slot as a local chooser in RelicSelectCmd and auto-foreground if needed (SEL-05).
/// Trigger: RelicSelectCmd.ShouldSelectLocalRelic(Player)
/// Toggle: SEL-05 | PatchTargets Key: SEL-05
/// </summary>
[HarmonyPatch]
internal static class RelicSelectCmd_ShouldSelectLocalRelic_Patch
{
    private const string TargetKey = "SEL-05";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(Player player, ref bool __result)
    {
        if (!SoloSession.IsActive || player == null)
        {
            return true;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(player.NetId);
        if (slot == null)
        {
            return true;
        }

        if (!LocalContext.IsMe(player))
        {
            ControlAuthority.PushForeground(slot.Index, SwitchReason.ChooserForeground);
        }

        // 不在此处手动置位 CardSelectOpen：选遗物走 NOverlayStack 覆盖层或异步流程，
        // 单边置位且无配对解除会导致选完遗物后仍被锁住 4 秒超时；统一由覆盖层实时探针守卫。
        __result = RunManager.Instance?.NetService?.Type != NetGameType.Replay;
        return false;
    }
}
