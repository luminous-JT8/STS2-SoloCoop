using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using SoloCoop.Core;

namespace SoloCoop.Patches.Lobby;

/// <summary>
/// Purpose: Ensure new profiles (NumberOfRuns == 0) still enter NMultiplayerHostSubmenu instead of auto-hosting standard.
/// Trigger: NMultiplayerSubmenu.OnHostPressed(NButton)
/// Toggle: LBY-02 | PatchTargets Key: LBY-02
/// </summary>
[HarmonyPatch]
internal static class NMultiplayerSubmenu_OnHostPressed_Patch
{
    private const string TargetKey = "LBY-02";

    private static readonly AccessTools.FieldRef<NSubmenu, NSubmenuStack>? StackRef =
        ReflectionCache.GetFieldRef<NSubmenu, NSubmenuStack>("_stack");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NMultiplayerSubmenu __instance)
    {
        if (StackRef == null)
        {
            return true;
        }

        StackRef(__instance).PushSubmenuType<NMultiplayerHostSubmenu>();
        return false;
    }
}
