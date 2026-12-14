using System;
using Godot;
using MegaCrit.Sts2.Core.Models;
using SoloCoop.Runtime.Lobby;
using SoloCoop.Runtime.Session;

namespace SoloCoop.UI.Lobby;

/// <summary>
/// Top-docked Squad Dock bar on NCharacterSelectScreen allowing 2P/3P/4P sizing,
/// per-slot focus selection (P1..P4), and randomize squad (PRD §4.1.2).
/// </summary>
internal sealed class SquadDockBar : CanvasLayer
{
    private const string NodeTag = "SoloCoopSquadDock";
    private HBoxContainer? _slotRow;
    private readonly Button[] _sizeButtons = new Button[3];
    private readonly Button[] _slotButtons = new Button[SlotTheme.MaxSlots];
    private readonly StyleBoxFlat[] _slotStyles = new StyleBoxFlat[SlotTheme.MaxSlots];

    public static void Attach(Node host)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is SquadDockBar existing)
        {
            existing.Refresh();
            return;
        }

        SquadDockBar dock = new() { Name = NodeTag, Layer = 20 };
        host.AddChild(dock);
        dock.BuildUi();
        dock.Refresh();
    }

    private void Unsubscribe()
    {
        SoloLobbyCoordinator.LobbyUiChanged -= Refresh;
    }

    private void BuildUi()
    {
        SoloLobbyCoordinator.LobbyUiChanged += Refresh;
        TreeExited += Unsubscribe;

        PanelContainer panel = new()
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -420f,
            OffsetRight = 420f,
            OffsetTop = 14f,
            OffsetBottom = 80f,
        };
        StyleBoxFlat bg = new()
        {
            BgColor = new Color(0.08f, 0.09f, 0.13f, 0.90f),
            BorderColor = new Color(0.35f, 0.40f, 0.55f, 0.85f),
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
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        };
        panel.AddThemeStyleboxOverride("panel", bg);
        AddChild(panel);

        HBoxContainer root = new() { Alignment = BoxContainer.AlignmentMode.Center };
        root.AddThemeConstantOverride("separation", 10);
        panel.AddChild(root);

        for (int i = 0; i < 3; i++)
        {
            int count = i + 2;
            Button btn = new()
            {
                Text = $"{count}P",
                CustomMinimumSize = new Vector2(44, 38),
            };
            btn.Pressed += () => SoloLobbyCoordinator.ChangeSquadSize(count);
            _sizeButtons[i] = btn;
            root.AddChild(btn);
        }

        _slotRow = new HBoxContainer();
        _slotRow.AddThemeConstantOverride("separation", 8);
        root.AddChild(_slotRow);

        for (int i = 0; i < SlotTheme.MaxSlots; i++)
        {
            int capturedSlot = i + 1;
            StyleBoxFlat style = new()
            {
                CornerRadiusBottomLeft = 6,
                CornerRadiusBottomRight = 6,
                CornerRadiusTopLeft = 6,
                CornerRadiusTopRight = 6,
            };
            Button card = new()
            {
                CustomMinimumSize = new Vector2(138, 42),
                Visible = false,
            };
            card.AddThemeStyleboxOverride("normal", style);
            card.AddThemeStyleboxOverride("hover", style);
            card.Pressed += () => SoloLobbyCoordinator.SetEditingSlot(capturedSlot);
            _slotStyles[i] = style;
            _slotButtons[i] = card;
            _slotRow.AddChild(card);
        }

        Button randBtn = new()
        {
            Text = "随机小队",
            CustomMinimumSize = new Vector2(84, 38),
        };
        randBtn.Pressed += SoloLobbyCoordinator.RandomizeAllSlots;
        root.AddChild(randBtn);
    }

    public void Refresh()
    {
        if (_slotRow == null || !SoloSession.IsActive)
        {
            return;
        }

        for (int i = 0; i < 3; i++)
        {
            int count = i + 2;
            _sizeButtons[i].Modulate = count == SoloSession.PlayerCount
                ? SlotTheme.FocusGold.ToGodotColor()
                : Colors.White;
        }

        for (int i = 0; i < SlotTheme.MaxSlots; i++)
        {
            Button card = _slotButtons[i];
            int s = i + 1;
            if (s > SoloSession.PlayerCount)
            {
                card.Visible = false;
                continue;
            }

            SlotInfo? slot = SoloSession.Slots.BySlot(s);
            if (slot == null)
            {
                card.Visible = false;
                continue;
            }

            bool isEditing = s == SoloLobbyCoordinator.EditingSlot;
            string charLabel = ResolveLocalizedCharacterLabel(slot.CharacterId);
            card.Visible = true;
            card.Text = isEditing ? $"▶ [{slot.Badge}] {charLabel}" : $"[{slot.Badge}] {charLabel}";

            StyleBoxFlat style = _slotStyles[i];
            style.BgColor = slot.Color.ToGodotColor(isEditing ? 0.35f : 0.16f);
            style.BorderColor = isEditing ? SlotTheme.FocusGold.ToGodotColor() : slot.Color.ToGodotColor(0.9f);
            int bw = isEditing ? 3 : 2;
            style.BorderWidthBottom = bw;
            style.BorderWidthLeft = bw;
            style.BorderWidthRight = bw;
            style.BorderWidthTop = bw;
        }
    }

    private static string ResolveLocalizedCharacterLabel(string? characterId)
    {
        if (string.IsNullOrWhiteSpace(characterId))
        {
            return "未选";
        }

        try
        {
            foreach (CharacterModel model in ModelDb.AllCharacters)
            {
                if (string.Equals(model.Id.Entry, characterId, StringComparison.OrdinalIgnoreCase) && model.Title != null)
                {
                    string title = model.Title.GetFormattedText();
                    if (!string.IsNullOrWhiteSpace(title))
                    {
                        return title;
                    }
                }
            }
        }
        catch
        {
            // 本地化未就绪时回退原始 ID
        }

        return characterId;
    }
}
