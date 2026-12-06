using SoloCoop.Core;
using SoloCoop.Runtime.Flow;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class RewardDedupeGuardTests
{
    [Fact]
    public void TryMarkGenerated_AllowsOncePerRoomAndPlayer_AndBlocksDuplicates()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            RewardDedupeGuard.Clear();

            Assert.True(RewardDedupeGuard.TryMarkGenerated(101, 1UL));
            Assert.False(RewardDedupeGuard.TryMarkGenerated(101, 1UL)); // duplicate blocked (Silken Tress protection)
            Assert.True(RewardDedupeGuard.TryMarkGenerated(101, 2UL));  // different player allowed
            Assert.True(RewardDedupeGuard.TryMarkGenerated(102, 1UL));  // next room allowed

            RewardDedupeGuard.Clear();
            Assert.True(RewardDedupeGuard.TryMarkGenerated(101, 1UL));
        }
        finally
        {
            RewardDedupeGuard.Clear();
            SoloLog.SetSink(null);
        }
    }
}
