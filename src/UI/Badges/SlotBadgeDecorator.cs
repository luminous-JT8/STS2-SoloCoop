using Godot;
using MegaCrit.Sts2.Core.Entities.Creatures;
using MegaCrit.Sts2.Core.Nodes.Combat;
using SoloCoop.Runtime.Session;

namespace SoloCoop.UI.Badges;

/// <summary>
/// Idempotently decorates friendly NCreature nodes (players and pets such as Osty) with:
/// - [P1]..[P4] colored slot badge
/// - Slot-colored foot ring + bright gold focus ring on the currently controlled character (PRD §4.2.1).
/// </summary>
internal sealed class SlotBadgeDecorator : Node2D
{
    private const string NodeTag = "SoloCoopSlotBadge";

    private int _slotIndex;
    private bool _isPet;
    private bool? _lastIsControlled;
    private Label? _badgeLabel;
    private ColorRect? _footRing;

    public static void Attach(NCreature host)
    {
        if (!SoloSession.IsActive || host.Entity == null)
        {
            return;
        }

        Creature creature = host.Entity;
        ulong? ownerNetId = creature.Player?.NetId ?? creature.PetOwner?.NetId;
        if (!ownerNetId.HasValue)
        {
            return;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(ownerNetId.Value);
        if (slot == null)
        {
            return;
        }

        bool isPet = creature.Player == null && creature.PetOwner != null;
        if (host.FindChild(NodeTag, recursive: false, owned: false) is SlotBadgeDecorator existing)
        {
            existing._slotIndex = slot.Index;
            existing._isPet = isPet;
            existing.RefreshVisual();
            return;
        }

        SlotBadgeDecorator decorator = new()
        {
            Name = NodeTag,
            _slotIndex = slot.Index,
            _isPet = isPet,
            ZIndex = 10,
        };
        host.AddChild(decorator);
        decorator.BuildVisual();
        decorator.RefreshVisual();
    }

    private void Unsubscribe()
    {
        ControlAuthority.ControlChanged -= OnControlChanged;
    }

    private void BuildVisual()
    {
        ControlAuthority.ControlChanged += OnControlChanged;
        TreeExited += Unsubscribe;

        RgbColor color = SlotTheme.GetColor(_slotIndex);

        _badgeLabel = new Label
        {
            Text = _isPet ? $"[{SlotTheme.GetBadge(_slotIndex)}·宠]" : $"[{SlotTheme.GetBadge(_slotIndex)}]",
            Position = new Vector2(-28f, -212f),
            Modulate = color.ToGodotColor(),
        };
        AddChild(_badgeLabel);

        _footRing = new ColorRect
        {
            Size = new Vector2(110f, 5f),
            Position = new Vector2(-55f, 34f),
            Color = color.ToGodotColor(0.65f),
        };
        AddChild(_footRing);
    }

    private void OnControlChanged(SlotInfo? prev, SlotInfo next, SwitchReason reason)
    {
        if (!GodotObject.IsInstanceValid(this)
            || _footRing == null || !GodotObject.IsInstanceValid(_footRing)
            || _badgeLabel == null || !GodotObject.IsInstanceValid(_badgeLabel))
        {
            Unsubscribe();
            return;
        }

        RefreshVisual();
    }

    public void RefreshVisual()
    {
        if (!GodotObject.IsInstanceValid(this)
            || _footRing == null || !GodotObject.IsInstanceValid(_footRing)
            || _badgeLabel == null || !GodotObject.IsInstanceValid(_badgeLabel))
        {
            Unsubscribe();
            return;
        }

        bool isControlled = !_isPet && ControlAuthority.CurrentSlot?.Index == _slotIndex;
        if (_lastIsControlled == isControlled)
        {
            return;
        }

        _lastIsControlled = isControlled;
        RgbColor slotColor = SlotTheme.GetColor(_slotIndex);

        _footRing.Color = isControlled
            ? SlotTheme.FocusGold.ToGodotColor(0.95f)
            : slotColor.ToGodotColor(0.55f);
        _footRing.Size = isControlled ? new Vector2(124f, 6f) : new Vector2(96f, 4f);
        _footRing.Position = isControlled ? new Vector2(-62f, 33f) : new Vector2(-48f, 35f);
    }
}
