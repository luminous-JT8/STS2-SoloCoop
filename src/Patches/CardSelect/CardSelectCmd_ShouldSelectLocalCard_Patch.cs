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
/// Purpose: Treat every local slot as a local chooser in CardSelectCmd and auto-foreground
/// the chooser when a cross-character effect (e.g. Droplet of Precognition) targets a background slot.
/// Trigger: CardSelectCmd.ShouldSelectLocalCard(Player)
/// Toggle: SEL-01 | PatchTargets Key: SEL-01
/// </summary>
[HarmonyPatch]
internal static class CardSelectCmd_ShouldSelectLocalCard_Patch
{
    private const string TargetKey = "SEL-01";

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

        // Do NOT set a manual CardSelectOpen lock here: hand-based card selection does not push
        // to NOverlayStack, so a manual signal would stay stuck until the 4s timeout.
        // Live probes (NPlayerHand.IsInCardSelection + ModeChanged) and NOverlayStack_Patches guard both paths.
        __result = RunManager.Instance?.NetService?.Type != NetGameType.Replay;
        return false;
    }
}
