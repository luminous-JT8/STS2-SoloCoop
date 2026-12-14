using System.Text;
using Godot;
using SoloCoop.Runtime.Flow;
using SoloCoop.Runtime.Session;

namespace SoloCoop.UI.Sequence;

/// <summary>
/// Top-center progress pill displayed during per-character non-combat flows (Events, Rest Sites, Treasure).
/// Shows P1 ✓ -> P2(当前) -> P3 -> P4; clicking a pending slot jumps directly to it (PRD §4.4).
/// </summary>
internal sealed class SequenceProgressBar : CanvasLayer
{
    private const string NodeTag = "SoloCoopSequenceBar";
    private Label? _title;
    private HBoxContainer? _slotRow;
    private PanelContainer? _panel;
    private bool _lastVisible;
    private string _lastSignature = string.Empty;
    private string _lastTitle = string.Empty;

    public static void Attach(Node host)
    {
        if (host.FindChild(NodeTag, recursive: false, owned: false) is SequenceProgressBar existing)
        {
            existing.Refresh(SequenceCoordinator.ActiveToken, SequenceCoordinator.NextPending(SequenceCoordinator.ActiveToken));
            return;
        }

        SequenceProgressBar bar = new() { Name = NodeTag, Layer = 18 };
        host.AddChild(bar);
        bar.BuildUi();
        bar.Refresh(SequenceCoordinator.ActiveToken, SequenceCoordinator.NextPending(SequenceCoordinator.ActiveToken));
    }

    private void Unsubscribe()
    {
        SequenceCoordinator.SequenceChanged -= Refresh;
        ControlAuthority.ControlChanged -= OnControlChanged;
    }

    private void OnTick()
    {
        if (!GodotObject.IsInstanceValid(this))
        {
            Unsubscribe();
            return;
        }

        if (SoloSession.IsActive && SwitchGuard.HasPendingSwitch)
        {
            SwitchGuard.Tick(0.1);
        }
    }

    private void BuildUi()
    {
        SequenceCoordinator.SequenceChanged += Refresh;
        ControlAuthority.ControlChanged += OnControlChanged;
        TreeExited += Unsubscribe;

        Timer tickTimer = new()
        {
            WaitTime = 0.1,
            OneShot = false,
            Autostart = true,
        };
        tickTimer.Timeout += OnTick;
        AddChild(tickTimer);

        _panel = new PanelContainer
        {
            AnchorLeft = 0.5f,
            AnchorRight = 0.5f,
            AnchorTop = 0f,
            AnchorBottom = 0f,
            OffsetLeft = -280f,
            OffsetRight = 280f,
            OffsetTop = 74f,
            OffsetBottom = 122f,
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
            ContentMarginLeft = 12,
            ContentMarginRight = 12,
            ContentMarginTop = 6,
            ContentMarginBottom = 6,
        };
        _panel.AddThemeStyleboxOverride("panel", bg);
        AddChild(_panel);

        HBoxContainer root = new() { Alignment = BoxContainer.AlignmentMode.Center };
        root.AddThemeConstantOverride("separation", 10);
        _panel.AddChild(root);

        _title = new Label { Text = "小队进度" };
        root.AddChild(_title);

        _slotRow = new HBoxContainer();
        _slotRow.AddThemeConstantOverride("separation", 6);
        root.AddChild(_slotRow);
    }

    private void OnControlChanged(SlotInfo? prev, SlotInfo next, SwitchReason reason)
    {
        if (!GodotObject.IsInstanceValid(this))
        {
            Unsubscribe();
            return;
        }

        Refresh(SequenceCoordinator.ActiveToken, SequenceCoordinator.NextPending(SequenceCoordinator.ActiveToken));
    }

    private void Refresh(SequenceToken token, int? nextPending)
    {
        if (!GodotObject.IsInstanceValid(this)
            || _panel == null || !GodotObject.IsInstanceValid(_panel)
            || _title == null || !GodotObject.IsInstanceValid(_title)
            || _slotRow == null || !GodotObject.IsInstanceValid(_slotRow))
        {
            Unsubscribe();
            return;
        }

        if (!SoloSession.IsActive || !token.IsValid || SequenceCoordinator.IsComplete(token))
        {
            if (_lastVisible || _panel.Visible)
            {
                _panel.Visible = false;
                _lastVisible = false;
                _lastSignature = string.Empty;
            }

            return;
        }

        int current = ControlAuthority.CurrentSlot?.Index ?? 1;
        StringBuilder sig = new();
        sig.Append((int)token.Kind).Append('|').Append(current);
        foreach (int slotIndex in SequenceCoordinator.Slots)
        {
            sig.Append('|').Append(slotIndex).Append(':').Append(SequenceCoordinator.IsDone(slotIndex) ? '1' : '0');
        }

        string nextSignature = sig.ToString();
        if (_lastVisible && string.Equals(_lastSignature, nextSignature, System.StringComparison.Ordinal))
        {
            return;
        }

        _lastVisible = true;
        _lastSignature = nextSignature;
        _panel.Visible = true;

        string nextTitle = token.Kind switch
        {
            SequenceKind.Event => "事件进度:",
            SequenceKind.RestSite => "篝火决策:",
            SequenceKind.Treasure => "宝箱选物:",
            SequenceKind.Reward => "奖励领取:",
            _ => "小队进度:",
        };
        if (!string.Equals(_lastTitle, nextTitle, System.StringComparison.Ordinal))
        {
            _title.Text = nextTitle;
            _lastTitle = nextTitle;
        }

        foreach (Node child in _slotRow.GetChildren())
        {
            _slotRow.RemoveChild(child);
            child.QueueFree();
        }

        foreach (int slotIndex in SequenceCoordinator.Slots)
        {
            bool done = SequenceCoordinator.IsDone(slotIndex);
            bool isCurrent = slotIndex == current;
            RgbColor color = SlotTheme.GetColor(slotIndex);

            Button pill = new()
            {
                Text = done ? $"{SlotTheme.GetBadge(slotIndex)} ✓" : (isCurrent ? $"▶ {SlotTheme.GetBadge(slotIndex)}" : SlotTheme.GetBadge(slotIndex)),
                Disabled = done,
                CustomMinimumSize = new Vector2(68, 30),
                Modulate = done ? new Color(0.6f, 0.6f, 0.65f, 0.8f) : (isCurrent ? SlotTheme.FocusGold.ToGodotColor() : color.ToGodotColor()),
            };
            int captured = slotIndex;
            pill.Pressed += () => ControlAuthority.RequestSwitch(captured, SwitchReason.SequenceAdvance);
            _slotRow.AddChild(pill);
        }
    }
}
