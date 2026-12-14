using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.addons.mega_text;
using MegaCrit.Sts2.Core.Nodes.Rewards;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;
using SoloCoop.UI;

namespace SoloCoop.Patches.Rewards;

/// <summary>
/// Purpose: Prefix NRewardButton text with colored [P1]..[P4] slot identity tag (RWD-03A).
/// Trigger: NRewardButton._Ready()
/// Toggle: RWD-03A | PatchTargets Key: RWD-03A
/// </summary>
[HarmonyPatch]
internal static class NRewardButton__Ready_Patch
{
    private const string TargetKey = "RWD-03A";

    private static readonly AccessTools.FieldRef<NRewardButton, MegaRichTextLabel?>? LabelRef =
        ReflectionCache.GetFieldRef<NRewardButton, MegaRichTextLabel?>("_label");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NRewardButton __instance)
    {
        if (!SoloSession.IsActive || __instance.Reward?.Player == null || LabelRef == null)
        {
            return;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(__instance.Reward.Player.NetId);
        MegaRichTextLabel? label = LabelRef(__instance);
        if (slot == null || label == null)
        {
            return;
        }

        // 使用原版 MegaRichTextLabel 方括号转义标签 [lb]/[rb]，避免将 [P2] 误解析为未闭合的 BBCode 标签
        string badgeToken = $"[lb]{slot.Badge}[rb]";
        string tag = $"[color={slot.Color.Hex}]{badgeToken}[/color] ";
        if (!label.Text.Contains(badgeToken, System.StringComparison.Ordinal))
        {
            label.Text = tag + label.Text;
        }
    }
}

/// <summary>
/// Purpose: Auto-switch control to the owning slot right before claiming a reward item (RWD-03B).
/// Trigger: NRewardButton.OnRelease()
/// Toggle: RWD-03B | PatchTargets Key: RWD-03B
/// </summary>
[HarmonyPatch]
internal static class NRewardButton_OnRelease_Patch
{
    private const string TargetKey = "RWD-03B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(NRewardButton __instance)
    {
        if (!SoloSession.IsActive || __instance.Reward?.Player == null)
        {
            return;
        }

        ControlAuthority.ForceAlign(__instance.Reward.Player.NetId, "NRewardButton.OnRelease");
    }
}
