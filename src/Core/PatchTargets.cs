using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace SoloCoop.Core;

internal enum PatchKind
{
    Prefix,
    Postfix,
    Finalizer,
    Transpiler,
}

internal enum PatchSeverity
{
    Critical,
    Major,
    Optional,
}

internal enum PatchMilestone
{
    M0,
    M1,
    M2,
    M3,
    M4,
}

internal sealed record PatchTarget(
    string Key,
    string TypeName,
    string MemberName,
    string[]? ParamTypeNames,
    PatchKind Kind,
    PatchSeverity Severity,
    PatchMilestone Milestone,
    string VerifiedGameVersion);

/// <summary>
/// Central registry of all Harmony patch targets (see Design Doc §3.0).
/// Patch classes resolve their target via PatchTargets.Resolve(key) rather than hardcoding signatures.
/// </summary>
internal static class PatchTargets
{
    private static readonly Dictionary<string, PatchTarget> ByKey = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<PatchTarget> All { get; }

    static PatchTargets()
    {
        // Initial verified v0.114.0 M0/M1 anchor targets; subsequent task packs append their verified entries here.
        List<PatchTarget> list = new()
        {
            new PatchTarget(
                "LBY-01",
                "MegaCrit.Sts2.Core.Nodes.Screens.MainMenu.NMultiplayerHostSubmenu",
                "_Ready",
                Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "NET-01",
                "MegaCrit.Sts2.Core.Nodes.Screens.MainMenu.NMultiplayerHostSubmenu",
                "StartHost",
                new[] { "MegaCrit.Sts2.Core.Runs.GameMode", "System.Boolean" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "LBY-02",
                "MegaCrit.Sts2.Core.Nodes.Screens.MainMenu.NMultiplayerSubmenu",
                "OnHostPressed",
                new[] { "MegaCrit.Sts2.Core.Nodes.GodotExtensions.NButton" },
                PatchKind.Prefix,
                PatchSeverity.Major,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "LBY-03",
                "MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect.NCharacterSelectScreen",
                "InitializeMultiplayerAsHost",
                new[] { "MegaCrit.Sts2.Core.Multiplayer.Game.INetGameService", "System.Int32" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "LBY-04",
                "MegaCrit.Sts2.Core.Nodes.Screens.CharacterSelect.NCharacterSelectButton",
                "OnRemotePlayerSelected",
                null,
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "LBY-05",
                "MegaCrit.Sts2.Core.Multiplayer.Game.Lobby.StartRunLobby",
                "SetLocalCharacter",
                new[] { "MegaCrit.Sts2.Core.Models.CharacterModel", "System.Boolean" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "LBY-06",
                "MegaCrit.Sts2.Core.Multiplayer.Game.Lobby.StartRunLobby",
                "SetReady",
                new[] { "System.Boolean" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "NET-03",
                "MegaCrit.Sts2.Core.Platform.PlatformUtil",
                "GetPlayerName",
                new[] { "MegaCrit.Sts2.Core.Platform.PlatformType", "System.UInt64" },
                PatchKind.Postfix,
                PatchSeverity.Major,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "NET-03C",
                "MegaCrit.Sts2.Core.Platform.Null.NullPlatformUtilStrategy",
                "GetPlayerName",
                new[] { "System.UInt64" },
                PatchKind.Postfix,
                PatchSeverity.Major,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "NET-04A",
                "MegaCrit.Sts2.Core.Nodes.Multiplayer.NRemoteMouseCursorContainer",
                "AddCursor",
                new[] { "System.UInt64" },
                PatchKind.Prefix,
                PatchSeverity.Optional,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "NET-04B",
                "MegaCrit.Sts2.Core.Nodes.Multiplayer.NMultiplayerPlayerIntentHandler",
                "Create",
                new[] { "MegaCrit.Sts2.Core.Entities.Players.Player" },
                PatchKind.Prefix,
                PatchSeverity.Optional,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-02",
                "MegaCrit.Sts2.Core.GameActions.EndPlayerTurnAction",
                "ExecuteAction",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-02B",
                "MegaCrit.Sts2.Core.GameActions.ReadyToBeginEnemyTurnAction",
                "ExecuteAction",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-05",
                "MegaCrit.Sts2.Core.Nodes.Combat.NPlayerHand",
                "StartCardPlay",
                new[] { "MegaCrit.Sts2.Core.Nodes.Cards.Holders.NHandCardHolder", "System.Boolean" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-06",
                "MegaCrit.Sts2.Core.Nodes.Combat.NPlayerHand",
                "Add",
                new[] { "MegaCrit.Sts2.Core.Nodes.Cards.NCard", "System.Int32" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-07",
                "MegaCrit.Sts2.Core.Nodes.Combat.NCombatUi",
                "Activate",
                new[] { "MegaCrit.Sts2.Core.Combat.CombatState" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-10A",
                "MegaCrit.Sts2.Core.Nodes.Combat.NCreatureStateDisplay",
                "AnimateOut",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Major,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-10B",
                "MegaCrit.Sts2.Core.Nodes.Combat.NCreatureStateDisplay",
                "HideNameplate",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Major,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-11",
                "MegaCrit.Sts2.Core.Nodes.Combat.NCreature",
                "_Ready",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Major,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "CMB-09",
                "MegaCrit.Sts2.Core.Nodes.CommonUi.NTopBar",
                "Initialize",
                new[] { "MegaCrit.Sts2.Core.Runs.IRunState" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "SEL-01",
                "MegaCrit.Sts2.Core.Commands.CardSelectCmd",
                "ShouldSelectLocalCard",
                new[] { "MegaCrit.Sts2.Core.Entities.Players.Player" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "SEL-03A",
                "MegaCrit.Sts2.Core.GameActions.Multiplayer.HookPlayerChoiceContext",
                "SignalPlayerChoiceBegun",
                new[] { "MegaCrit.Sts2.Core.Entities.Players.Player", "MegaCrit.Sts2.Core.Entities.Multiplayer.PlayerChoiceOptions" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "SEL-03B",
                "MegaCrit.Sts2.Core.GameActions.Multiplayer.HookPlayerChoiceContext",
                "SignalPlayerChoiceEnded",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "SEL-03C",
                "MegaCrit.Sts2.Core.GameActions.Multiplayer.GameActionPlayerChoiceContext",
                "SignalPlayerChoiceEnded",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "RWD-01",
                "MegaCrit.Sts2.Core.Rewards.RewardsSet",
                "GenerateWithoutOffering",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "RWD-02",
                "MegaCrit.Sts2.Core.Rewards.RewardsSet",
                "Offer",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "RWD-03A",
                "MegaCrit.Sts2.Core.Nodes.Rewards.NRewardButton",
                "_Ready",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "RWD-03B",
                "MegaCrit.Sts2.Core.Nodes.Rewards.NRewardButton",
                "OnRelease",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "RWD-05",
                "MegaCrit.Sts2.Core.Multiplayer.Game.RewardsSetSynchronizer",
                "SelectLocalReward",
                new[] { "MegaCrit.Sts2.Core.Rewards.Reward" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "MAP-01",
                "MegaCrit.Sts2.Core.Multiplayer.Game.MapSelectionSynchronizer",
                "OnLocalPlayerVotedFor",
                new[] { "MegaCrit.Sts2.Core.Map.MapCoord" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "MAP-02",
                "MegaCrit.Sts2.Core.Multiplayer.Game.ActChangeSynchronizer",
                "SetLocalPlayerReady",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "MAP-04",
                "MegaCrit.Sts2.Core.Multiplayer.Game.MapSelectionSynchronizer",
                "BeforeBeginningMoveToNewMapCoord",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Major,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "EVT-01A",
                "MegaCrit.Sts2.Core.Multiplayer.Game.EventSynchronizer",
                "BeginEvent",
                null,
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "EVT-01B",
                "MegaCrit.Sts2.Core.Multiplayer.Game.EventSynchronizer",
                "ChooseLocalOption",
                new[] { "System.Int32" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "EVT-02",
                "MegaCrit.Sts2.Core.Nodes.Rooms.NEventRoom",
                "_Ready",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "RST-01A",
                "MegaCrit.Sts2.Core.Multiplayer.Game.RestSiteSynchronizer",
                "BeginRestSite",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "RST-01B",
                "MegaCrit.Sts2.Core.Multiplayer.Game.RestSiteSynchronizer",
                "ChooseLocalOption",
                new[] { "System.Int32" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "RST-02",
                "MegaCrit.Sts2.Core.Nodes.Rooms.NRestSiteRoom",
                "_Ready",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Major,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "TRS-01A",
                "MegaCrit.Sts2.Core.Multiplayer.Game.TreasureRoomRelicSynchronizer",
                "BeginRelicPicking",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "TRS-01B",
                "MegaCrit.Sts2.Core.Multiplayer.Game.TreasureRoomRelicSynchronizer",
                "PickRelicLocally",
                new[] { "System.Nullable`1[System.Int32]" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "TRS-01C",
                "MegaCrit.Sts2.Core.Multiplayer.Game.TreasureRoomRelicSynchronizer",
                "OnRoomExited",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Major,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "SHP-01",
                "MegaCrit.Sts2.Core.Nodes.Screens.Shops.NMerchantInventory",
                "Initialize",
                new[] { "MegaCrit.Sts2.Core.Entities.Merchant.MerchantInventory", "MegaCrit.Sts2.Core.Entities.Merchant.MerchantDialogueSet" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "SAV-01",
                "MegaCrit.Sts2.Core.Saves.SaveManager",
                "SaveRun",
                new[] { "MegaCrit.Sts2.Core.Rooms.AbstractRoom", "System.Boolean" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "SAV-02A",
                "MegaCrit.Sts2.Core.Nodes.Screens.MainMenu.NMultiplayerSubmenu",
                "StartHost",
                new[] { "MegaCrit.Sts2.Core.Saves.SerializableRun" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "SAV-02B",
                "MegaCrit.Sts2.Core.Multiplayer.Game.Lobby.LoadRunLobby",
                "SetReady",
                new[] { "System.Boolean" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M2,
                "v0.114.0"),
            new PatchTarget(
                "CMB-14",
                "MegaCrit.Sts2.Core.GameActions.UsePotionAction",
                "ExecuteAction",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Major,
                PatchMilestone.M3,
                "v0.114.0"),
            new PatchTarget(
                "SEL-05",
                "MegaCrit.Sts2.Core.Commands.RelicSelectCmd",
                "ShouldSelectLocalRelic",
                new[] { "MegaCrit.Sts2.Core.Entities.Players.Player" },
                PatchKind.Prefix,
                PatchSeverity.Major,
                PatchMilestone.M3,
                "v0.114.0"),
            new PatchTarget(
                "RWD-06",
                "MegaCrit.Sts2.Core.Nodes.Screens.NRewardsScreen",
                "_Ready",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Optional,
                PatchMilestone.M3,
                "v0.114.0"),
            new PatchTarget(
                "RWD-07",
                "MegaCrit.Sts2.Core.Rooms.CombatRoom",
                "OfferRoomEndRewards",
                System.Array.Empty<string>(),
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M3,
                "v0.114.0"),
            new PatchTarget(
                "RWD-08A",
                "MegaCrit.Sts2.Core.Nodes.Screens.NRewardsScreen",
                "ShowScreen",
                new[]
                {
                    "MegaCrit.Sts2.Core.Rewards.RewardsSet",
                    "System.Boolean",
                    "MegaCrit.Sts2.Core.Runs.IRunState",
                },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M3,
                "v0.114.0"),
            new PatchTarget(
                "RWD-08B",
                "MegaCrit.Sts2.Core.Nodes.Screens.NRewardsScreen",
                "OnProceedButtonPressed",
                new[] { "MegaCrit.Sts2.Core.Nodes.GodotExtensions.NButton" },
                PatchKind.Prefix,
                PatchSeverity.Major,
                PatchMilestone.M3,
                "v0.114.0"),
            new PatchTarget(
                "SAV-03",
                "MegaCrit.Sts2.Core.Nodes.Screens.PauseMenu.NPauseMenu",
                "OnSaveAndQuitButtonPressed",
                new[] { "MegaCrit.Sts2.Core.Nodes.GodotExtensions.NButton" },
                PatchKind.Prefix,
                PatchSeverity.Major,
                PatchMilestone.M3,
                "v0.114.0"),
            new PatchTarget(
                "SAV-04",
                "MegaCrit.Sts2.Core.Runs.RunManager",
                "CleanUp",
                new[] { "System.Boolean" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "UIX-01A",
                "MegaCrit.Sts2.Core.Nodes.Screens.Overlays.NOverlayStack",
                "Push",
                new[] { "MegaCrit.Sts2.Core.Nodes.Screens.Overlays.IOverlayScreen" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "UIX-01B",
                "MegaCrit.Sts2.Core.Nodes.Screens.Overlays.NOverlayStack",
                "Remove",
                new[] { "MegaCrit.Sts2.Core.Nodes.Screens.Overlays.IOverlayScreen" },
                PatchKind.Postfix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
            new PatchTarget(
                "UIX-02A",
                "MegaCrit.Sts2.Core.Nodes.Screens.Settings.NInputSettingsPanel",
                "_Ready",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Major,
                PatchMilestone.M4,
                "v0.114.0"),
            new PatchTarget(
                "UIX-02B",
                "MegaCrit.Sts2.Core.Nodes.Screens.Settings.NSettingsScreen",
                "_Ready",
                System.Array.Empty<string>(),
                PatchKind.Postfix,
                PatchSeverity.Major,
                PatchMilestone.M4,
                "v0.114.0"),
            new PatchTarget(
                "INP-01",
                "MegaCrit.Sts2.Core.Nodes.NGame",
                "_Input",
                new[] { "Godot.InputEvent" },
                PatchKind.Prefix,
                PatchSeverity.Critical,
                PatchMilestone.M1,
                "v0.114.0"),
        };

        All = list;
        foreach (PatchTarget target in list)
        {
            ByKey[target.Key] = target;
        }
    }

    public static bool TryGet(string key, out PatchTarget? target) => ByKey.TryGetValue(key, out target);

    /// <summary>
    /// Resolves a registered patch target for use inside Harmony TargetMethod().
    /// Returns null when disabled by config or missing from the current game assembly.
    /// </summary>
    public static MethodBase? Resolve(string key, IMemberResolver? resolver = null)
    {
        if (!SoloConfig.Current.IsPatchEnabled(key))
        {
            SoloLog.Info($"Patch target {key} disabled by config toggle.");
            return null;
        }

        if (!ByKey.TryGetValue(key, out PatchTarget? target) || target == null)
        {
            SoloLog.Warn($"Patch target {key} is not registered in PatchTargets.");
            return null;
        }

        IMemberResolver activeResolver = resolver ?? new HarmonyMemberResolver();
        MethodBase? method = activeResolver.ResolveMethod(target.TypeName, target.MemberName, target.ParamTypeNames);
        if (method == null)
        {
            SoloLog.Warn($"Patch target {key} ({target.TypeName}.{target.MemberName}) could not be resolved; skipping.");
        }

        return method;
    }
}
