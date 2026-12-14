using System;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Combat;
using SoloCoop.Core;
using SoloCoop.Input;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;
using SoloCoop.UI.PartyHud;

namespace SoloCoop.UI.GhostHands;

/// <summary>
/// 紧凑队友手牌条（F8 开关）：基于指纹脏检查与节点池复用，支持悬停预览与点击接管。
/// </summary>
internal sealed class GhostHandsOverlay : CanvasLayer
{
    private const string NodeTag = "SoloCoopGhostHands";
    private const double RefreshIntervalSec = 0.2;
    private const int MaxShownPerSlot = 6;

    private readonly record struct ChipBinding(int SlotIndex, CardBrief Card, bool SlotEndedTurn);

    private sealed class SlotGroupPool
    {
        public HBoxContainer Container = null!;
        public Label Header = null!;
        public readonly Button[] Chips = new Button[MaxShownPerSlot];
        public readonly ChipBinding[] Bindings = new ChipBinding[MaxShownPerSlot];
        public Label OverflowLabel = null!;
    }

    private readonly PartySnapshot _snapshot = new();
    private readonly SlotGroupPool[] _pools = new SlotGroupPool[SlotTheme.MaxSlots];
    private readonly GhostCardPreviewPopup _preview = new();
    private HBoxContainer? _groupsRow;
    private PanelContainer? _panel;
    private CombatState? _combatState;
    private int _lastFingerprint;
    private bool _hasRendered;
    private int _hoveredPool = -1;
    private int _hoveredChip = -1;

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
            if (_panel.Visible)
            {
                _panel.Visible = false;
                HidePreview();
            }

            return;
        }

        bool shouldShow = SoloConfig.Current.Ui.ShowGhostHands;
        if (_panel.Visible != shouldShow)
        {
            _panel.Visible = shouldShow;
            if (!shouldShow)
            {
                HidePreview();
            }
        }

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

        BuildSlotPools();
        _preview.AttachTo(this);
    }

    private void BuildSlotPools()
    {
        if (_groupsRow == null)
        {
            return;
        }

        for (int p = 0; p < SlotTheme.MaxSlots; p++)
        {
            HBoxContainer container = new() { Visible = false };
            container.AddThemeConstantOverride("separation", 4);
            _groupsRow.AddChild(container);

            Label header = new();
            container.AddChild(header);

            SlotGroupPool pool = new() { Container = container, Header = header };
            for (int c = 0; c < MaxShownPerSlot; c++)
            {
                int capturedPool = p;
                int capturedChip = c;
                Button chip = new()
                {
                    Visible = false,
                    FocusMode = Control.FocusModeEnum.None,
                    CustomMinimumSize = new Vector2(0, 28),
                };
                chip.Pressed += () => OnChipPressed(capturedPool, capturedChip);
                chip.MouseEntered += () => OnChipMouseEntered(capturedPool, capturedChip);
                chip.MouseExited += () => OnChipMouseExited(capturedPool, capturedChip);
                pool.Chips[c] = chip;
                container.AddChild(chip);
            }

            Label overflow = new() { Visible = false };
            pool.OverflowLabel = overflow;
            container.AddChild(overflow);
            _pools[p] = pool;
        }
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
        else
        {
            HidePreview();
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

        // 轮询仅采集后台队友牌名、费用与可打出状态，不在此处全量生成 BBCode 描述文本
        _snapshot.Rebuild(_combatState, includeCardDetails: false, includeHandCards: true, skipCurrentSlotHand: true);

        int fingerprint = ComputeFingerprint();
        if (_hasRendered && fingerprint == _lastFingerprint)
        {
            return;
        }

        _lastFingerprint = fingerprint;
        _hasRendered = true;

        int poolIdx = 0;
        for (int i = 0; i < _snapshot.ActiveCount; i++)
        {
            SlotSnapshot s = _snapshot.Slots[i];
            if (s.IsCurrent || !s.Alive)
            {
                continue;
            }

            SlotGroupPool pool = _pools[poolIdx++];
            pool.Container.Visible = true;
            pool.Header.Text = $"[{SlotTheme.GetBadge(s.Slot)}]:";
            pool.Header.Modulate = SlotTheme.GetColor(s.Slot).ToGodotColor();

            bool slotEnded = TurnFlowController.HasEndedTurn(s.Slot);
            int maxShown = Math.Min(s.HandLength, MaxShownPerSlot);
            for (int c = 0; c < MaxShownPerSlot; c++)
            {
                Button chip = pool.Chips[c];
                if (c >= maxShown)
                {
                    chip.Visible = false;
                    continue;
                }

                CardBrief card = s.Hand[c];
                bool canPlayNow = card.Playable && !slotEnded;
                chip.Visible = true;
                chip.Disabled = false;
                chip.Text = $"[{card.CostText}]{card.Title}";
                chip.Modulate = canPlayNow ? Colors.White : new Color(0.62f, 0.64f, 0.72f, 0.72f);
                pool.Bindings[c] = new ChipBinding(s.Slot, card, slotEnded);
            }

            if (s.HandCount > maxShown)
            {
                pool.OverflowLabel.Text = $"+{s.HandCount - maxShown}";
                pool.OverflowLabel.Visible = true;
            }
            else
            {
                pool.OverflowLabel.Visible = false;
            }
        }

        for (; poolIdx < SlotTheme.MaxSlots; poolIdx++)
        {
            _pools[poolIdx].Container.Visible = false;
        }

        SyncHoveredPreview();
    }

    private int ComputeFingerprint()
    {
        HashCode hc = new();
        hc.Add(_snapshot.ActiveCount);
        for (int i = 0; i < _snapshot.ActiveCount; i++)
        {
            SlotSnapshot s = _snapshot.Slots[i];
            if (s.IsCurrent || !s.Alive)
            {
                continue;
            }

            hc.Add(s.Slot);
            hc.Add(s.HandCount);
            hc.Add(TurnFlowController.HasEndedTurn(s.Slot));
            int maxShown = Math.Min(s.HandLength, MaxShownPerSlot);
            hc.Add(maxShown);
            for (int c = 0; c < maxShown; c++)
            {
                CardBrief card = s.Hand[c];
                hc.Add(card.CardId);
                hc.Add(card.Title);
                hc.Add(card.CostText);
                hc.Add(card.Playable);
                hc.Add(card.Description);
                hc.Add(RuntimeHelpers.GetHashCode(card.ModelRef));
            }
        }

        return hc.ToHashCode();
    }

    private void OnChipPressed(int poolIdx, int chipIdx)
    {
        HidePreview();
        if (poolIdx < 0 || poolIdx >= SlotTheme.MaxSlots || chipIdx < 0 || chipIdx >= MaxShownPerSlot)
        {
            return;
        }

        SlotGroupPool pool = _pools[poolIdx];
        if (!pool.Container.Visible || !pool.Chips[chipIdx].Visible)
        {
            return;
        }

        ChipBinding b = pool.Bindings[chipIdx];
        bool canAutoPlay = b.Card.Playable && !b.SlotEndedTurn;
        GhostCardTakeover.RequestTakeover(b.SlotIndex, b.Card.ModelRef, b.Card.CardId, autoPlayCard: canAutoPlay);
    }

    private void OnChipMouseEntered(int poolIdx, int chipIdx)
    {
        _hoveredPool = poolIdx;
        _hoveredChip = chipIdx;
        SyncHoveredPreview();
    }

    private void OnChipMouseExited(int poolIdx, int chipIdx)
    {
        if (_hoveredPool == poolIdx && _hoveredChip == chipIdx)
        {
            HidePreview();
        }
    }

    private void SyncHoveredPreview()
    {
        if (_hoveredPool < 0 || _hoveredPool >= SlotTheme.MaxSlots
            || _hoveredChip < 0 || _hoveredChip >= MaxShownPerSlot
            || _panel == null || !_panel.Visible)
        {
            _preview.Hide();
            return;
        }

        SlotGroupPool pool = _pools[_hoveredPool];
        Button chip = pool.Chips[_hoveredChip];
        if (!pool.Container.Visible || !chip.Visible)
        {
            HidePreview();
            return;
        }

        ChipBinding b = pool.Bindings[_hoveredChip];
        CardBrief cardWithDesc = string.IsNullOrEmpty(b.Card.Description) && b.Card.ModelRef != null
            ? b.Card with { Description = PartySnapshot.ReadCleanDescription(b.Card.ModelRef) }
            : b.Card;
        _preview.ShowForChip(_panel, chip, b.SlotIndex, cardWithDesc, b.SlotEndedTurn);
    }

    private void HidePreview()
    {
        _hoveredPool = -1;
        _hoveredChip = -1;
        _preview.Hide();
    }
}
