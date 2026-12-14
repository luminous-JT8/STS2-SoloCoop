using Godot;
using SoloCoop.Core;
using SoloCoop.Runtime.Save;
using SoloCoop.Runtime.Session;

namespace SoloCoop.UI.Common;

/// <summary>
/// Global Quick SL button docked to NTopBar (Layer 19, top-right below top bar) so players can trigger
/// Quick SL with one click in ALL rooms: Ancient/Neow, Events, Shops, Rest Sites, Treasure, Map, and Combat.
/// </summary>
internal sealed class GlobalQuickSlBar : CanvasLayer
{
    private const string NodeTag = "SoloCoopGlobalQuickSlBar";
    private Button? _button;
    private bool? _lastVisible;
    private bool? _lastDisabled;
    private string? _lastKey;

    public static void Attach(Node host)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is GlobalQuickSlBar existing)
        {
            existing.RefreshLabel();
            return;
        }

        GlobalQuickSlBar bar = new() { Name = NodeTag, Layer = 19 };
        host.AddChild(bar);
        bar.BuildUi();
        bar.RefreshLabel();
    }

    private void Unsubscribe()
    {
        SoloConfig.BindingsChanged -= RefreshLabel;
    }

    private void OnRefreshTick()
    {
        if (!GodotObject.IsInstanceValid(this) || _button == null || !GodotObject.IsInstanceValid(_button))
        {
            Unsubscribe();
            return;
        }

        bool visible = SoloSession.IsActive;
        if (_lastVisible != visible)
        {
            _button.Visible = visible;
            _lastVisible = visible;
        }

        bool disabled = QuickSaveLoadController.IsReloading;
        if (_lastDisabled != disabled)
        {
            _button.Disabled = disabled;
            _lastDisabled = disabled;
        }
    }

    private void BuildUi()
    {
        SoloConfig.BindingsChanged += RefreshLabel;
        TreeExited += Unsubscribe;

        Timer refreshTimer = new()
        {
            WaitTime = 0.2,
            OneShot = false,
            Autostart = true,
        };
        refreshTimer.Timeout += OnRefreshTick;
        AddChild(refreshTimer);

        StyleBoxFlat style = new()
        {
            BgColor = new Color(0.12f, 0.14f, 0.20f, 0.84f),
            BorderColor = new Color(0.78f, 0.64f, 0.30f, 0.90f),
            BorderWidthLeft = 2,
            BorderWidthTop = 1,
            BorderWidthRight = 2,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        };

        _button = new Button
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -168f,
            OffsetRight = -14f,
            OffsetTop = 66f,
            OffsetBottom = 98f,
            Alignment = HorizontalAlignment.Center,
            FocusMode = Control.FocusModeEnum.None,
        };
        _button.AddThemeStyleboxOverride("normal", style);
        _button.AddThemeStyleboxOverride("hover", style);
        _button.AddThemeStyleboxOverride("pressed", style);
        _button.AddThemeFontSizeOverride("font_size", 13);
        _button.Pressed += () => QuickSaveLoadController.TriggerQuickSl();
        AddChild(_button);
    }

    private void RefreshLabel()
    {
        if (!GodotObject.IsInstanceValid(this) || _button == null || !GodotObject.IsInstanceValid(_button))
        {
            Unsubscribe();
            return;
        }

        string key = SoloConfig.Current.Hotkeys.QuickSaveLoad;
        if (string.Equals(_lastKey, key, System.StringComparison.Ordinal))
        {
            return;
        }

        _lastKey = key;
        _button.Text = $"↻ 快速SL ({key})";
        _button.TooltipText = $"重新读取本层开始时的 SoloCoop 存档（热键 {key}，先古/事件/商店/篝火/战斗全房间通用）";
    }
}
