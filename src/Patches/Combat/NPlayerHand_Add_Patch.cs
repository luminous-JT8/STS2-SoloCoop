using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Context;
using MegaCrit.Sts2.Core.Nodes.Cards;
using MegaCrit.Sts2.Core.Nodes.Cards.Holders;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// Purpose: Prevent newly drawn cards belonging to backgrounded slots from polluting the active NPlayerHand container.
/// Trigger: NPlayerHand.Add(NCard, int)
/// Toggle: CMB-06 | PatchTargets Key: CMB-06
/// </summary>
[HarmonyPatch]
internal static class NPlayerHand_Add_Patch
{
    private const string TargetKey = "CMB-06";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NCard card, ref NHandCardHolder? __result)
    {
        if (!SoloSession.IsActive)
        {
            return true;
        }

        if (card?.Model?.Owner != null && !LocalContext.IsMe(card.Model.Owner))
        {
            // 优先将后台槽位新抽到的 NCard 收入手牌复用池，切到该队友时零重建卡顿；无法缓存时再释放
            if (!GameSessionBridge.CombatUiAdapter.TryCacheBackgroundHandCard(card))
            {
                card.QueueFree();
            }

            __result = null;
            return false;
        }

        return true;
    }
}
