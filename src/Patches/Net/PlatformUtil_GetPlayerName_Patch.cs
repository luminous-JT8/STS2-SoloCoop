using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Platform;
using SoloCoop.Core;
using SoloCoop.Runtime.Session;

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

        if (SoloSession.Slots.ByNetId(playerId) == null)
        {
            return null;
        }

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
