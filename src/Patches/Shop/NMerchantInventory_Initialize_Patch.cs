using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Merchant;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
using SoloCoop.Core;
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
