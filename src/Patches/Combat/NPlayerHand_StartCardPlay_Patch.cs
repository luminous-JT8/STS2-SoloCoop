using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// Purpose: Align ControlAuthority and LoopbackNetService sender to card owner right before manual card play (INV-1).
/// Trigger: NPlayerHand.StartCardPlay(NHandCardHolder, bool)
/// Toggle: CMB-05 | PatchTargets Key: CMB-05
/// </summary>
[HarmonyPatch]
internal static class NPlayerHand_StartCardPlay_Patch
{
    private const string TargetKey = "CMB-05";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(NHandCardHolder holder)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        if (holder?.CardModel?.Owner != null)
        {
            ControlAuthority.ForceAlign(holder.CardModel.Owner.NetId, "NPlayerHand.StartCardPlay");
        }
    }
}
