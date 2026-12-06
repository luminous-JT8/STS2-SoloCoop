using System;
using System.Collections.Generic;
using System.IO;
using SoloCoop.Core;
using SoloCoop.Runtime.Save;
using SoloCoop.Runtime.Session;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class SoloSaveSidecarTests
{
    [Fact]
    public void WriteAndResolve_RoundTripsSidecar_AndFallsBackToPseudoIds()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"solocoop_saves_{Guid.NewGuid():N}");
        SoloLog.SetSink(_ => { });
        try
        {
            ulong[] slots = { 76561198000000001UL, SlotRegistry.CreatePseudoNetId(2), SlotRegistry.CreatePseudoNetId(3) };
            SoloSaveSidecar.Write(1700000001L, slots, SoloMode.Custom, tempDir);

            Assert.True(SoloSaveSidecar.TryResolveSoloCoopSlots(1700000001L, slots, out List<ulong> resolved, out SoloMode mode, tempDir));
            Assert.Equal(slots, resolved);
            Assert.Equal(SoloMode.Custom, mode);

            // Missing sidecar -> falls back to pseudo NetId detection!
            Assert.True(SoloSaveSidecar.TryResolveSoloCoopSlots(9999999L, slots, out List<ulong> fallback, out SoloMode fallbackMode, tempDir));
            Assert.Equal(slots, fallback);
            Assert.Equal(SoloMode.Standard, fallbackMode);

            // Regular online multiplayer save (no sidecar, real Steam IDs) -> NOT hijacked!
            ulong[] onlinePeers = { 76561198000000001UL, 76561198000000002UL };
            Assert.False(SoloSaveSidecar.TryResolveSoloCoopSlots(8888888L, onlinePeers, out _, out _, tempDir));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }

            SoloLog.SetSink(null);
        }
    }
}
