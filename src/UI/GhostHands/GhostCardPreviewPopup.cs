using System;
using Godot;
using SoloCoop.UI.PartyHud;

namespace SoloCoop.UI.GhostHands;

/// <summary>
/// 幽灵手牌即时悬停预览浮窗：鼠标移至队友卡牌芯片时立即显示角色色条、牌名、费用、可打出状态与干净描述。
/// </summary>
internal sealed class GhostCardPreviewPopup
{
    private PanelContainer? _panel;
    private StyleBoxFlat? _style;
    private Label? _headerLabel;
    private Label? _statusLabel;
    private Label? _descLabel;
    private Label? _hintLabel;

    public void AttachTo(Node parent)
    {
        _style = new StyleBoxFlat
        {
            BgColor = new Color(0.05f, 0.06f, 0.10f, 0.94f),
            BorderColor = SlotTheme.FocusGold.ToGodotColor(0.90f),
            BorderWidthLeft = 4,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 7,
            CornerRadiusTopRight = 7,
            CornerRadiusBottomLeft = 7,
            CornerRadiusBottomRight = 7,
            ContentMarginLeft = 10,
            ContentMarginRight = 10,
            ContentMarginTop = 8,
            ContentMarginBottom = 8,
        };

        _panel = new PanelContainer
        {
            Visible = false,
            MouseFilter = Control.MouseFilterEnum.Ignore,
            CustomMinimumSize = new Vector2(280, 0),
        };
        _panel.AddThemeStyleboxOverride("panel", _style);
        parent.AddChild(_panel);

        VBoxContainer vbox = new() { MouseFilter = Control.MouseFilterEnum.Ignore };
        vbox.AddThemeConstantOverride("separation", 4);
        _panel.AddChild(vbox);

        _headerLabel = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _headerLabel.AddThemeFontSizeOverride("font_size", 15);
        vbox.AddChild(_headerLabel);

        _statusLabel = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _statusLabel.AddThemeFontSizeOverride("font_size", 12);
        vbox.AddChild(_statusLabel);

        _descLabel = new Label
        {
            MouseFilter = Control.MouseFilterEnum.Ignore,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            CustomMinimumSize = new Vector2(280, 0),
        };
        _descLabel.AddThemeFontSizeOverride("font_size", 13);
        _descLabel.Modulate = new Color(0.92f, 0.93f, 0.96f, 0.96f);
        vbox.AddChild(_descLabel);

        _hintLabel = new Label { MouseFilter = Control.MouseFilterEnum.Ignore };
        _hintLabel.AddThemeFontSizeOverride("font_size", 11);
        _hintLabel.Modulate = new Color(0.75f, 0.80f, 0.90f, 0.88f);
        vbox.AddChild(_hintLabel);
    }

    public void ShowForChip(Control anchorBar, Button chip, int slotIndex, CardBrief card, bool slotEndedTurn)
    {
        if (_panel == null || !GodotObject.IsInstanceValid(_panel) || _style == null
            || _headerLabel == null || _statusLabel == null || _descLabel == null || _hintLabel == null)
        {
            return;
        }

        Color slotColor = SlotTheme.GetColor(slotIndex).ToGodotColor();
        _style.BorderColor = slotColor;
        _headerLabel.Text = $"[{SlotTheme.GetBadge(slotIndex)}] {card.Title}   费用：{card.CostText}";
        _headerLabel.Modulate = slotColor;

        if (slotEndedTurn)
        {
            _statusLabel.Text = "○ 该角色本回合已结束";
            _statusLabel.Modulate = new Color(0.68f, 0.70f, 0.76f, 0.95f);
        }
        else if (card.Playable)
        {
            _statusLabel.Text = "● 当前可打出";
            _statusLabel.Modulate = new Color(0.45f, 0.92f, 0.56f, 0.98f);
        }
        else
        {
            _statusLabel.Text = "○ 当前不可打出";
            _statusLabel.Modulate = new Color(0.90f, 0.52f, 0.52f, 0.95f);
        }

        _descLabel.Text = string.IsNullOrWhiteSpace(card.Description) ? "（无牌面描述）" : card.Description;
        _hintLabel.Text = card.Playable && !slotEndedTurn
            ? "点击：切换至该角色并直接打出"
            : "点击：仅切换至该角色视角";

        _panel.Visible = true;
        _panel.ResetSize();
        PositionAbove(anchorBar, chip);
        Callable.From(() => PositionAbove(anchorBar, chip)).CallDeferred();
    }

    public void Hide()
    {
        if (_panel != null && GodotObject.IsInstanceValid(_panel))
        {
            _panel.Visible = false;
        }
    }

    private void PositionAbove(Control anchorBar, Button chip)
    {
        if (_panel == null || !GodotObject.IsInstanceValid(_panel) || !_panel.Visible
            || !GodotObject.IsInstanceValid(anchorBar) || !GodotObject.IsInstanceValid(chip))
        {
            return;
        }

        Vector2 size = _panel.Size;
        if (size.X < 280f)
        {
            size.X = 280f;
        }

        Rect2 viewportRect = _panel.GetViewportRect();
        float x = chip.GlobalPosition.X + chip.Size.X * 0.5f - size.X * 0.5f;
        x = Math.Clamp(x, 12f, Math.Max(12f, viewportRect.Size.X - size.X - 12f));
        float y = Math.Max(12f, anchorBar.GlobalPosition.Y - size.Y - 8f);
        _panel.GlobalPosition = new Vector2(x, y);
    }
}
