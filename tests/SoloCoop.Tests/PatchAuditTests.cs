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
}
