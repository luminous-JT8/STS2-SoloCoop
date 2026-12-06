using System.Reflection;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using SoloCoop.Core;
using SoloCoop.Input;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.Common;
using SoloCoop.UI.Settings;
using SoloCoop.UI.SquadOverview;

namespace SoloCoop.Patches.UI;

/// <summary>
/// Purpose: Intercept SoloCoop hotkeys and modal key capture before vanilla input handling and consume when handled.
/// Trigger: NGame._Input(InputEvent)
/// Toggle: INP-01 | PatchTargets Key: INP-01
/// </summary>
[HarmonyPatch]
internal static class NGame__Input_Patch
{
    private const string TargetKey = "INP-01";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NGame __instance, InputEvent inputEvent)
    {
        if (SoloSettingsInputSection.TryCaptureRebindInput(inputEvent)
            || SoloGuideOverlay.TryHandleInput(inputEvent)
            || SquadOverviewPanel.TryHandleEscape(inputEvent))
        {
            __instance.GetViewport()?.SetInputAsHandled();
            return false;
        }

        if (!SoloSession.IsActive)
        {
            return true;
        }

        if (HotkeyRouter.TryHandleInput(inputEvent))
        {
            __instance.GetViewport()?.SetInputAsHandled();
            return false;
        }

        return true;
    }
}
