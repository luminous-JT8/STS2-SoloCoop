using System;
using System.Collections.Generic;
using SoloCoop.Runtime.Session;
using SoloCoop.UI;
using Xunit;

namespace SoloCoop.Tests;

public sealed class SlotRegistryTests
{
    private sealed record FakePlayer(ulong NetId, string CharacterId, bool IsAlive = true) : IPlayerView;
    private sealed record FakeCreature(ulong? OwnerPlayerNetId) : ICreatureOwnerView;

    [Fact]
    public void InitializeNew_CreatesDeterministicPseudoIds_AndUniqueSlotsForDuplicateCharacters()
    {
        SlotRegistry registry = new();
        const ulong hostId = 76561198000000001UL;

        registry.InitializeNew(4, hostId);

        Assert.Equal(4, registry.Count);
        Assert.Equal(hostId, registry.BySlot(1)!.NetId);
        Assert.False(registry.BySlot(1)!.IsPseudoPeer);

        for (int s = 2; s <= 4; s++)
        {
            SlotInfo slot = registry.BySlot(s)!;
            Assert.True(slot.IsPseudoPeer);
            Assert.Equal(SlotRegistry.CreatePseudoNetId(s), slot.NetId);
            Assert.True(SlotRegistry.TryParsePseudoSlot(slot.NetId, out int parsed));
            Assert.Equal(s, parsed);
        }

        // Attach 4 duplicate Ironclads: identity must stay strictly distinct by NetId.
        FakePlayer[] players =
        {
            new(hostId, "IRONCLAD"),
            new(SlotRegistry.CreatePseudoNetId(2), "IRONCLAD"),
            new(SlotRegistry.CreatePseudoNetId(3), "IRONCLAD"),
            new(SlotRegistry.CreatePseudoNetId(4), "IRONCLAD"),
        };
        registry.AttachPlayers(players);

        for (int i = 0; i < 4; i++)
        {
            Assert.True(registry.TryGetSlot(players[i], out int slotIdx));
            Assert.Equal(i + 1, slotIdx);
            Assert.Equal(SlotTheme.GetBadge(i + 1), registry.BySlot(slotIdx)!.Badge);
        }
    }

    [Fact]
    public void ResolveOwnerSlot_HandlesPlayerPetAndUnknownCreatures()
    {
        SlotRegistry registry = new();
        registry.InitializeNew(2, 1001UL);
        ulong p2 = SlotRegistry.CreatePseudoNetId(2);

        Assert.Equal(1, registry.ResolveOwnerSlot(new FakeCreature(1001UL)));
        Assert.Equal(2, registry.ResolveOwnerSlot(new FakeCreature(p2)));
        Assert.Equal(-1, registry.ResolveOwnerSlot(new FakeCreature(9999UL)));
        Assert.Equal(-1, registry.ResolveOwnerSlot(new FakeCreature(null)));
        Assert.Equal(-1, registry.ResolveOwnerSlot(null));
    }

    [Fact]
    public void InitializeFromNetIds_PreservesSavedIds_AndRejectsDuplicates()
    {
        SlotRegistry registry = new();
        ulong[] saved = { 42UL, 0x5C00_0000_0000_0002UL, 0x5C00_0000_0000_0003UL };

        registry.InitializeFromNetIds(saved);
        Assert.Equal(3, registry.Count);
        Assert.Equal(42UL, registry.BySlot(1)!.NetId);
        Assert.Equal(saved[2], registry.BySlot(3)!.NetId);

        Assert.Throws<ArgumentException>(() => registry.InitializeFromNetIds(new ulong[] { 42UL, 42UL }));
    }
}
