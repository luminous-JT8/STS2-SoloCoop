using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Messages.Lobby;
using MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect;
using MegaCrit.Sts2.Core.Nodes.Screens.MainMenu;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using MegaCrit.Sts2.Core.Saves;
using MegaCrit.Sts2.Core.Unlocks;
using SoloCoop.Core;
using SoloCoop.Runtime.Net;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.Common;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;

namespace SoloCoop.Runtime.Lobby;

/// <summary>
/// Orchestrates SoloCoop lobby launch, pseudo-peer bootstrap, squad resizing (2..4),
/// per-slot character editing (including duplicates), and auto-ready synchronization.
/// </summary>
internal static class SoloLobbyCoordinator
{
    private static readonly AccessTools.FieldRef<NSubmenu, NSubmenuStack>? SubmenuStackRef =
        ReflectionCache.GetFieldRef<NSubmenu, NSubmenuStack>("_stack");

    private static readonly AccessTools.FieldRef<NCharacterSelectScreen, Control>? CharButtonContainerRef =
        ReflectionCache.GetFieldRef<NCharacterSelectScreen, Control>("_charButtonContainer");

    private static readonly AccessTools.FieldRef<NCharacterSelectButton, bool>? ButtonIsSelectedRef =
        ReflectionCache.GetFieldRef<NCharacterSelectButton, bool>("_isSelected");

    private static readonly AccessTools.FieldRef<NCharacterSelectButton, CharacterModel>? ButtonCharacterRef =
        ReflectionCache.GetFieldRef<NCharacterSelectButton, CharacterModel>("_character");

    public static int EditingSlot { get; private set; } = 1;
    public static StartRunLobby? ActiveLobby { get; private set; }
    public static NCharacterSelectScreen? ActiveScreen { get; private set; }

    public static event Action? LobbyUiChanged;

    public static void LaunchFromHostSubmenu(NMultiplayerHostSubmenu submenu)
    {
        if (SubmenuStackRef == null)
        {
            SoloLog.Error("Cannot launch SoloCoop: NSubmenu._stack field ref unavailable.");
            return;
        }

        NSubmenuStack stack = SubmenuStackRef(submenu);
        ulong hostNetId = PlatformUtil.GetLocalPlayerId(PlatformUtil.PrimaryPlatform);
        int desiredCount = SoloConfig.Current.DesiredPlayerCount;

        SoloSession.Begin(desiredCount, hostNetId, SoloMode.Standard);
        LoopbackNetService net = new(hostNetId);
        SoloSession.AttachNetService(net);

        NCharacterSelectScreen screen = stack.GetSubmenuType<NCharacterSelectScreen>();
        screen.InitializeMultiplayerAsHost(net, 4);
        stack.Push(screen);
        SoloGuideOverlay.ShowIfFirstTime(screen);

        SoloLog.Info($"Launched SoloCoop lobby (players={desiredCount}, host={hostNetId}).");
    }

    public static void OnCharacterSelectInitialized(NCharacterSelectScreen screen)
    {
        if (!SoloSession.IsActive || SoloSession.NetHandle is not LoopbackNetService net)
        {
            return;
        }

        ActiveScreen = screen;
        ActiveLobby = screen.Lobby;
        EditingSlot = 1;

        BootstrapPseudoPeers(net);
        SyncCharacterIdsFromLobby();
        LobbyUiChanged?.Invoke();
    }

    public static void ChangeSquadSize(int newCount)
    {
        if (!SoloSession.IsActive || SoloSession.NetHandle is not LoopbackNetService net || ActiveLobby == null)
        {
            return;
        }

        newCount = Math.Clamp(newCount, 2, 4);
        if (newCount == SoloSession.PlayerCount)
        {
            return;
        }

        int oldCount = SoloSession.PlayerCount;
        SoloConfig.Current.DesiredPlayerCount = newCount;
        SoloConfig.Save();

        if (newCount > oldCount)
        {
            // Rebuild registry preserving existing netIds and adding new pseudo peers.
            List<ulong> ids = new();
            for (int i = 1; i <= oldCount; i++)
            {
                ids.Add(SoloSession.Slots.BySlot(i)!.NetId);
            }

            for (int i = oldCount + 1; i <= newCount; i++)
            {
                ids.Add(SlotRegistry.CreatePseudoNetId(i));
            }

            SoloSession.Slots.InitializeFromNetIds(ids);
            for (int i = oldCount + 1; i <= newCount; i++)
            {
                ConnectPseudoPeer(net, ids[i - 1]);
            }
        }
        else
        {
            for (int i = oldCount; i > newCount; i--)
            {
                ulong peerId = SoloSession.Slots.BySlot(i)!.NetId;
                net.RemovePseudoPeer(peerId);
            }

            List<ulong> remaining = new();
            for (int i = 1; i <= newCount; i++)
            {
                remaining.Add(SoloSession.Slots.BySlot(i)!.NetId);
            }

            SoloSession.Slots.InitializeFromNetIds(remaining);
            if (EditingSlot > newCount)
            {
                EditingSlot = newCount;
            }
        }

        SyncCharacterIdsFromLobby();
        RefreshCharacterButtonsForEditingSlot();
        LobbyUiChanged?.Invoke();
    }

    public static void SetEditingSlot(int slotIndex)
    {
        if (!SoloSession.IsActive || slotIndex < 1 || slotIndex > SoloSession.PlayerCount)
        {
            return;
        }

        EditingSlot = slotIndex;
        RefreshCharacterButtonsForEditingSlot();
        LobbyUiChanged?.Invoke();
    }

    public static void CycleEditingSlot(int delta)
    {
        if (!SoloSession.IsActive || SoloSession.PlayerCount <= 0)
        {
            return;
        }

        int next = ((EditingSlot - 1 + delta) % SoloSession.PlayerCount + SoloSession.PlayerCount) % SoloSession.PlayerCount + 1;
        SetEditingSlot(next);
    }

    /// <summary>
    /// Routes StartRunLobby.SetLocalCharacter to the currently edited slot.
    /// Returns true to let original run (for P1), or false when handled for pseudo-peer P2..P4.
    /// </summary>
    public static bool HandleCharacterSelection(StartRunLobby lobby, CharacterModel character, bool isRotatingDread)
    {
        if (!SoloSession.IsActive || SoloSession.NetHandle is not LoopbackNetService net)
        {
            return true;
        }

        SlotInfo? targetSlot = SoloSession.Slots.BySlot(EditingSlot);
        if (targetSlot == null)
        {
            return true;
        }

        SoloSession.Slots.UpdateCharacterSelection(targetSlot.Index, character.Id.Entry);

        if (targetSlot.Index == 1)
        {
            net.SetSender(SoloSession.HostNetId);
            LobbyUiChanged?.Invoke();
            return true;
        }

        LobbyPlayerChangedCharacterMessage msg = new()
        {
            character = character,
            isRotatingDread = isRotatingDread,
        };
        net.DispatchAs(msg, targetSlot.NetId);
        RefreshCharacterButtonsForEditingSlot();
        LobbyUiChanged?.Invoke();
        return false;
    }

    public static void SyncPseudoPeersReady(bool ready)
    {
        if (!SoloSession.IsActive || SoloSession.NetHandle is not LoopbackNetService net)
        {
            return;
        }

        for (int i = 2; i <= SoloSession.PlayerCount; i++)
        {
            SlotInfo? slot = SoloSession.Slots.BySlot(i);
            if (slot == null)
            {
                continue;
            }

            net.DispatchAs(new LobbyPlayerSetReadyMessage { ready = ready }, slot.NetId);
        }

        net.SetSender(SoloSession.HostNetId);
        LobbyUiChanged?.Invoke();
    }

    public static void RandomizeAllSlots()
    {
        if (!SoloSession.IsActive || ActiveLobby == null || SoloSession.NetHandle is not LoopbackNetService net)
        {
            return;
        }

        List<CharacterModel> unlocked = ModelDb.AllCharacters.ToList();
        if (unlocked.Count == 0)
        {
            return;
        }

        Random rng = new();
        int savedEditing = EditingSlot;
        for (int i = 1; i <= SoloSession.PlayerCount; i++)
        {
            CharacterModel pick = unlocked[rng.Next(unlocked.Count)];
            EditingSlot = i;
            if (i == 1)
            {
                ActiveLobby.SetLocalCharacter(pick);
            }
            else
            {
                HandleCharacterSelection(ActiveLobby, pick, false);
            }
        }

        EditingSlot = savedEditing;
        RefreshCharacterButtonsForEditingSlot();
        LobbyUiChanged?.Invoke();
    }

    public static string? FormatPseudoPeerName(ulong playerId)
    {
        if (!SoloSession.IsActive)
        {
            return null;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(playerId);
        if (slot == null || !slot.IsPseudoPeer)
        {
            return null;
        }

        return SoloCoop.UI.SlotTheme.FormatDisplayName(slot.Index, slot.CharacterId);
    }

    private static void BootstrapPseudoPeers(LoopbackNetService net)
    {
        for (int i = 2; i <= SoloSession.PlayerCount; i++)
        {
            SlotInfo? slot = SoloSession.Slots.BySlot(i);
            if (slot != null)
            {
                ConnectPseudoPeer(net, slot.NetId);
            }
        }
    }

    private static void ConnectPseudoPeer(LoopbackNetService net, ulong peerId)
    {
        net.AddPseudoPeer(peerId);

        ProgressState progress = SaveManager.Instance.Progress;
        ClientLobbyJoinRequestMessage joinRequest = new()
        {
            unlockState = new UnlockState(progress).ToSerializable(),
            maxStandardAscension = progress.MaxMultiplayerAscension,
            maxBlitzAscension = progress.MaxBlitzAscension,
        };
        net.DispatchAs(joinRequest, peerId);
    }

    private static void SyncCharacterIdsFromLobby()
    {
        if (ActiveLobby == null)
        {
            return;
        }

        foreach (StartRunLobbyPlayer lp in ActiveLobby.Players)
        {
            SlotInfo? slot = SoloSession.Slots.ByNetId(lp.id);
            if (slot != null && lp.character != null)
            {
                SoloSession.Slots.UpdateCharacterSelection(slot.Index, lp.character.Id.Entry);
            }
        }
    }

    private static void RefreshCharacterButtonsForEditingSlot()
    {
        if (ActiveScreen == null || CharButtonContainerRef == null || ButtonIsSelectedRef == null || ButtonCharacterRef == null)
        {
            return;
        }

        SlotInfo? editing = SoloSession.Slots.BySlot(EditingSlot);
        if (editing == null)
        {
            return;
        }

        Control container = CharButtonContainerRef(ActiveScreen);
        foreach (Node child in container.GetChildren())
        {
            if (child is not NCharacterSelectButton btn)
            {
                continue;
            }

            CharacterModel? model = ButtonCharacterRef(btn);
            bool matches = model != null && string.Equals(model.Id.Entry, editing.CharacterId, StringComparison.OrdinalIgnoreCase);
            if (!matches && ButtonIsSelectedRef(btn))
            {
                btn.Deselect();
            }
        }
    }
}
