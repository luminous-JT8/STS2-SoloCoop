using System.Collections.Generic;
using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.Screens.Settings;
using SoloCoop.Core;
using SoloCoop.Input;
using SoloCoop.UI.Common;

namespace SoloCoop.UI.Settings;

/// <summary>
/// Tracks settings screen visibility, vanilla/SoloCoop rebind listening state, and text-input focus
/// so global SoloCoop hotkeys never misfire while configuring settings or typing in text fields.
/// </summary>
internal static class SoloSettingsInputState
{
    private static readonly AccessTools.FieldRef<NInputSettingsPanel, NInputSettingsEntry?>? VanillaListeningEntryRef =
        ReflectionCache.GetFieldRef<NInputSettingsPanel, NInputSettingsEntry?>("_listeningEntry");

    private static readonly HashSet<NSettingsScreen> RegisteredScreens = new();
    private static readonly HashSet<NInputSettingsPanel> RegisteredPanels = new();

    public static bool IsSoloListeningForRebind { get; set; }

    public static void RegisterSettingsScreen(NSettingsScreen screen)
    {
        if (screen == null || !GodotObject.IsInstanceValid(screen))
        {
            return;
        }

        RegisteredScreens.Add(screen);
        screen.TreeExited += () => RegisteredScreens.Remove(screen);
    }

    public static void RegisterInputPanel(NInputSettingsPanel panel)
    {
        if (panel == null || !GodotObject.IsInstanceValid(panel))
        {
            return;
        }

        RegisteredPanels.Add(panel);
        panel.TreeExited += () => RegisteredPanels.Remove(panel);
    }

    public static bool IsSettingsOpen()
    {
        RegisteredScreens.RemoveWhere(static s => !GodotObject.IsInstanceValid(s));
        foreach (NSettingsScreen screen in RegisteredScreens)
        {
            if (screen.IsVisibleInTree())
            {
                return true;
            }
        }

        RegisteredPanels.RemoveWhere(static p => !GodotObject.IsInstanceValid(p));
        foreach (NInputSettingsPanel panel in RegisteredPanels)
        {
            if (panel.IsVisibleInTree())
            {
                return true;
            }
        }

        return false;
    }

    public static bool IsAnyRebindListening()
    {
        if (IsSoloListeningForRebind)
        {
            return true;
        }

        if (VanillaListeningEntryRef != null)
        {
            RegisteredPanels.RemoveWhere(static p => !GodotObject.IsInstanceValid(p));
            foreach (NInputSettingsPanel panel in RegisteredPanels)
            {
                if (panel.IsVisibleInTree() && VanillaListeningEntryRef(panel) != null)
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static bool IsTextInputFocused()
    {
        try
        {
            Control? focused = NGame.Instance?.GetViewport()?.GuiGetFocusOwner();
            return focused is LineEdit or TextEdit or CodeEdit;
        }
        catch
        {
            return false;
        }
    }

    public static bool ShouldSuppressGlobalHotkeys()
    {
        return HotkeyGuard.ShouldSuppress(
            IsSettingsOpen(),
            IsAnyRebindListening(),
            IsTextInputFocused());
    }
}

/// <summary>
/// Injected directly into STS2's native NInputSettingsPanel.Content to allow customizing
/// SoloCoop hotkeys (Switch Slot 1..4 and Quick SL) with conflict-swap, persistence, and live UI refresh.
/// </summary>
internal sealed class SoloSettingsInputSection : VBoxContainer
{
    public const string NodeTag = "SoloCoopInputSettingsSection";

    private static readonly (HotkeyBindingAction Action, string Label)[] Entries =
    {
        (HotkeyBindingAction.SwitchSlot1, "SoloCoop: 切换角色 1 (P1)"),
        (HotkeyBindingAction.SwitchSlot2, "SoloCoop: 切换角色 2 (P2)"),
        (HotkeyBindingAction.SwitchSlot3, "SoloCoop: 切换角色 3 (P3)"),
        (HotkeyBindingAction.SwitchSlot4, "SoloCoop: 切换角色 4 (P4)"),
        (HotkeyBindingAction.QuickSaveLoad, "SoloCoop: 快速 SL (重载本层)"),
    };

    private static SoloSettingsInputSection? _activeListeningSection;

    private readonly Dictionary<HotkeyBindingAction, Button> _keyButtons = new();
    private Label? _statusLabel;
    private HotkeyBindingAction? _listeningAction;

    public static bool TryCaptureRebindInput(InputEvent inputEvent)
    {
        SoloSettingsInputSection? section = _activeListeningSection;
        if (section == null || !GodotObject.IsInstanceValid(section))
        {
            _activeListeningSection = null;
            SoloSettingsInputState.IsSoloListeningForRebind = false;
            return false;
        }

        return section.HandleRebindInput(inputEvent);
    }

    public static SoloSettingsInputSection Attach(NInputSettingsPanel panel)
    {
        if (panel.Content.FindChild(NodeTag, recursive: false, owned: false) is SoloSettingsInputSection existing)
        {
            existing.RefreshLabels();
            return existing;
        }

        SoloSettingsInputSection section = new()
        {
            Name = NodeTag,
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        section.AddThemeConstantOverride("separation", 8);
        panel.Content.AddChild(section);
        section.BuildUi();
        section.RefreshLabels();
        return section;
    }

    private void Unsubscribe()
    {
        SoloConfig.BindingsChanged -= RefreshLabels;
        CancelListening();
    }

    private bool HandleRebindInput(InputEvent inputEvent)
    {
        if (!_listeningAction.HasValue)
        {
            return false;
        }

        if (!IsVisibleInTree())
        {
            CancelListening();
            return false;
        }

        if (inputEvent is not InputEventKey keyEvent || !keyEvent.Pressed || keyEvent.Echo)
        {
            return false;
        }

        if (keyEvent.Keycode == Key.Escape)
        {
            CancelListening("已取消改键");
            return true;
        }

        string keyName = HotkeyBindingsConfig.ToCanonicalKeyName(keyEvent.Keycode);
        if (!HotkeyBindingsConfig.TryNormalizeKeyName(keyName, out _))
        {
            SetStatus("请按有效的功能键/字母键（Esc 取消）");
            return true;
        }

        HotkeyBindingAction target = _listeningAction.Value;
        if (SoloConfig.Current.Hotkeys.TryRebind(target, keyName, out HotkeyBindingAction? swappedWith))
        {
            SoloConfig.Save();
            SoloConfig.NotifyBindingsChanged();

            if (swappedWith.HasValue)
            {
                SetStatus($"已绑定 [{keyName}]，并与「{GetActionDisplayName(swappedWith.Value)}」交换按键");
            }
            else
            {
                SetStatus($"已将「{GetActionDisplayName(target)}」绑定为 [{keyName}]");
            }

            SoloLog.Event("hotkey-rebind", $"action={target} key={keyName} swapped={swappedWith?.ToString() ?? "none"}");
        }

        CancelListening(clearStatus: false);
        return true;
    }

    public void ResetDefaultsAndRefresh()
    {
        CancelListening();
        SoloConfig.Current.Hotkeys.ResetDefaults();
        SoloConfig.Save();
        SoloConfig.NotifyBindingsChanged();
        SetStatus("已恢复 SoloCoop 默认快捷键 (Z / X / C / V / F6)");
    }

    private void BuildUi()
    {
        SoloConfig.BindingsChanged += RefreshLabels;
        TreeExited += Unsubscribe;
        VisibilityChanged += () =>
        {
            if (GodotObject.IsInstanceValid(this) && !IsVisibleInTree())
            {
                CancelListening();
            }
        };

        AddChild(new HSeparator());

        HBoxContainer headerRow = new()
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
        };
        headerRow.AddThemeConstantOverride("separation", 12);

        Label header = new()
        {
            Text = "SoloCoop 多角色快捷键",
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            Modulate = SlotTheme.FocusGold.ToGodotColor(),
        };
        header.AddThemeFontSizeOverride("font_size", 22);
        headerRow.AddChild(header);

        Button guideBtn = new()
        {
            Text = "操作指南",
            CustomMinimumSize = new Vector2(100f, 34f),
        };
        guideBtn.Pressed += () => SoloGuideOverlay.Show(this, markSeenOnClose: false);
        headerRow.AddChild(guideBtn);

        Button resetBtn = new()
        {
            Text = "重置默认",
            CustomMinimumSize = new Vector2(110f, 34f),
        };
        resetBtn.Pressed += ResetDefaultsAndRefresh;
        headerRow.AddChild(resetBtn);

        AddChild(headerRow);

        for (int i = 0; i < Entries.Length; i++)
        {
            (HotkeyBindingAction action, string labelText) = Entries[i];

            PanelContainer rowPanel = new()
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            StyleBoxFlat rowBg = new()
            {
                BgColor = new Color(0.10f, 0.12f, 0.18f, 0.65f),
                BorderColor = new Color(0.32f, 0.36f, 0.48f, 0.55f),
                BorderWidthLeft = 1,
                BorderWidthRight = 1,
                BorderWidthTop = 1,
                BorderWidthBottom = 1,
                CornerRadiusTopLeft = 4,
                CornerRadiusTopRight = 4,
                CornerRadiusBottomLeft = 4,
                CornerRadiusBottomRight = 4,
                ContentMarginLeft = 14,
                ContentMarginRight = 14,
                ContentMarginTop = 6,
                ContentMarginBottom = 6,
            };
            rowPanel.AddThemeStyleboxOverride("panel", rowBg);

            HBoxContainer row = new()
            {
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
            };
            row.AddThemeConstantOverride("separation", 12);

            Label actionLabel = new()
            {
                Text = labelText,
                SizeFlagsHorizontal = SizeFlags.ExpandFill,
                VerticalAlignment = VerticalAlignment.Center,
            };
            actionLabel.AddThemeFontSizeOverride("font_size", 18);
            row.AddChild(actionLabel);

            Button bindBtn = new()
            {
                CustomMinimumSize = new Vector2(180f, 36f),
                Alignment = HorizontalAlignment.Center,
            };
            bindBtn.AddThemeFontSizeOverride("font_size", 17);
            HotkeyBindingAction captured = action;
            bindBtn.Pressed += () => BeginListening(captured);
            row.AddChild(bindBtn);

            _keyButtons[action] = bindBtn;
            rowPanel.AddChild(row);
            AddChild(rowPanel);
        }

        _statusLabel = new Label
        {
            Text = "点击右侧按键进行改键；冲突按键将自动交换绑定。",
            Modulate = new Color(0.75f, 0.80f, 0.90f, 0.92f),
        };
        _statusLabel.AddThemeFontSizeOverride("font_size", 14);
        AddChild(_statusLabel);
    }

    private void BeginListening(HotkeyBindingAction action)
    {
        _listeningAction = action;
        _activeListeningSection = this;
        SoloSettingsInputState.IsSoloListeningForRebind = true;
        RefreshLabels();
        SetStatus($"正在监听「{GetActionDisplayName(action)}」的新按键... (按 Esc 取消)");
    }

    private void CancelListening(string? status = null, bool clearStatus = false)
    {
        _listeningAction = null;
        if (ReferenceEquals(_activeListeningSection, this))
        {
            _activeListeningSection = null;
        }

        SoloSettingsInputState.IsSoloListeningForRebind = false;
        RefreshLabels();
        if (status != null)
        {
            SetStatus(status);
        }
        else if (clearStatus)
        {
            SetStatus("点击右侧按键进行改键；冲突按键将自动交换绑定。");
        }
    }

    public void RefreshLabels()
    {
        foreach (KeyValuePair<HotkeyBindingAction, Button> kvp in _keyButtons)
        {
            Button btn = kvp.Value;
            if (!GodotObject.IsInstanceValid(btn))
            {
                continue;
            }

            if (_listeningAction.HasValue && _listeningAction.Value == kvp.Key)
            {
                btn.Text = "请按新按键...";
                btn.Modulate = SlotTheme.FocusGold.ToGodotColor();
            }
            else
            {
                string keyName = SoloConfig.Current.Hotkeys.GetBinding(kvp.Key);
                btn.Text = $"[{keyName}]";
                btn.Modulate = Colors.White;
            }
        }
    }

    private void SetStatus(string text)
    {
        if (_statusLabel != null && GodotObject.IsInstanceValid(_statusLabel))
        {
            _statusLabel.Text = text;
        }
    }

    private static string GetActionDisplayName(HotkeyBindingAction action) => action switch
    {
        HotkeyBindingAction.SwitchSlot1 => "切换角色 1 (P1)",
        HotkeyBindingAction.SwitchSlot2 => "切换角色 2 (P2)",
        HotkeyBindingAction.SwitchSlot3 => "切换角色 3 (P3)",
        HotkeyBindingAction.SwitchSlot4 => "切换角色 4 (P4)",
        HotkeyBindingAction.QuickSaveLoad => "快速 SL",
        _ => action.ToString(),
    };
}
