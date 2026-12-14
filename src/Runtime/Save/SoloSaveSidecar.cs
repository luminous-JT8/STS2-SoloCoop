using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

namespace SoloCoop.Runtime.Save;

internal sealed class SoloSaveSidecarData
{
    public int SchemaVersion { get; set; } = 1;
    public long StartTime { get; set; }
    public SoloMode Mode { get; set; } = SoloMode.Standard;
    public List<ulong> SlotNetIds { get; set; } = new();
}

/// <summary>
/// Non-invasive sidecar persistence for SoloCoop runs (Decision S-07: zero modification to vanilla SerializableRun).
/// Falls back to deterministic pseudo-NetId detection if a sidecar file is missing.
/// </summary>
internal static class SoloSaveSidecar
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    // 记忆上次成功落盘的签名，避免每次进商店/事件/战斗触发 SaveRun 时重复同步写盘
    private static string? _lastWrittenKey;

    public static string GetSidecarPath(long startTime, string? overrideDir = null)
    {
        string root = overrideDir
            ?? Path.Combine(Path.GetDirectoryName(SoloConfig.GetDefaultConfigPath()) ?? ".", "saves");
        return Path.Combine(root, $"run_{startTime}.json");
    }

    public static void Write(long startTime, IReadOnlyList<ulong> slotNetIds, SoloMode mode, string? overrideDir = null)
    {
        string path = GetSidecarPath(startTime, overrideDir);
        string writeKey = $"{path}|{startTime}|{(int)mode}|{string.Join(",", slotNetIds)}";
        if (string.Equals(_lastWrittenKey, writeKey, StringComparison.Ordinal) && File.Exists(path))
        {
            return;
        }

        try
        {
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            SoloSaveSidecarData data = new()
            {
                StartTime = startTime,
                Mode = mode,
                SlotNetIds = new List<ulong>(slotNetIds),
            };
            File.WriteAllText(path, JsonSerializer.Serialize(data, JsonOptions));
            _lastWrittenKey = writeKey;
            SoloLog.Event("save-mark", $"startTime={startTime} slots={slotNetIds.Count} mode={mode}");
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"Failed to write SoloCoop sidecar at {path}: {ex.Message}");
        }
    }

    public static SoloSaveSidecarData? TryRead(long startTime, string? overrideDir = null)
    {
        string path = GetSidecarPath(startTime, overrideDir);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<SoloSaveSidecarData>(File.ReadAllText(path), JsonOptions);
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"Failed to read SoloCoop sidecar at {path}: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Detects whether a loaded run belongs to SoloCoop using sidecar metadata first,
    /// falling back to deterministic pseudo-NetId pattern matching.
    /// </summary>
    public static bool TryResolveSoloCoopSlots(
        long startTime,
        IReadOnlyList<ulong> playerNetIds,
        out List<ulong> orderedSlotNetIds,
        out SoloMode mode,
        string? overrideDir = null)
    {
        SoloSaveSidecarData? sidecar = TryRead(startTime, overrideDir);
        if (sidecar != null
            && sidecar.SlotNetIds.Count >= 2
            && sidecar.SlotNetIds.Count <= 4
            && (playerNetIds.Count == 0 || sidecar.SlotNetIds.Count == playerNetIds.Count))
        {
            orderedSlotNetIds = sidecar.SlotNetIds;
            mode = sidecar.Mode;
            return true;
        }

        bool hasPseudo = false;
        for (int i = 0; i < playerNetIds.Count; i++)
        {
            if (SlotRegistry.TryParsePseudoSlot(playerNetIds[i], out _))
            {
                hasPseudo = true;
                break;
            }
        }

        if (hasPseudo && playerNetIds.Count >= 2 && playerNetIds.Count <= 4)
        {
            orderedSlotNetIds = new List<ulong>(playerNetIds);
            mode = SoloMode.Standard;
            return true;
        }

        orderedSlotNetIds = new List<ulong>();
        mode = SoloMode.Standard;
        return false;
    }
}
