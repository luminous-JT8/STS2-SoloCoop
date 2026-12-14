using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SoloCoop.Core;

internal enum HotkeyMode
{
    /// <summary>
    /// Mode A (Recommended): F1-F4 / Alt+1-4 / Numpad 1-4 switch slots; keeps 1-0 for card hotkeys.
    /// </summary>
    PreserveCardDigits = 0,

    /// <summary>
    /// Mode B (Mouse-focused): Main keyboard 1-4 switch slots directly.
    /// </summary>
    DirectDigits = 1,
}

internal enum HotkeyBindingAction
{
    SwitchSlot1 = 1,
    SwitchSlot2 = 2,
    SwitchSlot3 = 3,
    SwitchSlot4 = 4,
    QuickSaveLoad = 30,
}

internal sealed class HotkeyBindingsConfig
{
    public const string DefaultSwitchSlot1 = "Z";
    public const string DefaultSwitchSlot2 = "X";
    public const string DefaultSwitchSlot3 = "C";
    public const string DefaultSwitchSlot4 = "V";
    public const string DefaultQuickSaveLoad = "F6";

    private static readonly HotkeyBindingAction[] AllActions =
    {
        HotkeyBindingAction.SwitchSlot1,
        HotkeyBindingAction.SwitchSlot2,
        HotkeyBindingAction.SwitchSlot3,
        HotkeyBindingAction.SwitchSlot4,
        HotkeyBindingAction.QuickSaveLoad,
    };

    public static HotkeyBindingsConfig Defaults { get; } = new();

    public string SwitchSlot1 { get; set; } = DefaultSwitchSlot1;
    public string SwitchSlot2 { get; set; } = DefaultSwitchSlot2;
    public string SwitchSlot3 { get; set; } = DefaultSwitchSlot3;
    public string SwitchSlot4 { get; set; } = DefaultSwitchSlot4;
    public string QuickSaveLoad { get; set; } = DefaultQuickSaveLoad;

    public string GetBinding(HotkeyBindingAction action) => action switch
    {
        HotkeyBindingAction.SwitchSlot1 => SwitchSlot1,
        HotkeyBindingAction.SwitchSlot2 => SwitchSlot2,
        HotkeyBindingAction.SwitchSlot3 => SwitchSlot3,
        HotkeyBindingAction.SwitchSlot4 => SwitchSlot4,
        HotkeyBindingAction.QuickSaveLoad => QuickSaveLoad,
        _ => string.Empty,
    };

    public void SetBinding(HotkeyBindingAction action, string keyName)
    {
        switch (action)
        {
            case HotkeyBindingAction.SwitchSlot1:
                SwitchSlot1 = keyName;
                break;
            case HotkeyBindingAction.SwitchSlot2:
                SwitchSlot2 = keyName;
                break;
            case HotkeyBindingAction.SwitchSlot3:
                SwitchSlot3 = keyName;
                break;
            case HotkeyBindingAction.SwitchSlot4:
                SwitchSlot4 = keyName;
                break;
            case HotkeyBindingAction.QuickSaveLoad:
                QuickSaveLoad = keyName;
                break;
        }
    }

    public bool TryRebind(HotkeyBindingAction target, string rawKeyName, out HotkeyBindingAction? swappedWith)
    {
        swappedWith = null;
        if (!TryNormalizeKeyName(rawKeyName, out string normalized))
        {
            return false;
        }

        string previousKey = GetBinding(target);
        if (string.Equals(previousKey, normalized, StringComparison.OrdinalIgnoreCase))
        {
            SetBinding(target, normalized);
            return true;
        }

        foreach (HotkeyBindingAction other in AllActions)
        {
            if (other == target)
            {
                continue;
            }

            if (string.Equals(GetBinding(other), normalized, StringComparison.OrdinalIgnoreCase))
            {
                SetBinding(other, previousKey);
                swappedWith = other;
                break;
            }
        }

        SetBinding(target, normalized);
        return true;
    }

    public void ResetDefaults()
    {
        SwitchSlot1 = DefaultSwitchSlot1;
        SwitchSlot2 = DefaultSwitchSlot2;
        SwitchSlot3 = DefaultSwitchSlot3;
        SwitchSlot4 = DefaultSwitchSlot4;
        QuickSaveLoad = DefaultQuickSaveLoad;
    }

    public void Normalize()
    {
        SwitchSlot1 = TryNormalizeKeyName(SwitchSlot1, out string s1) ? s1 : DefaultSwitchSlot1;
        SwitchSlot2 = TryNormalizeKeyName(SwitchSlot2, out string s2) ? s2 : DefaultSwitchSlot2;
        SwitchSlot3 = TryNormalizeKeyName(SwitchSlot3, out string s3) ? s3 : DefaultSwitchSlot3;
        SwitchSlot4 = TryNormalizeKeyName(SwitchSlot4, out string s4) ? s4 : DefaultSwitchSlot4;
        QuickSaveLoad = TryNormalizeKeyName(QuickSaveLoad, out string qsl) ? qsl : DefaultQuickSaveLoad;
    }

    public static bool TryNormalizeKeyName(string? rawKeyName, out string normalized)
    {
        normalized = string.Empty;
        if (string.IsNullOrWhiteSpace(rawKeyName))
        {
            return false;
        }

        string trimmed = rawKeyName.Trim();
        if (trimmed.Equals("None", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Unknown", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Escape", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Shift", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Ctrl", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Alt", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Meta", StringComparison.OrdinalIgnoreCase)
            || trimmed.Equals("Capslock", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        normalized = trimmed;
        return true;
    }

    public static string ToCanonicalKeyName(Godot.Key key)
    {
        if (key == Godot.Key.None || key == Godot.Key.Unknown)
        {
            return string.Empty;
        }

        return key.ToString();
    }
}

internal sealed class UiConfig
{
    /// <summary>
    /// 默认关闭右上角自制战术卡片条，优先采用已完整扶正的原版左侧多人队友状态栏（NMultiplayerPlayerStateContainer）。
    /// </summary>
    public bool ShowPartyHud { get; set; } = false;
    public bool ShowGhostHands { get; set; } = false;
    public float PartyHudScale { get; set; } = 1.0f;
    public float GhostHandsOffsetX { get; set; } = 0f;
    public float GhostHandsOffsetY { get; set; } = 0f;
}

internal sealed class SoloConfigData
{
    public const int CurrentSchemaVersion = 3;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;
    public int DesiredPlayerCount { get; set; } = 2;
    public HotkeyMode HotkeyMode { get; set; } = HotkeyMode.PreserveCardDigits;
    public bool SharedEventAutoFollow { get; set; } = true;
    public bool AutoEndEmptyTurn { get; set; } = false;
    public bool EnableTraceLogging { get; set; } = false;
    public bool HasSeenGuide { get; set; } = false;
    public HotkeyBindingsConfig Hotkeys { get; set; } = new();
    public UiConfig Ui { get; set; } = new();
    public Dictionary<string, bool> Toggles { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public bool IsPatchEnabled(string patchKey)
    {
        if (string.IsNullOrWhiteSpace(patchKey))
        {
            return false;
        }

        return !Toggles.TryGetValue(patchKey, out bool enabled) || enabled;
    }

    public void ClampAndMigrate()
    {
        Hotkeys ??= new HotkeyBindingsConfig();

        if (SchemaVersion < 2)
        {
            // Migrate legacy F1-F4 defaults (F2 conflicted with vanilla Feedback) to Z/X/C/V.
            if (string.Equals(Hotkeys.SwitchSlot1, "F1", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Hotkeys.SwitchSlot2, "F2", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Hotkeys.SwitchSlot3, "F3", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Hotkeys.SwitchSlot4, "F4", StringComparison.OrdinalIgnoreCase))
            {
                Hotkeys.SwitchSlot1 = HotkeyBindingsConfig.DefaultSwitchSlot1;
                Hotkeys.SwitchSlot2 = HotkeyBindingsConfig.DefaultSwitchSlot2;
                Hotkeys.SwitchSlot3 = HotkeyBindingsConfig.DefaultSwitchSlot3;
                Hotkeys.SwitchSlot4 = HotkeyBindingsConfig.DefaultSwitchSlot4;
            }
        }

        Ui ??= new UiConfig();
        if (SchemaVersion < 3)
        {
            // v3 起原版左侧多人队友栏已具备实时战斗数值与左键切视角能力，自动收起冗余右上角自制 HUD
            Ui.ShowPartyHud = false;
        }

        if (SchemaVersion < CurrentSchemaVersion)
        {
            SchemaVersion = CurrentSchemaVersion;
        }

        if (DesiredPlayerCount < 2)
        {
            DesiredPlayerCount = 2;
        }
        else if (DesiredPlayerCount > 4)
        {
            DesiredPlayerCount = 4;
        }

        Hotkeys.Normalize();

        if (Ui.PartyHudScale < 0.5f || Ui.PartyHudScale > 2.0f)
        {
            Ui.PartyHudScale = 1.0f;
        }

        Toggles ??= new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>
/// Persists SoloCoop configuration to user://SoloCoop/config.json (or a custom path in tests).
/// </summary>
internal static class SoloConfig
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    public static SoloConfigData Current { get; private set; } = new();

    public static event Action? BindingsChanged;

    public static void NotifyBindingsChanged()
    {
        BindingsChanged?.Invoke();
    }

    public static string GetDefaultConfigPath()
    {
        string baseDir = TryGetGodotUserDataDir()
            ?? Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "SlayTheSpire2");
        return Path.Combine(baseDir, "SoloCoop", "config.json");
    }

    public static SoloConfigData Load(string? overridePath = null)
    {
        string path = overridePath ?? GetDefaultConfigPath();
        try
        {
            if (File.Exists(path))
            {
                string json = File.ReadAllText(path);
                SoloConfigData? parsed = JsonSerializer.Deserialize<SoloConfigData>(json, JsonOptions);
                if (parsed != null)
                {
                    parsed.ClampAndMigrate();
                    Current = parsed;
                    return Current;
                }
            }
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"Failed to read config at {path}, falling back to defaults: {ex.Message}");
        }

        Current = new SoloConfigData();
        Current.ClampAndMigrate();
        return Current;
    }

    public static void Save(string? overridePath = null)
    {
        string path = overridePath ?? GetDefaultConfigPath();
        try
        {
            Current.ClampAndMigrate();
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            string json = JsonSerializer.Serialize(Current, JsonOptions);
            File.WriteAllText(path, json);
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"Failed to save config at {path}: {ex.Message}");
        }
    }

    private static string? TryGetGodotUserDataDir()
    {
        try
        {
            string dir = Godot.OS.GetUserDataDir();
            return string.IsNullOrWhiteSpace(dir) ? null : dir;
        }
        catch
        {
            return null;
        }
    }
}
