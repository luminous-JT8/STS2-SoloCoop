using System.Collections.Generic;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Localization;
using MegaCrit.Sts2.Core.Models;
using SoloCoop.Input;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.PartyHud;

namespace SoloCoop.UI.SquadOverview;

/// <summary>
/// Full-screen 2x2 tactical overview board toggled by F9 (PRD §4.2.1 Layer 3, TP-22).
/// Displays each slot's full hand, pile counts, relics, and potions; clicking any playable card
/// closes the panel and triggers GhostCardTakeover directly.
/// </summary>
internal sealed class SquadOverviewPanel : CanvasLayer
{
    private const string NodeTag = "SoloCoopSquadOverview";
    private static SquadOverviewPanel? _activePanel;

    private readonly PartySnapshot _snapshot = new();
    private CombatState? _combatState;
    private Control? _backdrop;
    private GridContainer? _grid;

    public static bool TryHandleEscape(InputEvent inputEvent)
    {
        SquadOverviewPanel? panel = _activePanel;
        if (panel == null || !GodotObject.IsInstanceValid(panel) || panel._backdrop == null || !GodotObject.IsInstanceValid(panel._backdrop))
        {
            _activePanel = null;
            return false;
        }

        if (panel._backdrop.Visible && inputEvent is InputEventKey key && key.Pressed && !key.Echo && key.Keycode == Key.Escape)
        {
            panel.Close();
            return true;
        }

        return false;
    }

    public static void Attach(Node host, CombatState state)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is SquadOverviewPanel existing && GodotObject.IsInstanceValid(existing))
        {
            existing._combatState = state;
            _activePanel = existing;
            return;
        }

        SquadOverviewPanel panel = new() { Name = NodeTag, Layer = 25, _combatState = state };
        host.AddChild(panel);
        panel.BuildUi();
        _activePanel = panel;
    }

    private void Unsubscribe()
    {
        HotkeyRouter.OverlayToggleRequested -= OnToggleRequested;
        if (ReferenceEquals(_activePanel, this))
        {
            _activePanel = null;
        }
    }

    private void BuildUi()
    {
        HotkeyRouter.OverlayToggleRequested += OnToggleRequested;
        TreeExited += Unsubscribe;

        _backdrop = new ColorRect
        {
            AnchorLeft = 0f,
            AnchorTop = 0f,
            AnchorRight = 1f,
            AnchorBottom = 1f,
            Color = new Color(0.03f, 0.04f, 0.07f, 0.84f),
            Visible = false,
        };
        AddChild(_backdrop);

        VBoxContainer outer = new()
        {
            AnchorLeft = 0.06f,
            AnchorTop = 0.06f,
            AnchorRight = 0.94f,
            AnchorBottom = 0.94f,
        };
        outer.AddThemeConstantOverride("separation", 12);
        _backdrop.AddChild(outer);

        HBoxContainer header = new();
        Label title = new()
        {
            Text = "四分战术全景板 (Squad Overview — F9 / Esc 关闭)",
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            Modulate = SlotTheme.FocusGold.ToGodotColor(),
        };
        Button closeBtn = new()
        {
            Text = "关闭 (Esc)",
            CustomMinimumSize = new Vector2(108, 34),
        };
        closeBtn.Pressed += Close;
        header.AddChild(title);
        header.AddChild(closeBtn);
        outer.AddChild(header);

        _grid = new GridContainer
        {
            Columns = 2,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
        };
        _grid.AddThemeConstantOverride("h_separation", 14);
        _grid.AddThemeConstantOverride("v_separation", 14);
        outer.AddChild(_grid);
    }

    private void OnToggleRequested(HotkeyIntent intent)
    {
        if (!GodotObject.IsInstanceValid(this) || _backdrop == null || !GodotObject.IsInstanceValid(_backdrop))
        {
            Unsubscribe();
            return;
        }

        if (intent != HotkeyIntent.ToggleSquadOverview)
        {
            return;
        }

        if (_backdrop.Visible)
        {
            Close();
        }
        else
        {
            Open();
        }
    }

    public void Open()
    {
        if (_backdrop == null || !SoloSession.IsActive)
        {
            return;
        }

        Refresh();
        _backdrop.Visible = true;
    }

    public void Close()
    {
        if (_backdrop != null)
        {
            _backdrop.Visible = false;
        }
    }

    private void Refresh()
    {
        if (_grid == null)
        {
            return;
        }

        foreach (Node child in _grid.GetChildren())
        {
            child.QueueFree();
        }

        _snapshot.Rebuild(_combatState, includeCardDetails: true);

        for (int i = 0; i < _snapshot.ActiveCount; i++)
        {
            SlotSnapshot s = _snapshot.Slots[i];
            RgbColor color = SlotTheme.GetColor(s.Slot);

            PanelContainer card = new()
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            };
            StyleBoxFlat style = new()
            {
                BgColor = color.ToGodotColor(s.IsCurrent ? 0.22f : 0.12f),
                BorderColor = s.IsCurrent ? SlotTheme.FocusGold.ToGodotColor() : color.ToGodotColor(0.85f),
                BorderWidthBottom = 2,
                BorderWidthLeft = 4,
                BorderWidthRight = 2,
                BorderWidthTop = 2,
                CornerRadiusBottomLeft = 8,
                CornerRadiusBottomRight = 8,
                CornerRadiusTopLeft = 8,
                CornerRadiusTopRight = 8,
                ContentMarginLeft = 12,
                ContentMarginRight = 12,
                ContentMarginTop = 10,
                ContentMarginBottom = 10,
            };
            card.AddThemeStyleboxOverride("panel", style);

            VBoxContainer vbox = new();
            vbox.AddThemeConstantOverride("separation", 6);
            card.AddChild(vbox);

            string aliveTag = s.Alive ? (s.IsCurrent ? "▶主控中" : "存活") : "☠已阵亡";
            vbox.AddChild(new Label
            {
                Text = $"[{SlotTheme.GetBadge(s.Slot)}] {s.CharacterId} ({aliveTag})  |  HP {s.Hp}/{s.MaxHp}  🛡{s.Block}  ⚡{s.Energy}/{s.MaxEnergy}",
                Modulate = s.IsCurrent ? SlotTheme.FocusGold.ToGodotColor() : color.ToGodotColor(),
            });

            vbox.AddChild(new Label
            {
                Text = $"牌堆：抽牌 {s.DrawCount}  |  弃牌 {s.DiscardCount}  |  消耗 {s.ExhaustCount}",
                Modulate = new Color(0.85f, 0.87f, 0.92f, 0.9f),
            });

            Player? player = _combatState?.GetPlayer(s.NetId);
            if (player != null)
            {
                vbox.AddChild(new Label
                {
                    Text = BuildInventoryLine(player),
                    AutowrapMode = TextServer.AutowrapMode.WordSmart,
                    Modulate = new Color(0.78f, 0.82f, 0.90f, 0.88f),
                });
            }

            HFlowContainer handFlow = new();
            handFlow.AddThemeConstantOverride("h_separation", 6);
            handFlow.AddThemeConstantOverride("v_separation", 6);
            int capturedSlot = s.Slot;
            bool slotEnded = TurnFlowController.HasEndedTurn(s.Slot);
            for (int c = 0; c < s.HandLength; c++)
            {
                CardBrief brief = s.Hand[c];
                bool canPlayNow = s.Alive && brief.Playable && !slotEnded;
                string statusTip = !s.Alive
                    ? "角色已阵亡"
                    : (canPlayNow ? "当前可打出（点击切换并直接出牌）" : "当前不可打出（点击切换至该角色视角）");
                string descTip = string.IsNullOrWhiteSpace(brief.Description) ? "（无牌面描述）" : brief.Description;

                // CardModel.Title 自身已包含 +/+N 升级后缀，不再追加 "+"
                Button btn = new()
                {
                    Text = $"[{brief.CostText}] {brief.Title}",
                    Disabled = !s.Alive,
                    Modulate = canPlayNow ? Colors.White : new Color(0.65f, 0.67f, 0.74f, 0.78f),
                    TooltipText = $"{brief.Title}   费用：{brief.CostText}\n{statusTip}\n{descTip}",
                    CustomMinimumSize = new Vector2(0, 32),
                };
                CardBrief capturedCard = brief;
                bool capturedAutoPlay = canPlayNow;
                btn.Pressed += () =>
                {
                    Close();
                    GhostCardTakeover.RequestTakeover(capturedSlot, capturedCard.ModelRef, capturedCard.CardId, autoPlayCard: capturedAutoPlay);
                };
                handFlow.AddChild(btn);
            }

            vbox.AddChild(handFlow);
            _grid.AddChild(card);
        }
    }

    private static string BuildInventoryLine(Player player)
    {
        List<string> potions = new();
        foreach (PotionModel p in player.Potions)
        {
            if (p != null)
            {
                potions.Add(FormatLocalizedName(p.Title, p.Id.Entry));
            }
        }

        List<string> relics = new();
        foreach (RelicModel r in player.Relics)
        {
            if (r != null)
            {
                relics.Add(FormatLocalizedName(r.Title, r.Id.Entry));
            }
        }

        string potionStr = potions.Count > 0 ? string.Join(", ", potions) : "无";
        string relicStr = relics.Count > 0 ? $"{relics.Count} 件 ({string.Join(", ", relics.GetRange(0, System.Math.Min(relics.Count, 5)))}{(relics.Count > 5 ? "..." : "")})" : "无";
        return $"药水：{potionStr}  |  遗物：{relicStr}";
    }

    private static string FormatLocalizedName(LocString? loc, string fallback)
    {
        if (loc == null)
        {
            return fallback;
        }

        try
        {
            string formatted = CardTextFormatter.StripBbCode(loc.GetFormattedText());
            return string.IsNullOrWhiteSpace(formatted) ? fallback : formatted;
        }
        catch
        {
            return fallback;
        }
    }
}
