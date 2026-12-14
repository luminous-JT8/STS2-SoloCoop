using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.HoverTips;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Powers;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;
using SoloCoop.UI;
using SoloCoop.UI.Combat;

namespace SoloCoop.Patches.Combat;

internal static class SoloPowerSlotHelper
{
    /// <summary>
    /// 解析施加该能力的玩家槽位（1..4）；若非本地多控玩家施加则返回 0。
    /// </summary>
    public static int TryResolveApplierSlotIndex(PowerModel? power)
    {
        Creature? applier = power?.Applier;
        Player? player = applier?.Player ?? applier?.PetOwner;
        return TryResolvePlayerSlotIndex(player, power?.Owner);
    }

    public static int TryResolvePlayerSlotIndex(Player? player, Creature? contextCreature = null)
    {
        if (player == null)
        {
            return 0;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(player.NetId);
        if (slot != null && slot.Index >= 1 && slot.Index <= SlotTheme.MaxSlots)
        {
            return slot.Index;
        }

        IReadOnlyList<Player>? players = contextCreature?.CombatState?.Players;
        if (players != null)
        {
            for (int i = 0; i < players.Count && i < SlotTheme.MaxSlots; i++)
            {
                if (players[i].NetId == player.NetId)
                {
                    return i + 1;
                }
            }
        }

        return 0;
    }
}

/// <summary>
/// 修复多名愚者时敌人身上的“扎穿”只能显示当前操控角色那一个的问题（CMB-12A）。
/// </summary>
[HarmonyPatch]
internal static class ImpaledPower_IsVisibleInternal_Patch
{
    private const string TargetKey = "CMB-12A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(ref bool __result)
    {
        if (SoloSession.IsActive)
        {
            __result = true;
        }
    }
}

/// <summary>
/// 将敌人身上的“扎穿”悬浮提示明确标识为 P1 / P2 扎穿的箭（CMB-12B）。
/// </summary>
[HarmonyPatch]
internal static class PowerModel_HoverTips_Patch
{
    private const string TargetKey = "CMB-12B";

    private static readonly PropertyInfo? HoverTipTitleProp = AccessTools.Property(typeof(HoverTip), nameof(HoverTip.Title));
    private static readonly PropertyInfo? HoverTipDescProp = AccessTools.Property(typeof(HoverTip), nameof(HoverTip.Description));

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(PowerModel __instance, ref IEnumerable<IHoverTip> __result)
    {
        if (!SoloSession.IsActive || !__instance.IsMutable || __instance.InstanceType != PowerInstanceType.InstancedPerApplier)
        {
            return;
        }

        int slotIndex = SoloPowerSlotHelper.TryResolveApplierSlotIndex(__instance);
        if (slotIndex < 1 || slotIndex > SlotTheme.MaxSlots)
        {
            return;
        }

        List<IHoverTip> list = __result as List<IHoverTip> ?? new List<IHoverTip>(__result);
        string expectedId = __instance.Id.ToString();
        for (int i = 0; i < list.Count; i++)
        {
            if (list[i] is HoverTip tip && tip.Id == expectedId)
            {
                object boxed = tip;
                if (__instance is ImpaledPower impaled)
                {
                    int arrowCount = impaled.Arrows.Count;
                    HoverTipTitleProp?.SetValue(boxed, ImpaledDisplayFormatter.FormatImpaledTitle(slotIndex, tip.Title, arrowCount));
                    HoverTipDescProp?.SetValue(boxed, ImpaledDisplayFormatter.FormatImpaledDescription(slotIndex, tip.Description, arrowCount, impaled.HitCounter));
                }
                else
                {
                    HoverTipTitleProp?.SetValue(boxed, ImpaledDisplayFormatter.FormatInstancedPowerTitle(slotIndex, tip.Title));
                }

                list[i] = (IHoverTip)boxed;
                break;
            }
        }

        __result = list;
    }
}
