using System.Reflection;
using System.Threading.Tasks;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Helpers;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Rewards;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;
using SoloCoop.UI;

namespace SoloCoop.Patches.Rewards;

/// <summary>
/// Purpose: Inject a "一键领全队金币" quick-claim button on NRewardsScreen that claims each
/// GoldReward under its owning slot's NetId (no gold copying/mirroring — INV-3 compliant) (RWD-06).
/// Trigger: NRewardsScreen._Ready()
/// Toggle: RWD-06 | PatchTargets Key: RWD-06
/// </summary>
[HarmonyPatch]
internal static class NRewardsScreen_QuickGold_Patch
{
    private const string TargetKey = "RWD-06";
    private const string ButtonTag = "SoloCoopClaimAllGoldBtn";

    private static readonly AccessTools.FieldRef<NRewardsScreen, Control?> RewardsContainerRef =
        ReflectionCache.GetFieldRef<NRewardsScreen, Control?>("_rewardsContainer")!;

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NRewardsScreen __instance)
    {
        if (!SoloSession.IsActive || __instance.FindChild(ButtonTag, recursive: false, owned: false) != null)
        {
            return;
        }

        Button btn = new()
        {
            Name = ButtonTag,
            Text = "💰 一键领全队金币",
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -95f,
            OffsetRight = 95f,
            OffsetTop = 128f,
            OffsetBottom = 164f,
            Modulate = SlotTheme.FocusGold.ToGodotColor(),
        };
        btn.Pressed += () => TaskHelper.RunSafely(ClaimAllGoldAsync(__instance, btn));
        __instance.AddChild(btn);
    }

    private static async Task ClaimAllGoldAsync(NRewardsScreen screen, Button btn)
    {
        if (RewardsContainerRef == null || !GodotObject.IsInstanceValid(screen))
        {
            return;
        }

        btn.Disabled = true;
        Control? container = RewardsContainerRef(screen);
        if (container == null)
        {
            return;
        }

        foreach (Node child in container.GetChildren())
        {
            if (child is not NRewardButton rewardBtn || rewardBtn.Reward is not GoldReward gold || gold.Player == null)
            {
                continue;
            }

            ControlAuthority.ForceAlign(gold.Player.NetId, "ClaimAllGold");
            await RunManager.Instance.RewardsSetSynchronizer.SelectLocalReward(gold);
        }
    }
}
