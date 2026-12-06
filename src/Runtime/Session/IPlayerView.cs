namespace SoloCoop.Runtime.Session;

/// <summary>
/// Read-only view over a game Player instance, allowing Runtime.Session to be unit-tested without sts2.dll objects.
/// </summary>
internal interface IPlayerView
{
    ulong NetId { get; }
    string CharacterId { get; }
    bool IsAlive { get; }
}

/// <summary>
/// Read-only view over a Creature (player body or pet/summon such as Osty) to resolve owner slot.
/// </summary>
internal interface ICreatureOwnerView
{
    ulong? OwnerPlayerNetId { get; }
}
