using System;
using System.Collections.Generic;
using SoloCoop.UI;

namespace SoloCoop.Runtime.Session;

/// <summary>
/// Maps 1..4 local slots to their authoritative NetIds and Player references.
/// Always keys identity by NetId (never CharacterId) so duplicate characters never collide.
/// </summary>
internal sealed class SlotRegistry
{
    public const ulong PseudoNetIdMask = 0xFFFF_FFFF_FFFF_FFF0UL;
    public const ulong PseudoNetIdPrefix = 0x5C00_0000_0000_0000UL;

    private readonly List<SlotInfo> _slots = new(SlotTheme.MaxSlots);
    private readonly Dictionary<int, SlotInfo> _bySlot = new(SlotTheme.MaxSlots);
    private readonly Dictionary<ulong, SlotInfo> _byNetId = new(SlotTheme.MaxSlots);

    public IReadOnlyList<SlotInfo> All => _slots;
    public int Count => _slots.Count;

    public static ulong CreatePseudoNetId(int slotIndex)
    {
        if (slotIndex < 2 || slotIndex > SlotTheme.MaxSlots)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), slotIndex, "Pseudo peer slot must be in 2..4.");
        }

        return PseudoNetIdPrefix | (uint)slotIndex;
    }

    public static bool TryParsePseudoSlot(ulong netId, out int slotIndex)
    {
        if ((netId & PseudoNetIdMask) == PseudoNetIdPrefix)
        {
            ulong raw = netId & ~PseudoNetIdMask;
            if (raw >= 2 && raw <= SlotTheme.MaxSlots)
            {
                slotIndex = (int)raw;
                return true;
            }
        }

        slotIndex = -1;
        return false;
    }

    public void InitializeNew(int playerCount, ulong hostNetId)
    {
        if (playerCount < 2 || playerCount > SlotTheme.MaxSlots)
        {
            throw new ArgumentOutOfRangeException(nameof(playerCount), playerCount, "Player count must be in 2..4.");
        }

        Clear();
        AddSlot(new SlotInfo(1, hostNetId, isPseudoPeer: false));
        for (int i = 2; i <= playerCount; i++)
        {
            AddSlot(new SlotInfo(i, CreatePseudoNetId(i), isPseudoPeer: true));
        }
    }

    public void InitializeFromNetIds(IReadOnlyList<ulong> netIds)
    {
        if (netIds == null || netIds.Count < 2 || netIds.Count > SlotTheme.MaxSlots)
        {
            throw new ArgumentException("Saved netIds must contain between 2 and 4 entries.", nameof(netIds));
        }

        Clear();
        for (int i = 0; i < netIds.Count; i++)
        {
            int slotIndex = i + 1;
            ulong netId = netIds[i];
            if (_byNetId.ContainsKey(netId))
            {
                throw new ArgumentException($"Duplicate NetId {netId} in saved slot list.", nameof(netIds));
            }

            bool isPseudo = i > 0 || TryParsePseudoSlot(netId, out _);
            AddSlot(new SlotInfo(slotIndex, netId, isPseudo));
        }
    }

    public void AttachPlayers(IReadOnlyList<IPlayerView> players)
    {
        foreach (SlotInfo slot in _slots)
        {
            slot.PlayerRef = null;
        }

        foreach (IPlayerView player in players)
        {
            if (_byNetId.TryGetValue(player.NetId, out SlotInfo? slot))
            {
                slot.PlayerRef = player;
                slot.CharacterId = player.CharacterId;
            }
        }
    }

    public void UpdateCharacterSelection(int slotIndex, string characterId)
    {
        if (_bySlot.TryGetValue(slotIndex, out SlotInfo? slot))
        {
            slot.CharacterId = characterId ?? string.Empty;
        }
    }

    public SlotInfo? BySlot(int slotIndex) => _bySlot.TryGetValue(slotIndex, out SlotInfo? slot) ? slot : null;

    public SlotInfo? ByNetId(ulong netId) => _byNetId.TryGetValue(netId, out SlotInfo? slot) ? slot : null;

    public SlotInfo? ByPlayer(IPlayerView? player) => player == null ? null : ByNetId(player.NetId);

    public bool TryGetSlot(IPlayerView? player, out int slotIndex)
    {
        SlotInfo? info = ByPlayer(player);
        if (info != null)
        {
            slotIndex = info.Index;
            return true;
        }

        slotIndex = -1;
        return false;
    }

    public int ResolveOwnerSlot(ICreatureOwnerView? creature)
    {
        if (creature?.OwnerPlayerNetId is ulong ownerId && _byNetId.TryGetValue(ownerId, out SlotInfo? slot))
        {
            return slot.Index;
        }

        return -1;
    }

    public void Clear()
    {
        _slots.Clear();
        _bySlot.Clear();
        _byNetId.Clear();
    }

    private void AddSlot(SlotInfo info)
    {
        _slots.Add(info);
        _bySlot[info.Index] = info;
        _byNetId[info.NetId] = info;
    }
}
