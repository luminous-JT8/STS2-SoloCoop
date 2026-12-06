using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;

namespace SoloCoop.Core;

internal interface IMemberResolver
{
    MethodBase? ResolveMethod(string typeName, string memberName, string[]? paramTypeNames);
}

internal sealed class HarmonyMemberResolver : IMemberResolver
{
    public MethodBase? ResolveMethod(string typeName, string memberName, string[]? paramTypeNames)
    {
        Type? type = AccessTools.TypeByName(typeName);
        if (type == null)
        {
            return null;
        }

        Type[]? paramTypes = null;
        if (paramTypeNames != null)
        {
            paramTypes = new Type[paramTypeNames.Length];
            for (int i = 0; i < paramTypeNames.Length; i++)
            {
                Type? pt = AccessTools.TypeByName(paramTypeNames[i]);
                if (pt == null)
                {
                    return null;
                }

                paramTypes[i] = pt;
            }
        }

        if (memberName == ".ctor")
        {
            return AccessTools.Constructor(type, paramTypes);
        }

        return AccessTools.Method(type, memberName, paramTypes);
    }
}

internal sealed record AuditEntry(PatchTarget Target, bool Resolved, bool EnabledByConfig);

internal sealed class AuditReport
{
    private readonly List<AuditEntry> _entries;
    private readonly HashSet<string> _missingKeys;
    private readonly HashSet<string> _disabledKeys;

    public AuditReport(List<AuditEntry> entries)
    {
        _entries = entries;
        _missingKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _disabledKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        bool criticalOk = true;
        int resolved = 0;
        foreach (AuditEntry entry in entries)
        {
            if (!entry.EnabledByConfig)
            {
                _disabledKeys.Add(entry.Target.Key);
            }

            if (entry.Resolved)
            {
                resolved++;
            }
            else
            {
                _missingKeys.Add(entry.Target.Key);
                if (entry.Target.Severity == PatchSeverity.Critical && entry.EnabledByConfig)
                {
                    criticalOk = false;
                }
            }
        }

        ResolvedCount = resolved;
        MissingCount = entries.Count - resolved;
        CriticalOk = criticalOk;
    }

    public IReadOnlyList<AuditEntry> Entries => _entries;
    public int Total => _entries.Count;
    public int ResolvedCount { get; }
    public int MissingCount { get; }
    public bool CriticalOk { get; }
    public IReadOnlySet<string> MissingKeys => _missingKeys;
    public IReadOnlySet<string> DisabledKeys => _disabledKeys;
}

/// <summary>
/// Runs startup signature verification across all registered PatchTargets (Design Doc §3.0).
/// </summary>
internal static class PatchAudit
{
    public static AuditReport Run(
        IReadOnlyList<PatchTarget> targets,
        IMemberResolver resolver,
        SoloConfigData? config = null)
    {
        SoloConfigData activeConfig = config ?? SoloConfig.Current;
        List<AuditEntry> entries = new(targets.Count);

        foreach (PatchTarget target in targets)
        {
            bool enabled = activeConfig.IsPatchEnabled(target.Key);
            MethodBase? resolved = resolver.ResolveMethod(target.TypeName, target.MemberName, target.ParamTypeNames);
            bool ok = resolved != null;
            entries.Add(new AuditEntry(target, ok, enabled));

            if (ok)
            {
                SoloLog.Trace($"[Audit] OK key={target.Key} target={target.TypeName}.{target.MemberName} enabled={enabled}");
            }
            else
            {
                SoloLog.Warn(
                    $"[Audit] MISSING key={target.Key} severity={target.Severity} target={target.TypeName}.{target.MemberName} verified={target.VerifiedGameVersion}");
            }
        }

        return new AuditReport(entries);
    }
}
