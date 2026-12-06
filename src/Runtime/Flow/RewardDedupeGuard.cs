using System.Collections.Generic;
using SoloCoop.Core;

namespace SoloCoop.Runtime.Flow;

/// <summary>
/// Prevents duplicate RewardsSet generation for the same (roomKey, playerNetId) pair,
/// protecting one-time reward-modifying relics such as Silken Tress (Design Doc RWD-01).
/// Pure C# so it can be unit-tested out-of-process.
/// </summary>
internal static class RewardDedupeGuard
{
    private static readonly HashSet<(int RoomKey, ulong PlayerNetId)> Generated = new();

    public static bool TryMarkGenerated(int roomKey, ulong playerNetId)
    {
        bool added = Generated.Add((roomKey, playerNetId));
        if (!added)
        {
            SoloLog.Event("reward-dedupe", $"roomKey={roomKey} player={playerNetId}");
        }

        return added;
    }

    public static bool IsAlreadyGenerated(int roomKey, ulong playerNetId)
    {
        return Generated.Contains((roomKey, playerNetId));
    }

    public static void Clear()
    {
        Generated.Clear();
    }
}
