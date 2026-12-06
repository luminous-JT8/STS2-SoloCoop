using System;
using System.Reflection;
using HarmonyLib;
using MegaCrit.Sts2.Core.Modding;
using SoloCoop.Core;

namespace SoloCoop;

/// <summary>
/// Mod entry point discovered by Slay the Spire 2's ModManager via [ModInitializer].
/// Responsibilities: load config -> run startup PatchAudit -> apply Harmony patches.
/// </summary>
[ModInitializer(nameof(Init))]
public static class ModEntry
{
    public const string ModId = "SoloCoop";
    public const string ModVersion = "1.0.0";
    public const string HarmonyId = "com.solocoop.sts2";

    private static bool _initialized;
    private static Harmony? _harmony;

    internal static AuditReport? LastAuditReport { get; private set; }

    public static void Init()
    {
        if (_initialized)
        {
            SoloLog.Warn("ModEntry.Init called more than once; ignoring duplicate invocation.");
            return;
        }

        _initialized = true;
        SoloLog.Info($"loaded v{ModVersion}");

        try
        {
            SoloConfig.Load();
            SoloLog.TraceEnabled = SoloConfig.Current.EnableTraceLogging;

            AuditReport report = PatchAudit.Run(PatchTargets.All, new HarmonyMemberResolver());
            LastAuditReport = report;
            SoloLog.Event(
                "audit-summary",
                $"total={report.Total} ok={report.ResolvedCount} missing={report.MissingCount} criticalOk={report.CriticalOk}");

            _harmony = new Harmony(HarmonyId);
            _harmony.PatchAll(Assembly.GetExecutingAssembly());
            SoloLog.Info($"Harmony.PatchAll completed (criticalOk={report.CriticalOk}).");
        }
        catch (Exception ex)
        {
            SoloLog.Error("Fatal error during ModEntry.Init", ex);
        }
    }
}
