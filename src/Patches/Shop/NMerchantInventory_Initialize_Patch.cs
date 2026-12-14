using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.Shop;

namespace SoloCoop.Patches.Shop;

/// <summary>
/// Purpose: Track active NMerchantInventory and align ControlAuthority when shop opens (SHP-01).
/// Trigger: NMerchantInventory.Initialize(MerchantInventory, MerchantDialogueSet)
/// Toggle: SHP-01 | PatchTargets Key: SHP-01
/// </summary>
[HarmonyPatch]
internal static class NMerchantInventory_Initialize_Patch
{
    private const string TargetKey = "SHP-01";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NMerchantInventory __instance, MerchantInventory inventory, MerchantDialogueSet dialogue)
    {
        if (!SoloSession.IsActive || inventory == null)
        {
            return;
        }

        SoloLog.Trace($"Shop initialized for active slot={ControlAuthority.CurrentSlot?.Index ?? 1}.");
        ControlAuthority.AssertConsistent("NMerchantInventory.Initialize");
        GameSessionBridge.OnMerchantInventoryInitialized(__instance);
        ShopWalletTabs.Attach(__instance);
    }
}

/// <summary>
/// 用途：玩家点击商人地毯打开货架时同步展开钱包切换栏（SHP-02）。
/// </summary>
[HarmonyPatch]
internal static class NMerchantInventory_Open_Patch
{
    private const string TargetKey = "SHP-02";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NMerchantInventory __instance)
    {
        if (!SoloSession.IsActive || __instance == null)
        {
            return;
        }

        ShopWalletTabs.NotifyInventoryOpened(__instance);
    }
}

/// <summary>
/// 用途：v0.115.0 新增了 MerchantRoom.BeforeExit -> WaitForAllPlayersLeaving 多人离开商店同步屏障；
/// 当本地控制槽位离开商店时，自动为其余全部本地槽位（含阵亡槽位）同步标记离开（SHP-03），消除离开商店进入下一房间时的黑屏死锁。
/// 触发点：MerchantSynchronizer.BeforeLocalMerchantExited()
/// </summary>
[HarmonyPatch]
internal static class MerchantSynchronizer_BeforeLocalMerchantExited_Patch
{
    private const string TargetKey = "SHP-03";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(MerchantSynchronizer __instance)
    {
        if (!SoloSession.IsActive || VoteAutoCompleter.IsAutoFilling)
        {
            return;
        }

        VoteAutoCompleter.FillRemainingSlots(
            "merchant-exit",
            _ => __instance.BeforeLocalMerchantExited(),
            includeDead: true);
    }
}
