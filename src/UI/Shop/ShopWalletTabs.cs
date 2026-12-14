using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes.Screens.Shops;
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
    private readonly string[] _lastTexts = new string[SlotTheme.MaxSlots];
    private readonly bool[] _lastCurrent = new bool[SlotTheme.MaxSlots];
    private readonly bool[] _lastVisible = new bool[SlotTheme.MaxSlots];
    private readonly List<Player> _subscribedPlayers = new();
    private NMerchantInventory? _hostInventory;
    private PanelContainer? _panel;
    private HBoxContainer? _row;

    public static void Attach(NMerchantInventory host)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is ShopWalletTabs existing)
        {
            existing._hostInventory = host;
            existing.Refresh();
            return;
        }

        ShopWalletTabs tabs = new() { Name = NodeTag, Layer = 18, _hostInventory = host };
        host.AddChild(tabs);
        tabs.BuildUi();
        tabs.BindHostAndPlayers();
        tabs.Refresh();
    }

    public static void NotifyInventoryOpened(NMerchantInventory host)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is ShopWalletTabs existing)
        {
            existing.Refresh();
        }
    }

    private void BindHostAndPlayers()
    {
        if (_hostInventory != null && GodotObject.IsInstanceValid(_hostInventory))
        {
            _hostInventory.InventoryClosed += OnInventoryClosed;
        }

        RunState? runState = RunManager.Instance?.DebugOnlyGetState();
        if (runState == null)
        {
            return;
        }

        foreach (Player p in runState.Players)
        {
            if (p != null && !_subscribedPlayers.Contains(p))
            {
                p.GoldChanged += Refresh;
                _subscribedPlayers.Add(p);
            }
        }
    }

    private void OnInventoryClosed() => Refresh();

    private void Unsubscribe()
    {
        ControlAuthority.ControlChanged -= OnControlChanged;
        if (_hostInventory != null && GodotObject.IsInstanceValid(_hostInventory))
        {
            _hostInventory.InventoryClosed -= OnInventoryClosed;
        }

        for (int i = 0; i < _subscribedPlayers.Count; i++)
        {
            _subscribedPlayers[i].GoldChanged -= Refresh;
        }

        _subscribedPlayers.Clear();
    }

    private void BuildUi()
    {
        ControlAuthority.ControlChanged += OnControlChanged;
        TreeExited += Unsubscribe;

        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -320f,
            OffsetRight = 320f,
            OffsetTop = 70f,
            OffsetBottom = 118f,
            Visible = false,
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
        _panel.AddThemeStyleboxOverride("panel", bg);
        AddChild(_panel);

        _row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _row.AddThemeConstantOverride("separation", 8);
        _panel.AddChild(_row);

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
        if (!GodotObject.IsInstanceValid(this)
            || _panel == null || !GodotObject.IsInstanceValid(_panel)
            || _row == null || !GodotObject.IsInstanceValid(_row)
            || !SoloSession.IsActive)
        {
            return;
        }

        // 仅在商店货架真正打开时展示钱包切换栏，关掉货架回到商人房间时同步隐藏
        bool shouldShow = _hostInventory != null && GodotObject.IsInstanceValid(_hostInventory) && _hostInventory.IsOpen;
        if (_panel.Visible != shouldShow)
        {
            _panel.Visible = shouldShow;
        }

        if (!shouldShow)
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
                if (_lastVisible[i])
                {
                    tab.Visible = false;
                    _lastVisible[i] = false;
                }

                continue;
            }

            SlotInfo? slot = SoloSession.Slots.BySlot(s);
            if (slot == null)
            {
                if (_lastVisible[i])
                {
                    tab.Visible = false;
                    _lastVisible[i] = false;
                }

                continue;
            }

            Player? p = runState?.GetPlayer(slot.NetId);
            int gold = p?.Gold ?? 0;
            bool isCurrent = s == current;
            string nextText = isCurrent ? $"▶ [{slot.Badge}] {gold}G" : $"[{slot.Badge}] {gold}G";

            if (!_lastVisible[i])
            {
                tab.Visible = true;
                _lastVisible[i] = true;
            }

            if (!string.Equals(_lastTexts[i], nextText, System.StringComparison.Ordinal))
            {
                tab.Text = nextText;
                _lastTexts[i] = nextText;
            }

            if (_lastCurrent[i] != isCurrent || tab.Modulate == Colors.White)
            {
                tab.Modulate = isCurrent ? SlotTheme.FocusGold.ToGodotColor() : slot.Color.ToGodotColor();
                _lastCurrent[i] = isCurrent;
            }
        }
    }
}
