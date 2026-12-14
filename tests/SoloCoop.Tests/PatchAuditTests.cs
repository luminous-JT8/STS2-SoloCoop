using System;
using System.Collections.Generic;
using System.Reflection;
using SoloCoop.Core;
using Xunit;

namespace SoloCoop.Tests;

[Collection("SoloCoopStaticState")]
public sealed class PatchAuditTests
{
    private sealed class FakeResolver : IMemberResolver
    {
        private readonly HashSet<string> _existing;

        public FakeResolver(params string[] existing)
        {
            _existing = new HashSet<string>(existing, StringComparer.Ordinal);
        }

        public MethodBase? ResolveMethod(string typeName, string memberName, string[]? paramTypeNames)
        {
            string key = $"{typeName}.{memberName}";
            return _existing.Contains(key) ? typeof(object).GetMethod(nameof(object.ToString)) : null;
        }
    }

    [Fact]
    public void Run_MarksCriticalNotOk_WhenEnabledCriticalTargetIsMissing()
    {
        List<string> logs = new();
        SoloLog.SetSink(logs.Add);
        try
        {
            List<PatchTarget> targets = new()
            {
                new PatchTarget("T-1", "TypeA", "Exists", null, PatchKind.Postfix, PatchSeverity.Critical, PatchMilestone.M1, "v0.114.0"),
                new PatchTarget("T-2", "TypeB", "Missing", null, PatchKind.Prefix, PatchSeverity.Critical, PatchMilestone.M1, "v0.114.0"),
                new PatchTarget("T-3", "TypeC", "MissingOpt", null, PatchKind.Postfix, PatchSeverity.Optional, PatchMilestone.M3, "v0.114.0"),
            };

            AuditReport report = PatchAudit.Run(targets, new FakeResolver("TypeA.Exists"), new SoloConfigData());

            Assert.Equal(3, report.Total);
            Assert.Equal(1, report.ResolvedCount);
            Assert.Equal(2, report.MissingCount);
            Assert.False(report.CriticalOk);
            Assert.Contains("T-2", report.MissingKeys);
            Assert.Contains("T-3", report.MissingKeys);
            Assert.Contains(logs, l => l.Contains("MISSING key=T-2"));
        }
        finally
        {
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void Run_RemainsCriticalOk_WhenOnlyOptionalOrDisabledTargetsAreMissing()
    {
        SoloLog.SetSink(_ => { });
        try
        {
            SoloConfigData cfg = new();
            cfg.Toggles["T-2"] = false;

            List<PatchTarget> targets = new()
            {
                new PatchTarget("T-1", "TypeA", "Exists", null, PatchKind.Postfix, PatchSeverity.Critical, PatchMilestone.M1, "v0.114.0"),
                new PatchTarget("T-2", "TypeB", "Missing", null, PatchKind.Prefix, PatchSeverity.Critical, PatchMilestone.M1, "v0.114.0"),
                new PatchTarget("T-3", "TypeC", "MissingOpt", null, PatchKind.Postfix, PatchSeverity.Optional, PatchMilestone.M3, "v0.114.0"),
            };

            AuditReport report = PatchAudit.Run(targets, new FakeResolver("TypeA.Exists"), cfg);

            Assert.True(report.CriticalOk);
            Assert.Contains("T-2", report.DisabledKeys);
            Assert.Contains("T-3", report.MissingKeys);
        }
        finally
        {
            SoloLog.SetSink(null);
        }
    }

    [Fact]
    public void AllRegisteredTargets_ResolveAgainstInstalledSts2Assembly()
    {
        const string gameManagedDir = @"D:\Steam\steamapps\common\Slay the Spire 2\data_sts2_windows_x86_64";
        string sts2Path = System.IO.Path.Combine(gameManagedDir, "sts2.dll");
        if (!System.IO.File.Exists(sts2Path))
        {
            return;
        }

        ResolveEventHandler handler = (_, args) =>
        {
            string simpleName = new AssemblyName(args.Name).Name ?? string.Empty;
            string candidate = System.IO.Path.Combine(gameManagedDir, simpleName + ".dll");
            return System.IO.File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
        };

        AppDomain.CurrentDomain.AssemblyResolve += handler;
        SoloLog.SetSink(_ => { });
        try
        {
            _ = Assembly.LoadFrom(sts2Path);
            AuditReport report = PatchAudit.Run(PatchTargets.All, new HarmonyMemberResolver(), new SoloConfigData());

            Assert.True(report.CriticalOk, $"Missing critical targets: {string.Join(", ", report.MissingKeys)}");
            Assert.Empty(report.MissingKeys);
        }
        finally
        {
            AppDomain.CurrentDomain.AssemblyResolve -= handler;
            SoloLog.SetSink(null);
        }
    }
}
