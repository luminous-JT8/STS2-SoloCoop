using System;
using System.Collections.Generic;
using SoloCoop.Core;

namespace SoloCoop.Runtime.Session;

internal interface ILoopbackSessionHandle
{
    ulong CurrentSenderId { get; }
    void SetSender(ulong netId);
    void Shutdown();
}

internal enum SoloMode
{
    Standard = 0,
    Custom = 1,
    Blitz = 2,
}

/// <summary>
/// Master lifecycle state for a SoloCoop run (Design Doc §2.2).
/// Every Harmony patch checks SoloSession.IsActive on line 1 to guarantee zero side effects outside SoloCoop.
/// </summary>
internal static class SoloSession
{
    private static readonly SlotRegistry Registry = new();

    public static bool IsActive { get; private set; }
    public static int PlayerCount => Registry.Count;
    public static SoloMode Mode { get; private set; } = SoloMode.Standard;
    public static ulong HostNetId { get; private set; }
    public static SlotRegistry Slots => Registry;
    public static ILoopbackSessionHandle? NetHandle { get; private set; }

    public static void AttachNetService(ILoopbackSessionHandle netHandle)
    {
        NetHandle = netHandle;
    }

    public static event Action? SessionStarted;
    public static event Action? SessionEnded;

    public static void Begin(int playerCount, ulong hostNetId, SoloMode mode = SoloMode.Standard)
    {
        if (IsActive)
        {
            SoloLog.Warn("SoloSession.Begin called while already active; ending previous session first.");
            End();
        }

        Registry.InitializeNew(playerCount, hostNetId);
        HostNetId = hostNetId;
        Mode = mode;
        IsActive = true;

        SoloLog.Event("session-begin", $"players={playerCount} host={hostNetId} mode={mode}");
        SessionStarted?.Invoke();
    }

    public static void BeginFromSave(IReadOnlyList<ulong> savedNetIds, SoloMode mode = SoloMode.Standard)
    {
        if (IsActive)
        {
            SoloLog.Warn("SoloSession.BeginFromSave called while already active; ending previous session first.");
            End();
        }

        Registry.InitializeFromNetIds(savedNetIds);
        HostNetId = savedNetIds[0];
        Mode = mode;
        IsActive = true;

        SoloLog.Event("session-begin", $"players={savedNetIds.Count} host={HostNetId} mode={mode} restored=true");
        SessionStarted?.Invoke();
    }

    public static void AttachPlayers(IReadOnlyList<IPlayerView> players)
    {
        if (!IsActive)
        {
            SoloLog.Warn("SoloSession.AttachPlayers ignored because no SoloCoop session is active.");
            return;
        }

        Registry.AttachPlayers(players);
    }

    /// <summary>
    /// Idempotently ends the active SoloCoop session and clears all slot state.
    /// </summary>
    public static void End()
    {
        if (!IsActive && Registry.Count == 0)
        {
            return;
        }

        IsActive = false;
        HostNetId = 0;
        Mode = SoloMode.Standard;
        NetHandle?.Shutdown();
        NetHandle = null;
        Registry.Clear();

        SoloLog.Event("session-end", "cleared=true");
        SessionEnded?.Invoke();
    }
}
