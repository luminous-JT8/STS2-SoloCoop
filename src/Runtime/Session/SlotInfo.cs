using SoloCoop.UI;

namespace SoloCoop.Runtime.Session;

internal sealed class SlotInfo
{
    public SlotInfo(int index, ulong netId, bool isPseudoPeer)
    {
        Index = index;
        NetId = netId;
        IsPseudoPeer = isPseudoPeer;
        Color = SlotTheme.GetColor(index);
        Badge = SlotTheme.GetBadge(index);
    }

    /// <summary>1-based slot number (1..4).</summary>
    public int Index { get; }

    /// <summary>Authoritative NetId used as primary identity key across all systems.</summary>
    public ulong NetId { get; }

    public bool IsPseudoPeer { get; }
    public RgbColor Color { get; }
    public string Badge { get; }

    public string CharacterId { get; internal set; } = string.Empty;
    public IPlayerView? PlayerRef { get; internal set; }

    public bool IsAlive => PlayerRef?.IsAlive ?? true;
}
