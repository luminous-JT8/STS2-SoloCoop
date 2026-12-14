using Godot;
using MegaCrit.Sts2.Core.Combat;
using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Save;
using SoloCoop.Runtime.Session;

namespace SoloCoop.UI.PartyHud;

/// <summary>
/// Left-docked vertical tactical status strip showing P1..P4 HP, Block, Energy/Stars, Hand count,
/// Potion dot, and Turn status; left-clicking any alive card switches control immediately (PRD §4.2.1).
/// </summary>
internal sealed class PartyHudStrip : CanvasLayer
{
    private const string NodeTag = "SoloCoopPartyHudStrip";
    private const double RefreshIntervalSec = 0.1;

    private struct SlotRenderCache
    {
        public bool Initialized;
        public bool Visible;
        public bool Disabled;
        public string Text;
        public int VisualState;
    }

    private readonly PartySnapshot _snapshot = new();
    private readonly Button[] _cards = new Button[SlotTheme.MaxSlots];
    private readonly StyleBoxFlat[] _styles = new StyleBoxFlat[SlotTheme.MaxSlots];
    private readonly SlotRenderCache[] _cache = new SlotRenderCache[SlotTheme.MaxSlots];
    private CombatState? _combatState;
    private bool? _lastStripVisible;

    public static void Attach(Node host, CombatState state)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is PartyHudStrip existing && GodotObject.IsInstanceValid(existing))
        {
            existing._combatState = state;
            existing.RefreshNow();
            return;
        }

        PartyHudStrip strip = new() { Name = NodeTag, Layer = 15, _combatState = state };
        host.AddChild(strip);
        strip.BuildUi();
        strip.RefreshNow();
    }

    private void Unsubscribe()
    {
        ControlAuthority.ControlChanged -= OnControlChanged;
    }

    private void OnRefreshTick()
    {
        if (!GodotObject.IsInstanceValid(this))
        {
            Unsubscribe();
            return;
        }

        if (!SoloSession.IsActive)
        {
            if (_lastStripVisible != false)
            {
                Visible = false;
                _lastStripVisible = false;
            }

            return;
        }

        SwitchGuard.Tick(RefreshIntervalSec);
        bool showHud = SoloConfig.Current.Ui.ShowPartyHud;
        if (_lastStripVisible != showHud)
        {
            Visible = showHud;
            _lastStripVisible = showHud;
        }

        if (showHud)
        {
            RefreshNow();
        }
    }

    private void BuildUi()
    {
        ControlAuthority.ControlChanged += OnControlChanged;
        TreeExited += Unsubscribe;

        Timer refreshTimer = new()
        {
            WaitTime = RefreshIntervalSec,
            OneShot = false,
            Autostart = true,
        };
        refreshTimer.Timeout += OnRefreshTick;
        AddChild(refreshTimer);

        VBoxContainer stack = new()
        {
            AnchorLeft = 1f,
            AnchorRight = 1f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -254f,
            OffsetRight = -14f,
            OffsetTop = 108f,
            OffsetBottom = 440f,
            Scale = Vector2.One * SoloConfig.Current.Ui.PartyHudScale,
        };
        stack.AddThemeConstantOverride("separation", 8);
        AddChild(stack);

        for (int i = 0; i < SlotTheme.MaxSlots; i++)
        {
            int slotIndex = i + 1;
            RgbColor color = SlotTheme.GetColor(slotIndex);

            StyleBoxFlat style = new()
            {
                BgColor = color.ToGodotColor(0.20f),
                BorderColor = color.ToGodotColor(0.90f),
                BorderWidthLeft = 5,
                BorderWidthTop = 2,
                BorderWidthRight = 2,
                BorderWidthBottom = 2,
                CornerRadiusBottomLeft = 6,
                CornerRadiusBottomRight = 6,
                CornerRadiusTopLeft = 6,
                CornerRadiusTopRight = 6,
                ContentMarginLeft = 8,
                ContentMarginRight = 8,
                ContentMarginTop = 6,
                ContentMarginBottom = 6,
            };

            Button card = new()
            {
                CustomMinimumSize = new Vector2(236, 68),
                Alignment = HorizontalAlignment.Left,
                Visible = false,
            };
            card.AddThemeStyleboxOverride("normal", style);
            card.AddThemeStyleboxOverride("hover", style);
            card.AddThemeStyleboxOverride("pressed", style);
            card.Pressed += () => ControlAuthority.RequestSwitch(slotIndex, SwitchReason.HudClick);

            _styles[i] = style;
            _cards[i] = card;
            stack.AddChild(card);
        }
    }

    private void OnControlChanged(SlotInfo? prev, SlotInfo next, SwitchReason reason)
    {
        if (!GodotObject.IsInstanceValid(this))
        {
            Unsubscribe();
            return;
        }

        RefreshNow();
    }

    public void RefreshNow()
    {
        if (!GodotObject.IsInstanceValid(this))
        {
            Unsubscribe();
            return;
        }

        _snapshot.Rebuild(_combatState, includeCardDetails: false, includeHandCards: false);

        for (int i = 0; i < SlotTheme.MaxSlots; i++)
        {
            Button card = _cards[i];
            if (card == null || !GodotObject.IsInstanceValid(card))
            {
                continue;
            }

            ref SlotRenderCache cache = ref _cache[i];
            if (i >= _snapshot.ActiveCount)
            {
                if (!cache.Initialized || cache.Visible)
                {
                    card.Visible = false;
                    cache.Initialized = true;
                    cache.Visible = false;
                }

                continue;
            }

            SlotSnapshot s = _snapshot.Slots[i];
            RgbColor slotColor = SlotTheme.GetColor(s.Slot);
            StyleBoxFlat style = _styles[i];

            string statusText = s.Status switch
            {
                TurnStatus.Controlling => "▶主控中",
                TurnStatus.Pending => "●待操作",
                TurnStatus.Ended => "✓已结束",
                TurnStatus.Dead => "☠已阵亡",
                _ => string.Empty,
            };

            string starsPart = s.Stars > 0 ? $" ★{s.Stars}" : string.Empty;
            string potionPart = s.HasUsablePotion ? " 🧪" : string.Empty;
            string blockPart = s.Block > 0 ? $" 🛡{s.Block}" : string.Empty;
            string nextText = $"[{SlotTheme.GetBadge(s.Slot)}] {s.Hp}/{s.MaxHp}HP{blockPart}  {statusText}\n⚡{s.Energy}/{s.MaxEnergy}{starsPart}  🃏{s.HandCount}{potionPart}";
            bool nextDisabled = !s.Alive;
            int nextVisualState = !s.Alive ? 1 : (s.IsCurrent ? 2 : 3);

            if (!cache.Initialized || !cache.Visible)
            {
                card.Visible = true;
                cache.Visible = true;
            }

            if (!cache.Initialized || cache.Disabled != nextDisabled)
            {
                card.Disabled = nextDisabled;
                cache.Disabled = nextDisabled;
            }

            if (!cache.Initialized || !string.Equals(cache.Text, nextText, System.StringComparison.Ordinal))
            {
                card.Text = nextText;
                cache.Text = nextText;
            }

            if (!cache.Initialized || cache.VisualState != nextVisualState)
            {
                cache.VisualState = nextVisualState;
                if (nextVisualState == 1)
                {
                    style.BgColor = new Color(0.15f, 0.15f, 0.17f, 0.72f);
                    style.BorderColor = new Color(0.40f, 0.40f, 0.45f, 0.80f);
                }
                else if (nextVisualState == 2)
                {
                    style.BgColor = slotColor.ToGodotColor(0.36f);
                    style.BorderColor = SlotTheme.FocusGold.ToGodotColor();
                }
                else
                {
                    style.BgColor = slotColor.ToGodotColor(0.18f);
                    style.BorderColor = slotColor.ToGodotColor(0.85f);
                }
            }

            cache.Initialized = true;
        }
    }
}
