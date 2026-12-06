using Godot;
using SoloCoop.Core;

namespace SoloCoop.UI.Common;

/// <summary>
/// First-time onboarding guide modal explaining SoloCoop mechanics and hotkeys.
/// Shown automatically the first time the user enters SoloCoop mode (persisted via SoloConfig.HasSeenGuide),
/// and re-openable anytime from Settings -> Input.
/// </summary>
internal sealed class SoloGuideOverlay : CanvasLayer
{
    private const string NodeTag = "SoloCoopGuideOverlay";
    private static SoloGuideOverlay? _activeOverlay;
    private bool _markSeenOnClose;

    public static bool TryHandleInput(InputEvent inputEvent)
    {
        SoloGuideOverlay? active = _activeOverlay;
        if (active == null || !GodotObject.IsInstanceValid(active) || !active.Visible)
        {
            _activeOverlay = null;
            return false;
        }

        if (inputEvent is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            active.Close();
            return true;
        }

        return false;
    }

    public static void ShowIfFirstTime(Node host)
    {
        if (SoloConfig.Current.HasSeenGuide)
        {
            return;
        }

        Show(host, markSeenOnClose: true);
    }

    public static void Show(Node host, bool markSeenOnClose)
    {
        if (host == null || !GodotObject.IsInstanceValid(host))
        {
            return;
        }

        if (host.FindChild(NodeTag, recursive: false, owned: false) is SoloGuideOverlay existing && GodotObject.IsInstanceValid(existing))
        {
            existing.Visible = true;
            return;
        }

        SoloGuideOverlay overlay = new()
        {
            Name = NodeTag,
            Layer = 45,
            _markSeenOnClose = markSeenOnClose,
        };
        host.AddChild(overlay);
        overlay.BuildUi();
        _activeOverlay = overlay;
    }

    private void BuildUi()
    {
        TreeExited += () =>
        {
            if (ReferenceEquals(_activeOverlay, this))
            {
                _activeOverlay = null;
            }
        };
        ColorRect backdrop = new()
        {
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0.02f, 0.03f, 0.06f, 0.78f),
            MouseFilter = Control.MouseFilterEnum.Stop,
        };
        AddChild(backdrop);

        CenterContainer center = new()
        {
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
        };
        backdrop.AddChild(center);

        PanelContainer panel = new()
        {
            CustomMinimumSize = new Vector2(760f, 0f),
        };
        StyleBoxFlat bg = new()
        {
            BgColor = new Color(0.09f, 0.11f, 0.16f, 0.97f),
            BorderColor = SlotTheme.FocusGold.ToGodotColor(0.92f),
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 10,
            CornerRadiusTopRight = 10,
            CornerRadiusBottomLeft = 10,
            CornerRadiusBottomRight = 10,
            ContentMarginLeft = 28,
            ContentMarginRight = 28,
            ContentMarginTop = 22,
            ContentMarginBottom = 22,
        };
        panel.AddThemeStyleboxOverride("panel", bg);
        center.AddChild(panel);

        VBoxContainer vbox = new();
        vbox.AddThemeConstantOverride("separation", 14);
        panel.AddChild(vbox);

        Label title = new()
        {
            Text = "欢迎使用 SoloCoop 单人多角色模式",
            HorizontalAlignment = HorizontalAlignment.Center,
            Modulate = SlotTheme.FocusGold.ToGodotColor(),
        };
        title.AddThemeFontSizeOverride("font_size", 26);
        vbox.AddChild(title);

        vbox.AddChild(new HSeparator());

        HotkeyBindingsConfig hk = SoloConfig.Current.Hotkeys;
        RichTextLabel body = new()
        {
            BbcodeEnabled = true,
            FitContent = true,
            ScrollActive = false,
            CustomMinimumSize = new Vector2(700f, 340f),
            Text =
                "[color=#FBBF24][b]一、核心玩法[/b][/color]\n" +
                "• 在选人界面顶部切换 [b]2P / 3P / 4P[/b]，分别点击槽位为每位角色挑选职业后准备开局。\n" +
                "• 每位角色拥有独立的 [b]手牌、能量、生命、金币、遗物、药水、先古选项与战后奖励[/b]。\n" +
                "• 战斗中每位角色独立操作并点击 [b]结束回合[/b]，全部存活角色结束后自动进入敌人回合。\n\n" +
                "[color=#FBBF24][b]二、默认快捷键（可在「设置 → 输入」底部自定义改键）[/b][/color]\n" +
                $"• [b][{hk.SwitchSlot1}] / [{hk.SwitchSlot2}] / [{hk.SwitchSlot3}] / [{hk.SwitchSlot4}][/b]：快速切换至 P1 / P2 / P3 / P4 视角（也支持 [b]Tab / Shift+Tab[/b]、小键盘 1–4 或直接点击右侧小队面板）。\n" +
                $"• [b][{hk.QuickSaveLoad}][/b] 或右上角 [b]↻ 快速SL[/b]：重新读取本层开始时的存档（先古、事件、商店、篝火、战斗全房间通用）。\n" +
                "• [b][F8][/b]：开关队友幽灵手牌条（点击队友可打出的牌可一键接管出牌）。\n" +
                "• [b][F9][/b]：开关四分战术全景板，一览全队手牌/牌堆/遗物/药水。\n\n" +
                "[color=#FBBF24][b]三、非战斗房间提示[/b][/color]\n" +
                "• [b]先古 / 事件 / 篝火 / 宝箱[/b]：顶部进度条会引导依次为每位角色做决策，也可手动切人。\n" +
                "• [b]商店[/b]：点击顶部角色钱包标签或按切人键，可随时切换当前购物角色与货架。\n" +
                "• [b]战后奖励[/b]：按角色顺序依次结算；在奖励界面可自由切人查看队友卡组与遗物。",
        };
        body.AddThemeFontSizeOverride("normal_font_size", 17);
        body.AddThemeFontSizeOverride("bold_font_size", 17);
        vbox.AddChild(body);

        HBoxContainer footer = new()
        {
            Alignment = BoxContainer.AlignmentMode.Center,
        };
        Button confirmBtn = new()
        {
            Text = _markSeenOnClose ? "我知道了（不再弹出）" : "关闭指南",
            CustomMinimumSize = new Vector2(220f, 42f),
            Modulate = SlotTheme.FocusGold.ToGodotColor(),
        };
        confirmBtn.AddThemeFontSizeOverride("font_size", 18);
        confirmBtn.Pressed += Close;
        footer.AddChild(confirmBtn);
        vbox.AddChild(footer);
    }

    private void Close()
    {
        if (_markSeenOnClose && !SoloConfig.Current.HasSeenGuide)
        {
            SoloConfig.Current.HasSeenGuide = true;
            SoloConfig.Save();
        }

        if (ReferenceEquals(_activeOverlay, this))
        {
            _activeOverlay = null;
        }

        if (GodotObject.IsInstanceValid(this))
        {
            QueueFree();
        }
    }
}
