using System;
using Godot;
using SoloCoop.Core;
using SoloCoop.Runtime.Lobby;
using SoloCoop.Runtime.Save;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.Settings;

namespace SoloCoop.Input;

internal static class HotkeyGuard
{
    public static bool ShouldSuppress(bool isSettingsOpen, bool isRebindListening, bool isTextInputFocused)
    {
        return isSettingsOpen || isRebindListening || isTextInputFocused;
    }
}

internal enum HotkeyIntent
{
    None = 0,
    SwitchSlot1 = 1,
    SwitchSlot2 = 2,
    SwitchSlot3 = 3,
    SwitchSlot4 = 4,
    SwitchNext = 10,
    SwitchPrev = 11,
    ToggleGhostHands = 20,
    ToggleSquadOverview = 21,
    QuickSaveLoad = 30,
}

internal enum SoloKey
{
    Unknown = 0,
    Tab,
    Digit1,
    Digit2,
    Digit3,
    Digit4,
    Kp1,
    Kp2,
    Kp3,
    Kp4,
    F1,
    F2,
    F3,
    F4,
    F6,
    F8,
    F9,
    Z,
    X,
    C,
    V,
}

/// <summary>
/// Translates keyboard input into SoloCoop intents respecting Mode A (preserve 1-0 for cards)
/// and Mode B (direct 1-4 switching) (PRD §4.2.2).
/// </summary>
internal static class HotkeyRouter
{
    public static event Action<HotkeyIntent>? OverlayToggleRequested;

    public static HotkeyIntent MapKey(SoloKey key, bool altPressed, bool shiftPressed, HotkeyMode mode)
    {
        return MapKey(key, altPressed, shiftPressed, mode, null);
    }

    public static HotkeyIntent MapKey(
        SoloKey key,
        bool altPressed,
        bool shiftPressed,
        HotkeyMode mode,
        HotkeyBindingsConfig? bindings)
    {
        string keyName = ToCanonicalKeyName(key);
        if (string.IsNullOrEmpty(keyName))
        {
            return HotkeyIntent.None;
        }

        return MapKeyName(keyName, altPressed, shiftPressed, mode, bindings);
    }

    public static HotkeyIntent MapKeyName(
        string keyName,
        bool altPressed,
        bool shiftPressed,
        HotkeyMode mode,
        HotkeyBindingsConfig? bindings)
    {
        if (string.IsNullOrWhiteSpace(keyName))
        {
            return HotkeyIntent.None;
        }

        HotkeyBindingsConfig effective = bindings ?? HotkeyBindingsConfig.Defaults;

        if (string.Equals(keyName, effective.QuickSaveLoad, StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.QuickSaveLoad;
        }

        if (string.Equals(keyName, effective.SwitchSlot1, StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.SwitchSlot1;
        }

        if (string.Equals(keyName, effective.SwitchSlot2, StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.SwitchSlot2;
        }

        if (string.Equals(keyName, effective.SwitchSlot3, StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.SwitchSlot3;
        }

        if (string.Equals(keyName, effective.SwitchSlot4, StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.SwitchSlot4;
        }

        if (string.Equals(keyName, "Tab", StringComparison.OrdinalIgnoreCase))
        {
            return shiftPressed ? HotkeyIntent.SwitchPrev : HotkeyIntent.SwitchNext;
        }

        if (string.Equals(keyName, "Kp1", StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.SwitchSlot1;
        }

        if (string.Equals(keyName, "Kp2", StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.SwitchSlot2;
        }

        if (string.Equals(keyName, "Kp3", StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.SwitchSlot3;
        }

        if (string.Equals(keyName, "Kp4", StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.SwitchSlot4;
        }

        if (string.Equals(keyName, "Key1", StringComparison.OrdinalIgnoreCase))
        {
            return (mode == HotkeyMode.DirectDigits || altPressed) ? HotkeyIntent.SwitchSlot1 : HotkeyIntent.None;
        }

        if (string.Equals(keyName, "Key2", StringComparison.OrdinalIgnoreCase))
        {
            return (mode == HotkeyMode.DirectDigits || altPressed) ? HotkeyIntent.SwitchSlot2 : HotkeyIntent.None;
        }

        if (string.Equals(keyName, "Key3", StringComparison.OrdinalIgnoreCase))
        {
            return (mode == HotkeyMode.DirectDigits || altPressed) ? HotkeyIntent.SwitchSlot3 : HotkeyIntent.None;
        }

        if (string.Equals(keyName, "Key4", StringComparison.OrdinalIgnoreCase))
        {
            return (mode == HotkeyMode.DirectDigits || altPressed) ? HotkeyIntent.SwitchSlot4 : HotkeyIntent.None;
        }

        if (string.Equals(keyName, "F8", StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.ToggleGhostHands;
        }

        if (string.Equals(keyName, "F9", StringComparison.OrdinalIgnoreCase))
        {
            return HotkeyIntent.ToggleSquadOverview;
        }

        return HotkeyIntent.None;
    }

    public static bool TryHandleInput(InputEvent inputEvent)
    {
        if (!SoloSession.IsActive || inputEvent is not InputEventKey keyEvent || !keyEvent.Pressed || keyEvent.Echo)
        {
            return false;
        }

        if (SoloSettingsInputState.ShouldSuppressGlobalHotkeys())
        {
            return false;
        }

        string keyName = HotkeyBindingsConfig.ToCanonicalKeyName(keyEvent.Keycode);
        if (string.IsNullOrEmpty(keyName))
        {
            return false;
        }

        HotkeyIntent intent = MapKeyName(
            keyName,
            keyEvent.AltPressed,
            keyEvent.ShiftPressed,
            SoloConfig.Current.HotkeyMode,
            SoloConfig.Current.Hotkeys);
        if (intent == HotkeyIntent.None)
        {
            return false;
        }

        return ExecuteIntent(intent);
    }

    private static bool ExecuteIntent(HotkeyIntent intent)
    {
        // In character select lobby (before run has attached players), route to SoloLobbyCoordinator.
        bool inLobby = SoloLobbyCoordinator.ActiveScreen != null
            && GodotObject.IsInstanceValid(SoloLobbyCoordinator.ActiveScreen)
            && SoloLobbyCoordinator.ActiveScreen.IsVisibleInTree()
            && ControlAuthority.CurrentSlot == null;

        if (inLobby)
        {
            switch (intent)
            {
                case HotkeyIntent.SwitchSlot1:
                case HotkeyIntent.SwitchSlot2:
                case HotkeyIntent.SwitchSlot3:
                case HotkeyIntent.SwitchSlot4:
                    SoloLobbyCoordinator.SetEditingSlot((int)intent);
                    return true;
                case HotkeyIntent.SwitchNext:
                    SoloLobbyCoordinator.CycleEditingSlot(1);
                    return true;
                case HotkeyIntent.SwitchPrev:
                    SoloLobbyCoordinator.CycleEditingSlot(-1);
                    return true;
                default:
                    return false;
            }
        }

        switch (intent)
        {
            case HotkeyIntent.SwitchSlot1:
            case HotkeyIntent.SwitchSlot2:
            case HotkeyIntent.SwitchSlot3:
            case HotkeyIntent.SwitchSlot4:
                ControlAuthority.RequestSwitch((int)intent, SwitchReason.Hotkey);
                return true;

            case HotkeyIntent.SwitchNext:
                ControlAuthority.SwitchRelative(1, SwitchReason.Hotkey);
                return true;

            case HotkeyIntent.SwitchPrev:
                ControlAuthority.SwitchRelative(-1, SwitchReason.Hotkey);
                return true;

            case HotkeyIntent.ToggleGhostHands:
            case HotkeyIntent.ToggleSquadOverview:
                OverlayToggleRequested?.Invoke(intent);
                return true;

            case HotkeyIntent.QuickSaveLoad:
                return QuickSaveLoadController.TriggerQuickSl();

            default:
                return false;
        }
    }

    private static string ToCanonicalKeyName(SoloKey key) => key switch
    {
        SoloKey.Tab => "Tab",
        SoloKey.Digit1 => "Key1",
        SoloKey.Digit2 => "Key2",
        SoloKey.Digit3 => "Key3",
        SoloKey.Digit4 => "Key4",
        SoloKey.Kp1 => "Kp1",
        SoloKey.Kp2 => "Kp2",
        SoloKey.Kp3 => "Kp3",
        SoloKey.Kp4 => "Kp4",
        SoloKey.F1 => "F1",
        SoloKey.F2 => "F2",
        SoloKey.F3 => "F3",
        SoloKey.F4 => "F4",
        SoloKey.F6 => "F6",
        SoloKey.F8 => "F8",
        SoloKey.F9 => "F9",
        SoloKey.Z => "Z",
        SoloKey.X => "X",
        SoloKey.C => "C",
        SoloKey.V => "V",
        _ => string.Empty,
    };
}
