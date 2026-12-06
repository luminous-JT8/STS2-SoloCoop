using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Runtime.Session;

namespace SoloCoop.UI.Shop;

/// <summary>
/// Top-docked wallet tab bar inside the Shop showing P1(185G) | P2(92G) | ...
/// Clicking any tab switches the active shopper immediately (PRD §4.4, TP-20).
/// </summary>
internal sealed class ShopWalletTabs : CanvasLayer
{
    private const string NodeTag = "SoloCoopShopWalletTabs";
    private readonly Button[] _tabs = new Button[SlotTheme.MaxSlots];
    private HBoxContainer? _row;

    public static void Attach(Node host)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is ShopWalletTabs existing)
        {
            existing.Refresh();
            return;
        }

        ShopWalletTabs tabs = new() { Name = NodeTag, Layer = 18 };
        host.AddChild(tabs);
        tabs.BuildUi();
        tabs.Refresh();
    }

    private void Unsubscribe()
    {
        ControlAuthority.ControlChanged -= OnControlChanged;
    }

    private void BuildUi()
    {
        ControlAuthority.ControlChanged += OnControlChanged;
        TreeExited += Unsubscribe;

        PanelContainer panel = new()
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -320f,
            OffsetRight = 320f,
            OffsetTop = 70f,
            OffsetBottom = 118f,
        };
        StyleBoxFlat bg = new()
        {
            BgColor = new Color(0.08f, 0.09f, 0.14f, 0.90f),
            BorderColor = SlotTheme.FocusGold.ToGodotColor(0.85f),
            BorderWidthBottom = 2,
            BorderWidthLeft = 2,
            BorderWidthRight = 2,
            BorderWidthTop = 2,
            CornerRadiusBottomLeft = 8,
            CornerRadiusBottomRight = 8,
            CornerRadiusTopLeft = 8,
            CornerRadiusTopRight = 8,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 5,
            ContentMarginBottom = 5,
        };
        panel.AddThemeStyleboxOverride("panel", bg);
        AddChild(panel);

        _row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _row.AddThemeConstantOverride("separation", 8);
        panel.AddChild(_row);

        for (int i = 0; i < SlotTheme.MaxSlots; i++)
        {
            int captured = i + 1;
            Button tab = new()
            {
                CustomMinimumSize = new Vector2(126, 34),
                Visible = false,
            };
            tab.Pressed += () => ControlAuthority.RequestSwitch(captured, SwitchReason.ShopTab);
            _tabs[i] = tab;
            _row.AddChild(tab);
        }
    }

    private void OnControlChanged(SlotInfo? prev, SlotInfo next, SwitchReason reason)
    {
        if (!GodotObject.IsInstanceValid(this) || _row == null || !GodotObject.IsInstanceValid(_row))
        {
            Unsubscribe();
            return;
        }

        Refresh();
    }

    public void Refresh()
    {
        if (!GodotObject.IsInstanceValid(this) || _row == null || !GodotObject.IsInstanceValid(_row) || !SoloSession.IsActive)
        {
            return;
        }

        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        int current = ControlAuthority.CurrentSlot?.Index ?? 1;

        for (int i = 0; i < SlotTheme.MaxSlots; i++)
        {
            Button tab = _tabs[i];
            if (tab == null || !GodotObject.IsInstanceValid(tab))
            {
                continue;
            }

            int s = i + 1;
            if (s > SoloSession.PlayerCount)
            {
                tab.Visible = false;
                continue;
            }

            SlotInfo? slot = SoloSession.Slots.BySlot(s);
            if (slot == null)
            {
                tab.Visible = false;
                continue;
            }

            Player? p = runState?.GetPlayer(slot.NetId);
            int gold = p?.Gold ?? 0;
            bool isCurrent = s == current;

            tab.Visible = true;
            tab.Text = isCurrent ? $"▶ [{slot.Badge}] {gold}G" : $"[{slot.Badge}] {gold}G";
            tab.Modulate = isCurrent ? SlotTheme.FocusGold.ToGodotColor() : slot.Color.ToGodotColor();
        }
    }
}
