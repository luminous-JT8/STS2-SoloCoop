using System.IO;
using SoloCoop.Core;
using SoloCoop.Input;
using SoloCoop.Runtime.Save;
using SoloCoop.Runtime.Session;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class HotkeyAndAuditTests
{
    private class BaseField { }
    private sealed class DerivedField : BaseField { }
    private sealed class ReflectionTarget
    {
        private DerivedField? _typedField = new();
    }

    [Fact]
    public void HotkeyRouter_Legacy4ParamOverload_PreservesDefaultsAndModes()
    {
        Assert.Equal(HotkeyIntent.SwitchSlot1, HotkeyRouter.MapKey(SoloKey.Z, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchSlot2, HotkeyRouter.MapKey(SoloKey.X, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchSlot3, HotkeyRouter.MapKey(SoloKey.C, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchSlot4, HotkeyRouter.MapKey(SoloKey.V, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.None, HotkeyRouter.MapKey(SoloKey.F2, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.QuickSaveLoad, HotkeyRouter.MapKey(SoloKey.F6, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.ToggleGhostHands, HotkeyRouter.MapKey(SoloKey.F8, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.ToggleSquadOverview, HotkeyRouter.MapKey(SoloKey.F9, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchNext, HotkeyRouter.MapKey(SoloKey.Tab, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchPrev, HotkeyRouter.MapKey(SoloKey.Tab, false, true, HotkeyMode.PreserveCardDigits));

        // Mode A vs Mode B digits
        Assert.Equal(HotkeyIntent.None, HotkeyRouter.MapKey(SoloKey.Digit1, false, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchSlot1, HotkeyRouter.MapKey(SoloKey.Digit1, true, false, HotkeyMode.PreserveCardDigits));
        Assert.Equal(HotkeyIntent.SwitchSlot1, HotkeyRouter.MapKey(SoloKey.Digit1, false, false, HotkeyMode.DirectDigits));
    }

    [Fact]
    public void HotkeyRouter_CustomBindings5ParamAndKeyName_RespectsRebindsAndUnbindsOldKeys()
    {
        HotkeyBindingsConfig custom = new()
        {
            SwitchSlot1 = "Q",
            SwitchSlot2 = "W",
            SwitchSlot3 = "E",
            SwitchSlot4 = "R",
            QuickSaveLoad = "F7",
        };

        // Old default Z/X/C/V and F6 should no longer trigger when rebound
        Assert.Equal(HotkeyIntent.None, HotkeyRouter.MapKey(SoloKey.Z, false, false, HotkeyMode.PreserveCardDigits, custom));
        Assert.Equal(HotkeyIntent.None, HotkeyRouter.MapKey(SoloKey.X, false, false, HotkeyMode.PreserveCardDigits, custom));
        Assert.Equal(HotkeyIntent.None, HotkeyRouter.MapKey(SoloKey.C, false, false, HotkeyMode.PreserveCardDigits, custom));
        Assert.Equal(HotkeyIntent.None, HotkeyRouter.MapKey(SoloKey.V, false, false, HotkeyMode.PreserveCardDigits, custom));
        Assert.Equal(HotkeyIntent.None, HotkeyRouter.MapKey(SoloKey.F6, false, false, HotkeyMode.PreserveCardDigits, custom));

        // New custom keys trigger their mapped intents
        Assert.Equal(HotkeyIntent.SwitchSlot1, HotkeyRouter.MapKeyName("Q", false, false, HotkeyMode.PreserveCardDigits, custom));
        Assert.Equal(HotkeyIntent.SwitchSlot2, HotkeyRouter.MapKeyName("W", false, false, HotkeyMode.PreserveCardDigits, custom));
        Assert.Equal(HotkeyIntent.SwitchSlot3, HotkeyRouter.MapKeyName("E", false, false, HotkeyMode.PreserveCardDigits, custom));
        Assert.Equal(HotkeyIntent.SwitchSlot4, HotkeyRouter.MapKeyName("R", false, false, HotkeyMode.PreserveCardDigits, custom));
        Assert.Equal(HotkeyIntent.QuickSaveLoad, HotkeyRouter.MapKeyName("F7", false, false, HotkeyMode.PreserveCardDigits, custom));
    }

    [Fact]
    public void HotkeyBindingsConfig_TryRebind_SwapsConflictsAndRejectsInvalidKeys()
    {
        HotkeyBindingsConfig cfg = new();

        // Swapping QuickSaveLoad (F6) onto Z swaps SwitchSlot1 to F6
        bool ok = cfg.TryRebind(HotkeyBindingAction.QuickSaveLoad, "Z", out HotkeyBindingAction? swapped);
        Assert.True(ok);
        Assert.Equal(HotkeyBindingAction.SwitchSlot1, swapped);
        Assert.Equal("Z", cfg.QuickSaveLoad);
        Assert.Equal("F6", cfg.SwitchSlot1);

        // Verify swapped keys route to swapped intents
        Assert.Equal(HotkeyIntent.QuickSaveLoad, HotkeyRouter.MapKey(SoloKey.Z, false, false, HotkeyMode.PreserveCardDigits, cfg));
        Assert.Equal(HotkeyIntent.SwitchSlot1, HotkeyRouter.MapKey(SoloKey.F6, false, false, HotkeyMode.PreserveCardDigits, cfg));

        // Reject Escape and modifier-only keys
        Assert.False(cfg.TryRebind(HotkeyBindingAction.SwitchSlot2, "Escape", out _));
        Assert.False(cfg.TryRebind(HotkeyBindingAction.SwitchSlot2, "Shift", out _));
        Assert.False(cfg.TryRebind(HotkeyBindingAction.SwitchSlot2, "", out _));
        Assert.Equal("X", cfg.SwitchSlot2);

        // Reset restores defaults
        cfg.ResetDefaults();
        Assert.Equal("Z", cfg.SwitchSlot1);
        Assert.Equal("X", cfg.SwitchSlot2);
        Assert.Equal("C", cfg.SwitchSlot3);
        Assert.Equal("V", cfg.SwitchSlot4);
        Assert.Equal("F6", cfg.QuickSaveLoad);
    }

    [Fact]
    public void SoloConfig_CustomHotkeys_PersistRoundTrip_AndMigrateV1Defaults()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"solocoop_hotkeys_{System.Guid.NewGuid():N}.json");
        SoloLog.SetSink(_ => { });
        try
        {
            // Simulate a v1 config with legacy F1-F4 defaults
            File.WriteAllText(tempFile, "{\"schemaVersion\":1,\"hotkeys\":{\"switchSlot1\":\"F1\",\"switchSlot2\":\"F2\",\"switchSlot3\":\"F3\",\"switchSlot4\":\"F4\",\"quickSaveLoad\":\"F6\"}}");
            SoloConfigData migrated = SoloConfig.Load(tempFile);
            Assert.Equal(SoloConfigData.CurrentSchemaVersion, migrated.SchemaVersion);
            Assert.Equal("Z", migrated.Hotkeys.SwitchSlot1);
            Assert.Equal("X", migrated.Hotkeys.SwitchSlot2);
            Assert.Equal("C", migrated.Hotkeys.SwitchSlot3);
            Assert.Equal("V", migrated.Hotkeys.SwitchSlot4);
            Assert.False(migrated.HasSeenGuide);

            // Persist custom bindings + HasSeenGuide
            Assert.True(migrated.Hotkeys.TryRebind(HotkeyBindingAction.QuickSaveLoad, "F10", out _));
            Assert.True(migrated.Hotkeys.TryRebind(HotkeyBindingAction.SwitchSlot1, "F5", out _));
            migrated.HasSeenGuide = true;
            SoloConfig.Save(tempFile);

            SoloConfigData reloaded = SoloConfig.Load(tempFile);
            Assert.Equal("F10", reloaded.Hotkeys.QuickSaveLoad);
            Assert.Equal("F5", reloaded.Hotkeys.SwitchSlot1);
            Assert.Equal("X", reloaded.Hotkeys.SwitchSlot2);
            Assert.True(reloaded.HasSeenGuide);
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

    [Fact]
    public void HotkeyGuard_SuppressesWhenSettingsOrRebindOrTextInputActive()
    {
        Assert.False(HotkeyGuard.ShouldSuppress(isSettingsOpen: false, isRebindListening: false, isTextInputFocused: false));
        Assert.True(HotkeyGuard.ShouldSuppress(isSettingsOpen: true, isRebindListening: false, isTextInputFocused: false));
        Assert.True(HotkeyGuard.ShouldSuppress(isSettingsOpen: false, isRebindListening: true, isTextInputFocused: false));
        Assert.True(HotkeyGuard.ShouldSuppress(isSettingsOpen: false, isRebindListening: false, isTextInputFocused: true));
    }

    [Fact]
    public void ReflectionCache_FieldTypeMismatch_ReturnsNullWithoutPoisoningExactTypeLookup()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            ReflectionCache.Clear();
            // Requesting base type for a derived field must fail cleanly instead of mismatching
            Assert.Null(ReflectionCache.ResolveMatchingField(typeof(ReflectionTarget), typeof(BaseField), "_typedField"));

            // Exact type lookup for the same field succeeds
            var field = ReflectionCache.ResolveMatchingField(typeof(ReflectionTarget), typeof(DerivedField), "_typedField");
            Assert.NotNull(field);
            Assert.Equal(typeof(DerivedField), field!.FieldType);
        }
        finally
        {
            ReflectionCache.Clear();
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void SoloSaveSidecar_MismatchedPlayerCount_FallsBackSafely()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"solocoop_sidecar_{System.Guid.NewGuid():N}");
        SoloLog.SetSink(_ => { });
        try
        {
            ulong host = 1000UL;
            ulong p2 = SlotRegistry.CreatePseudoNetId(2);
            ulong p3 = SlotRegistry.CreatePseudoNetId(3);
            SoloSaveSidecar.Write(424242L, new[] { host, p2 }, SoloMode.Custom, tempDir);

            // Matching player count resolves sidecar mode
            Assert.True(SoloSaveSidecar.TryResolveSoloCoopSlots(424242L, new[] { host, p2 }, out var slots2, out SoloMode mode2, tempDir));
            Assert.Equal(2, slots2.Count);
            Assert.Equal(SoloMode.Custom, mode2);

            // Mismatched player count ignores stale sidecar and falls back to pseudo-NetId detection
            Assert.True(SoloSaveSidecar.TryResolveSoloCoopSlots(424242L, new[] { host, p2, p3 }, out var slots3, out SoloMode mode3, tempDir));
            Assert.Equal(3, slots3.Count);
            Assert.Equal(SoloMode.Standard, mode3);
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
