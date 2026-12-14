using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Entities.FoolArrows;
using MegaCrit.Sts2.Core.Entities.Powers;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Nodes.Combat;
using MegaCrit.Sts2.Core.Nodes.Vfx;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;
using SoloCoop.UI;

namespace SoloCoop.Patches.Combat;

/// <summary>
/// 在敌人状态栏的“扎穿”（及按施加者实例化的能力）图标左上角绘制 P1/P2 槽位专属色角标（CMB-12C）。
/// </summary>
[HarmonyPatch]
internal static class NPower_Reload_SlotBadge_Patch
{
    private const string TargetKey = "CMB-12C";
    private const string BadgeNodeName = "SoloCoopSlotBadge";

    private static readonly FieldInfo? ModelField = AccessTools.Field(typeof(NPower), "_model");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NPower __instance)
    {
        if (!SoloSession.IsActive || !__instance.IsNodeReady())
        {
            return;
        }

        Label? badge = __instance.GetNodeOrNull<Label>(BadgeNodeName);
        PowerModel? model = ModelField?.GetValue(__instance) as PowerModel;
        int slotIndex = (model != null && model.IsMutable && model.InstanceType == PowerInstanceType.InstancedPerApplier)
            ? SoloPowerSlotHelper.TryResolveApplierSlotIndex(model)
            : 0;

        if (slotIndex < 1 || slotIndex > SlotTheme.MaxSlots)
        {
            if (badge != null)
            {
                badge.Visible = false;
            }
            return;
        }

        if (badge == null)
        {
            badge = new Label
            {
                Name = BadgeNodeName,
                MouseFilter = Control.MouseFilterEnum.Ignore,
                Position = new Vector2(-3f, -6f),
                ZIndex = 2,
            };
            badge.AddThemeFontSizeOverride("font_size", 11);
            badge.AddThemeColorOverride("font_outline_color", new Color(0.05f, 0.06f, 0.09f, 0.96f));
            badge.AddThemeConstantOverride("outline_size", 4);
            __instance.AddChild(badge);
        }

        badge.Text = SlotTheme.GetBadge(slotIndex);
        badge.AddThemeColorOverride("font_color", SlotTheme.GetColor(slotIndex).ToGodotColor());
        badge.Visible = true;
    }
}

/// <summary>
/// 为插在敌人身上的实体箭矢染上 P1/P2 槽位色调并错开角度，避免多名愚者的箭完全重叠（CMB-12D）。
/// </summary>
[HarmonyPatch]
internal static class NImpaledArrowVfx_Ready_SlotTint_Patch
{
    private const string TargetKey = "CMB-12D";

    private static readonly FieldInfo? ArrowSlotField = AccessTools.Field(typeof(NImpaledArrowVfx), "_arrowSlot");
    private static readonly FieldInfo? CreatureField = AccessTools.Field(typeof(NImpaledArrowVfx), "_creature");
    private static readonly FieldInfo? FrontVisualField = AccessTools.Field(typeof(NImpaledArrowVfx), "_frontArrowVisual");
    private static readonly FieldInfo? BackVisualField = AccessTools.Field(typeof(NImpaledArrowVfx), "_backArrowVisual");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NImpaledArrowVfx __instance)
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        ArrowSlot? arrowSlot = ArrowSlotField?.GetValue(__instance) as ArrowSlot;
        Creature? creature = CreatureField?.GetValue(__instance) as Creature;
        int slotIndex = SoloPowerSlotHelper.TryResolvePlayerSlotIndex(arrowSlot?.owner, creature);
        if (slotIndex < 1 || slotIndex > SlotTheme.MaxSlots)
        {
            return;
        }

        Color tint = Colors.White.Lerp(SlotTheme.GetColor(slotIndex).ToGodotColor(), 0.48f);
        Node2D? front = FrontVisualField?.GetValue(__instance) as Node2D;
        Node2D? back = BackVisualField?.GetValue(__instance) as Node2D;
        if (front != null) front.Modulate = tint;
        if (back != null) back.Modulate = tint;

        if (slotIndex > 1 && front != null && back != null)
        {
            float sign = (slotIndex % 2 == 0) ? 1f : -1f;
            float angleDelta = (slotIndex - 1) * 11f * sign;
            Vector2 posDelta = new((slotIndex - 1) * 7f * sign, (slotIndex - 1) * -3f);
            front.RotationDegrees += angleDelta;
            back.RotationDegrees += angleDelta;
            front.Position += posDelta;
            back.Position += posDelta;
        }
    }
}
