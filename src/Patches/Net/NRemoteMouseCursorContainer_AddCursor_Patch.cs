using System.Reflection;
using HarmonyLib;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Net;

/// <summary>
/// Purpose: Suppress remote mouse cursor rendering for local pseudo-peers.
/// Trigger: NRemoteMouseCursorContainer.AddCursor(ulong)
/// Toggle: NET-04A | PatchTargets Key: NET-04A
/// </summary>
[HarmonyPatch]
internal static class NRemoteMouseCursorContainer_AddCursor_Patch
{
    private const string TargetKey = "NET-04A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix()
    {
        if (!SoloSession.IsActive)
        {
            return true;
        }

        return false;
    }
}
