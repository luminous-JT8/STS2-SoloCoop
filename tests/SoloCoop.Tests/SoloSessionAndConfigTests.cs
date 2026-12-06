using System.IO;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class SoloSessionAndConfigTests
{
    [Fact]
    public void SoloSession_BeginAndEnd_AreIdempotent()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            SoloSession.End();
            Assert.False(SoloSession.IsActive);

            SoloSession.Begin(3, 12345UL, SoloMode.Standard);
            Assert.True(SoloSession.IsActive);
            Assert.Equal(3, SoloSession.PlayerCount);
            Assert.Equal(12345UL, SoloSession.HostNetId);

            // Re-entering Begin resets cleanly without throwing.
            SoloSession.Begin(4, 99999UL, SoloMode.Custom);
            Assert.True(SoloSession.IsActive);
            Assert.Equal(4, SoloSession.PlayerCount);
            Assert.Equal(SoloMode.Custom, SoloSession.Mode);

            SoloSession.End();
            SoloSession.End(); // idempotent second call
            Assert.False(SoloSession.IsActive);
            Assert.Equal(0, SoloSession.PlayerCount);
        }
        finally
        {
            SoloSession.End();
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void SoloConfig_SaveLoadAndClamp_RoundTripsCleanly()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"solocoop_test_{System.Guid.NewGuid():N}.json");
        SoloLog.SetSink(_ => { });
        try
        {
            SoloConfigData cfg = SoloConfig.Load(tempFile);
            cfg.DesiredPlayerCount = 99; // should clamp to 4
            cfg.HotkeyMode = HotkeyMode.DirectDigits;
            cfg.Toggles["CMB-10"] = false;
            SoloConfig.Save(tempFile);

            SoloConfigData reloaded = SoloConfig.Load(tempFile);
            Assert.Equal(4, reloaded.DesiredPlayerCount);
            Assert.Equal(HotkeyMode.DirectDigits, reloaded.HotkeyMode);
            Assert.False(reloaded.IsPatchEnabled("CMB-10"));
            Assert.True(reloaded.IsPatchEnabled("LBY-01"));
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                File.Delete(tempFile);
            }

            SoloLog.SetSink(null);
        }
    }
}
