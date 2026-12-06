using System;

namespace SoloCoop.UI;

internal readonly record struct RgbColor(byte R, byte G, byte B, string Hex)
{
    public float RFloat => R / 255f;
    public float GFloat => G / 255f;
    public float BFloat => B / 255f;
}

/// <summary>
/// Canonical four-slot color identity system (PRD §3 & Design Doc §2.3.2).
/// Pure data without direct Godot native calls so unit tests run out-of-process.
/// </summary>
internal static class SlotTheme
{
    public const int MaxSlots = 4;

    public static readonly RgbColor FocusGold = new(0xFA, 0xCC, 0x15, "#FACC15");

    private static readonly RgbColor[] SlotColors =
    {
        new(0x3B, 0x82, 0xF6, "#3B82F6"), // P1: Azure Blue
        new(0x10, 0xB9, 0x81, "#10B981"), // P2: Emerald Green
        new(0xF5, 0x9E, 0x0B, "#F59E0B"), // P3: Amber Orange
        new(0xA8, 0x55, 0xF7, "#A855F7"), // P4: Violet Purple
    };

    public static RgbColor GetColor(int slotIndex)
    {
        if (slotIndex < 1 || slotIndex > MaxSlots)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), slotIndex, "Slot index must be in 1..4.");
        }

        return SlotColors[slotIndex - 1];
    }

    public static string GetBadge(int slotIndex)
    {
        if (slotIndex < 1 || slotIndex > MaxSlots)
        {
            throw new ArgumentOutOfRangeException(nameof(slotIndex), slotIndex, "Slot index must be in 1..4.");
        }

        return $"P{slotIndex}";
    }

    public static string FormatDisplayName(int slotIndex, string? characterName)
    {
        string badge = GetBadge(slotIndex);
        return string.IsNullOrWhiteSpace(characterName) ? badge : $"{badge} · {characterName}";
    }
}
