using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Platform;
using MegaCrit.Sts2.Core.Runs;
using SoloCoop.Core;
using SoloCoop.Runtime.Lobby;
using SoloCoop.Runtime.Session;
using SoloCoop.UI;

namespace SoloCoop.Patches.Net;

internal static class SoloPlayerNameResolver
{
    private static bool _resolving;
    private static string? _cachedLocalName;

    public static string? ResolveDisplayName(ulong playerId)
    {
        if (!SoloSession.IsActive || _resolving)
        {
            return null;
        }

        SlotInfo? slot = SoloSession.Slots.ByNetId(playerId);
        if (slot == null)
        {
            return null;
        }

        string badge = SlotTheme.GetBadge(slot.Index);
        string? charTitle = TryResolveCharacterTitle(playerId, slot.CharacterId);
        if (!string.IsNullOrWhiteSpace(charTitle))
        {
            return $"{badge} · {charTitle}";
        }

        string baseName = ResolveBaseLocalName();
        return $"{badge} · {baseName}";
    }

    private static string? TryResolveCharacterTitle(ulong playerId, string fallbackCharId)
    {
        try
        {
            Player? runPlayer = RunManager.Instance?.DebugOnlyGetState()?.GetPlayer(playerId);
            if (runPlayer?.Character?.Title != null)
            {
                string formatted = runPlayer.Character.Title.GetFormattedText();
                if (!string.IsNullOrWhiteSpace(formatted))
                {
                    return formatted;
                }
            }

            StartRunLobby? lobby = SoloLobbyCoordinator.ActiveLobby;
            if (lobby != null)
            {
                foreach (StartRunLobbyPlayer lp in lobby.Players)
                {
                    if (lp.id == playerId && lp.character?.Title != null)
                    {
                        string formatted = lp.character.Title.GetFormattedText();
                        if (!string.IsNullOrWhiteSpace(formatted))
                        {
                            return formatted;
                        }
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(fallbackCharId))
            {
                foreach (CharacterModel model in ModelDb.AllCharacters)
                {
                    if (string.Equals(model.Id.Entry, fallbackCharId, StringComparison.OrdinalIgnoreCase) && model.Title != null)
                    {
                        string formatted = model.Title.GetFormattedText();
                        if (!string.IsNullOrWhiteSpace(formatted))
                        {
                            return formatted;
                        }
                    }
                }
            }
        }
        catch
        {
            // 本地化尚未就绪时安全回退至玩家昵称
        }

        return null;
    }

    private static string ResolveBaseLocalName()
    {
        if (!string.IsNullOrWhiteSpace(_cachedLocalName))
        {
            return _cachedLocalName;
        }

        _resolving = true;
        try
        {
            PlatformType primary = PlatformUtil.PrimaryPlatform;
            if (primary != PlatformType.None && SoloSession.HostNetId != 0)
            {
                string name = PlatformUtil.GetPlayerName(primary, SoloSession.HostNetId);
                if (!string.IsNullOrWhiteSpace(name) && !ulong.TryParse(name, out _))
                {
                    _cachedLocalName = name;
                    return _cachedLocalName;
                }
            }
        }
        catch (Exception ex)
        {
            SoloLog.Warn($"Failed to resolve primary platform player name: {ex.Message}");
        }
        finally
        {
            _resolving = false;
        }

        string envUser = Environment.UserName;
        _cachedLocalName = string.IsNullOrWhiteSpace(envUser) ? "Player" : envUser;
        return _cachedLocalName;
    }

    public static void ResetCache() => _cachedLocalName = null;
}

/// <summary>
/// Purpose: Show the local player's real profile/Steam name for all local slots instead of raw numeric IDs.
/// Trigger: PlatformUtil.GetPlayerName(PlatformType, ulong)
/// Toggle: NET-03 | PatchTargets Key: NET-03
/// </summary>
[HarmonyPatch]
internal static class PlatformUtil_GetPlayerName_Patch
{
    private const string TargetKey = "NET-03";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(ulong playerId, ref string __result)
    {
        string? resolved = SoloPlayerNameResolver.ResolveDisplayName(playerId);
        if (!string.IsNullOrEmpty(resolved))
        {
            __result = resolved;
        }
    }
}

/// <summary>
/// 用途：统一拦截 GetPlayerNameRaw，确保大厅与左侧原版多人状态栏（MegaLabel）展示带 P1..P4 标识的角色名（NET-03B）。
/// </summary>
[HarmonyPatch]
internal static class PlatformUtil_GetPlayerNameRaw_Patch
{
    private const string TargetKey = "NET-03B";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(ulong playerId, ref string __result)
    {
        string? resolved = SoloPlayerNameResolver.ResolveDisplayName(playerId);
        if (!string.IsNullOrEmpty(resolved))
        {
            __result = resolved;
        }
    }
}

/// <summary>
/// Purpose: Show the local player's real profile/Steam name in NullPlatformUtilStrategy (cannot be JIT-inlined).
/// Trigger: NullPlatformUtilStrategy.GetPlayerName(ulong)
/// Toggle: NET-03C | PatchTargets Key: NET-03C
/// </summary>
[HarmonyPatch]
internal static class NullPlatformUtilStrategy_GetPlayerName_Patch
{
    private const string TargetKey = "NET-03C";

    private static MethodBase? TargetMethod() => PatchTargets.Resolve(TargetKey);

    private static void Postfix(ulong playerId, ref string __result)
    {
        string? resolved = SoloPlayerNameResolver.ResolveDisplayName(playerId);
        if (!string.IsNullOrEmpty(resolved))
        {
            __result = resolved;
        }
    }
}
