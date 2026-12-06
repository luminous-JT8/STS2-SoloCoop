using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;
using SoloCoop.Core;
using SoloCoop.UI.Settings;

namespace SoloCoop.Patches.UI;

/// <summary>
/// Purpose: Inject SoloCoop customizable hotkey entries (Switch Slot 1..4 and Quick SL) into
/// STS2's native NInputSettingsPanel and wire native Reset-to-Default (UIX-02A).
/// Trigger: NInputSettingsPanel._Ready()
/// Toggle: UIX-02A | PatchTargets Key: UIX-02A
/// </summary>
[HarmonyPatch]
internal static class NInputSettingsPanel__Ready_Patch
{
    private const string TargetKey = "UIX-02A";

    private static readonly AccessTools.FieldRef<NInputSettingsPanel, NButton>? ResetButtonRef =
        ReflectionCache.GetFieldRef<NInputSettingsPanel, NButton>("_resetToDefaultButton");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NInputSettingsPanel __instance)
    {
        if (__instance == null || !GodotObject.IsInstanceValid(__instance) || __instance.Content == null)
        {
            return;
        }

        SoloSettingsInputState.RegisterInputPanel(__instance);
        SoloSettingsInputSection section = SoloSettingsInputSection.Attach(__instance);

        NButton? resetButton = ResetButtonRef != null ? ResetButtonRef(__instance) : null;
        if (resetButton != null && GodotObject.IsInstanceValid(resetButton))
        {
            resetButton.Connect(
                NClickableControl.SignalName.Released,
                Callable.From<NClickableControl>(_ =>
                {
                    if (GodotObject.IsInstanceValid(section))
                    {
                        section.ResetDefaultsAndRefresh();
                    }
                }));
        }
    }
}

/// <summary>
/// Purpose: Track NSettingsScreen lifetime/visibility so global SoloCoop hotkeys are suppressed
/// whenever the native settings screen is open (UIX-02B).
/// Trigger: NSettingsScreen._Ready()
/// Toggle: UIX-02B | PatchTargets Key: UIX-02B
/// </summary>
[HarmonyPatch]
internal static class NSettingsScreen__Ready_Patch
{
    private const string TargetKey = "UIX-02B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(NSettingsScreen __instance)
    {
        SoloSettingsInputState.RegisterSettingsScreen(__instance);
    }
}
