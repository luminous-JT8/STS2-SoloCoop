using System.Reflection;
using Godot;
using HarmonyLib;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.RestSite;

/// <summary>
/// Purpose: Begin per-character Rest Site sequence (preserving Mend and all multiplayer options).
/// Trigger: RestSiteSynchronizer.BeginRestSite()
/// Toggle: RST-01A | PatchTargets Key: RST-01A
/// </summary>
[HarmonyPatch]
internal static class RestSiteSynchronizer_BeginRestSite_Patch
{
    private const string TargetKey = "RST-01A";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SequenceToken token = SequenceCoordinator.BeginForAliveSlots(SequenceKind.RestSite);
        SequenceCoordinator.AdvanceControlIfActive(token);
    }
}

/// <summary>
/// Purpose: Mark current slot done after choosing a rest site option and advance to next pending slot.
/// Trigger: RestSiteSynchronizer.ChooseLocalOption(int)
/// Toggle: RST-01B | PatchTargets Key: RST-01B
/// </summary>
[HarmonyPatch]
internal static class RestSiteSynchronizer_ChooseLocalOption_Patch
{
    private const string TargetKey = "RST-01B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive)
        {
            return;
        }

        SequenceToken token = SequenceCoordinator.ActiveToken;
        if (token.IsValid && token.Kind == SequenceKind.RestSite && ControlAuthority.CurrentSlot != null)
        {
            SequenceCoordinator.MarkDone(token, ControlAuthority.CurrentSlot.Index);
            Callable.From(() => SequenceCoordinator.AdvanceControlIfActive(token)).CallDeferred();
        }
    }
}

/// <summary>
/// Purpose: Bind NRestSiteRoom to RestSiteRoomRebindAdapter so switching slots refreshes rest site options (RST-02).
/// Trigger: NRestSiteRoom._Ready()
/// Toggle: RST-02 | PatchTargets Key: RST-02
/// </summary>
[HarmonyPatch]
internal static class NRestSiteRoom__Ready_Patch
{
    private const string TargetKey = "RST-02";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(MegaCrit.Sts2.Core.Nodes.Rooms.NRestSiteRoom __instance)
    {
        GameSessionBridge.OnRestSiteRoomReady(__instance);
    }
}
