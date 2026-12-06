using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Saves.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Net;
using SoloCoop.Runtime.Save;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Patches.Save;

/// <summary>
/// Purpose: Persist SoloCoop sidecar metadata whenever a SoloCoop run is saved (SAV-01).
/// Trigger: SaveManager.SaveRun(AbstractRoom, bool)
/// Toggle: SAV-01 | PatchTargets Key: SAV-01
/// </summary>
[HarmonyPatch]
internal static class SaveManager_SaveRun_Patch
{
    private const string TargetKey = "SAV-01";

    private static readonly AccessTools.FieldRef<MegaCrit.Sts2.Core.Runs.RunManager, long>? StartTimeRef =
        ReflectionCache.GetFieldRef<MegaCrit.Sts2.Core.Runs.RunManager, long>("_startTime");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix()
    {
        if (!SoloSession.IsActive || SoloSession.PlayerCount < 2)
        {
            return;
        }

        MegaCrit.Sts2.Core.Runs.RunManager? rm = MegaCrit.Sts2.Core.Runs.RunManager.Instance;
        long startTime = 0L;
        if (rm != null && StartTimeRef != null)
        {
            startTime = StartTimeRef(rm);
        }

        if (startTime <= 0 && rm?.DebugOnlyGetState() != null)
        {
            startTime = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        }

        List<ulong> ids = new(SoloSession.PlayerCount);
        for (int s = 1; s <= SoloSession.PlayerCount; s++)
        {
            SlotInfo? slot = SoloSession.Slots.BySlot(s);
            if (slot != null)
            {
                ids.Add(slot.NetId);
            }
        }

        if (ids.Count >= 2 && startTime > 0)
        {
            SoloSaveSidecar.Write(startTime, ids, SoloSession.Mode);
        }
    }
}

/// <summary>
/// Purpose: Detect SoloCoop multiplayer saves on Continue and bootstrap LoopbackNetService + LoadRunLobby automatically (SAV-02A).
/// Trigger: NMultiplayerSubmenu.StartHost(SerializableRun)
/// Toggle: SAV-02A | PatchTargets Key: SAV-02A
/// </summary>
[HarmonyPatch]
internal static class NMultiplayerSubmenu_StartHostSave_Patch
{
    private const string TargetKey = "SAV-02A";

    private static readonly AccessTools.FieldRef<NSubmenu, NSubmenuStack>? StackRef =
        ReflectionCache.GetFieldRef<NSubmenu, NSubmenuStack>("_stack");

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static bool Prefix(NMultiplayerSubmenu __instance, SerializableRun run)
    {
        if (run?.Players == null || StackRef == null)
        {
            return true;
        }

        List<ulong> playerIds = new(run.Players.Count);
        foreach (SerializablePlayer p in run.Players)
        {
            playerIds.Add(p.NetId);
        }

        if (!SoloSaveSidecar.TryResolveSoloCoopSlots(run.StartTime, playerIds, out List<ulong> slots, out SoloMode mode))
        {
            return true;
        }

        SoloSession.BeginFromSave(slots, mode);
        LoopbackNetService net = new(slots[0]);
        SoloSession.AttachNetService(net);

        NSubmenuStack stack = StackRef(__instance);
        NMultiplayerLoadGameScreen screen = stack.GetSubmenuType<NMultiplayerLoadGameScreen>();
        screen.InitializeAsHost(net, run);
        stack.Push(screen);

        for (int i = 1; i < slots.Count; i++)
        {
            ulong peerId = slots[i];
            net.AddPseudoPeer(peerId);
            net.DispatchAs(new ClientLoadJoinRequestMessage(), peerId);
        }

        SoloLog.Event("load-restore", $"startTime={run.StartTime} slots={slots.Count} mode={mode}");
        return false;
    }
}

/// <summary>
/// Purpose: Auto-ready pseudo-peers P2..Pn when Host clicks Ready in LoadRunLobby (SAV-02B).
/// Trigger: LoadRunLobby.SetReady(bool)
/// Toggle: SAV-02B | PatchTargets Key: SAV-02B
/// </summary>
[HarmonyPatch]
internal static class LoadRunLobby_SetReady_Patch
{
    private const string TargetKey = "SAV-02B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Prefix(bool ready)
    {
        if (!SoloSession.IsActive || SoloSession.NetHandle is not LoopbackNetService net)
        {
            return;
        }

        for (int s = 2; s <= SoloSession.PlayerCount; s++)
        {
            SlotInfo? slot = SoloSession.Slots.BySlot(s);
            if (slot != null)
            {
                net.DispatchAs(new LobbyPlayerSetReadyMessage { ready = ready }, slot.NetId);
            }
        }

        net.SetSender(SoloSession.HostNetId);
    }
}
