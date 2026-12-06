using System;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using SoloCoop.Core;
using SoloCoop.Input;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.PartyHud;

namespace SoloCoop.UI.GhostHands;

/// <summary>
/// Read-only compact teammate hand strip above the active hand (F8 toggle, PRD §4.2.1 Layer 3).
/// Renders directly from pooled PartySnapshot CardBrief records — zero Broken Card risk, zero per-frame GC.
/// </summary>
internal sealed class GhostHandsOverlay : CanvasLayer
{
    private const string NodeTag = "SoloCoopGhostHands";
    private const double RefreshIntervalSec = 0.15;

    private readonly PartySnapshot _snapshot = new();
    private HBoxContainer? _groupsRow;
    private PanelContainer? _panel;
    private CombatState? _combatState;

    public static void Attach(Node host, CombatState state)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is GhostHandsOverlay existing && GodotObject.IsInstanceValid(existing))
        {
            existing._combatState = state;
            existing.RefreshNow();
            return;
        }

        GhostHandsOverlay overlay = new() { Name = NodeTag, Layer = 14, _combatState = state };
        host.AddChild(overlay);
        overlay.BuildUi();
        overlay.RefreshNow();
    }

    private void Unsubscribe()
    {
        ControlAuthority.ControlChanged -= OnControlChanged;
        HotkeyRouter.OverlayToggleRequested -= OnToggleRequested;
        CombatManager.Instance.TurnStarted -= OnTurnStarted;
    }

    private void OnRefreshTick()
    {
        if (!GodotObject.IsInstanceValid(this) || _panel == null || !GodotObject.IsInstanceValid(_panel))
        {
            Unsubscribe();
            return;
        }

        if (!SoloSession.IsActive)
        {
            _panel.Visible = false;
            return;
        }

        bool shouldShow = SoloConfig.Current.Ui.ShowGhostHands;
        _panel.Visible = shouldShow;
        if (shouldShow)
        {
            RefreshNow();
        }
    }

    private void OnTurnStarted(CombatState state)
    {
        if (!GodotObject.IsInstanceValid(this))
        {
            Unsubscribe();
            return;
        }

        _combatState = state;
        Callable.From(RefreshNow).CallDeferred();
    }

    private void BuildUi()
    {
        ControlAuthority.ControlChanged += OnControlChanged;
        HotkeyRouter.OverlayToggleRequested += OnToggleRequested;
        CombatManager.Instance.TurnStarted += OnTurnStarted;
        TreeExited += Unsubscribe;

        Timer refreshTimer = new()
        {
            WaitTime = RefreshIntervalSec,
            OneShot = false,
            Autostart = true,
        };
        refreshTimer.Timeout += OnRefreshTick;
        AddChild(refreshTimer);

        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 1f,
            AnchorBottom = 1f,
            OffsetLeft = -520f + SoloConfig.Current.Ui.GhostHandsOffsetX,
            OffsetRight = 520f + SoloConfig.Current.Ui.GhostHandsOffsetX,
            OffsetTop = -290f + SoloConfig.Current.Ui.GhostHandsOffsetY,
            OffsetBottom = -232f + SoloConfig.Current.Ui.GhostHandsOffsetY,
            Visible = SoloConfig.Current.Ui.ShowGhostHands,
        };
        StyleBoxFlat bg = new()
        {
            BgColor = new Color(0.06f, 0.07f, 0.10f, 0.76f),
            BorderColor = new Color(0.30f, 0.35f, 0.48f, 0.70f),
            BorderWidthBottom = 1,
            BorderWidthLeft = 1,
            BorderWidthRight = 1,
            BorderWidthTop = 1,
            CornerRadiusBottomLeft = 6,
            CornerRadiusBottomRight = 6,
            CornerRadiusTopLeft = 6,
            CornerRadiusTopRight = 6,
            ContentMarginLeft = 8,
            ContentMarginRight = 8,
            ContentMarginTop = 4,
            ContentMarginBottom = 4,
        };
        _panel.AddThemeStyleboxOverride("panel", bg);
        AddChild(_panel);

        _groupsRow = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _groupsRow.AddThemeConstantOverride("separation", 14);
        _panel.AddChild(_groupsRow);
    }

    private void OnControlChanged(SlotInfo? prev, SlotInfo next, SwitchReason reason)
    {
        if (!GodotObject.IsInstanceValid(this) || _panel == null || !GodotObject.IsInstanceValid(_panel))
        {
            Unsubscribe();
            return;
        }

        RefreshNow();
    }

    private void OnToggleRequested(HotkeyIntent intent)
    {
        if (!GodotObject.IsInstanceValid(this) || _panel == null || !GodotObject.IsInstanceValid(_panel))
        {
            Unsubscribe();
            return;
        }

        if (intent != HotkeyIntent.ToggleGhostHands)
        {
            return;
        }

        SoloConfig.Current.Ui.ShowGhostHands = !SoloConfig.Current.Ui.ShowGhostHands;
        SoloConfig.Save();
        _panel.Visible = SoloConfig.Current.Ui.ShowGhostHands;

        if (SoloConfig.Current.Ui.ShowGhostHands)
        {
            RefreshNow();
        }
    }

    public void RefreshNow()
    {
        if (!GodotObject.IsInstanceValid(this)
            || _groupsRow == null || !GodotObject.IsInstanceValid(_groupsRow)
            || !SoloConfig.Current.Ui.ShowGhostHands)
        {
            return;
        }

        _snapshot.Rebuild(_combatState);

        foreach (Node child in _groupsRow.GetChildren())
        {
            _groupsRow.RemoveChild(child);
            child.QueueFree();
        }

        for (int i = 0; i < _snapshot.ActiveCount; i++)
        {
            SlotSnapshot s = _snapshot.Slots[i];
            if (s.IsCurrent || !s.Alive)
            {
                continue;
            }

            RgbColor slotColor = SlotTheme.GetColor(s.Slot);
            HBoxContainer group = new();
            group.AddThemeConstantOverride("separation", 4);

            Label header = new()
            {
                Text = $"[{SlotTheme.GetBadge(s.Slot)}]:",
                Modulate = slotColor.ToGodotColor(),
            };
            group.AddChild(header);

            int maxShown = Math.Min(s.HandLength, 6);
            int capturedSlot = s.Slot;
            for (int c = 0; c < maxShown; c++)
            {
                CardBrief card = s.Hand[c];
                string suffix = card.Upgraded ? "+" : string.Empty;
                Button chip = new()
                {
                    Text = $"[{card.Cost}]{card.Title}{suffix}",
                    Disabled = !card.Playable,
                    Modulate = card.Playable ? Colors.White : new Color(0.65f, 0.65f, 0.70f, 0.75f),
                    CustomMinimumSize = new Vector2(0, 28),
                };
                CardBrief capturedCard = card;
                chip.Pressed += () => GhostCardTakeover.RequestTakeover(capturedSlot, capturedCard.ModelRef, capturedCard.CardId);
                group.AddChild(chip);
            }

            if (s.HandCount > maxShown)
            {
                group.AddChild(new Label { Text = $"+{s.HandCount - maxShown}" });
            }

            _groupsRow.AddChild(group);
        }
    }
}
