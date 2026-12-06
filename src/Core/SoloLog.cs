using System;

namespace SoloCoop.Core;

internal enum LogLevel
{
    Trace = 0,
    Info = 1,
    Warn = 2,
    Error = 3,
}

/// <summary>
/// Unified logging facade with [SoloCoop] prefix and structured event helpers.
/// Defaults to Godot GD.Print when running inside the game, and supports sink injection for unit tests.
/// </summary>
internal static class SoloLog
{
    private static Action<string>? _sink;
    private static bool _traceEnabled;

    public static bool TraceEnabled
    {
        get => _traceEnabled;
        set => _traceEnabled = value;
    }

    public static void SetSink(Action<string>? sink)
    {
        _sink = sink;
    }

    public static void Trace(string message)
    {
        if (!_traceEnabled)
        {
            return;
        }

        Write(LogLevel.Trace, message);
    }

    public static void Info(string message) => Write(LogLevel.Info, message);

    public static void Warn(string message) => Write(LogLevel.Warn, message);

    public static void Error(string message) => Write(LogLevel.Error, message);

    public static void Error(string message, Exception ex) => Write(LogLevel.Error, $"{message}: {ex}");

    /// <summary>
    /// Emits a structured event line: [SoloCoop][eventName] payload
    /// </summary>
    public static void Event(string eventName, string payload)
    {
        Write(LogLevel.Info, $"[{eventName}] {payload}");
    }

    private static void Write(LogLevel level, string message)
    {
        string prefix = level switch
        {
            LogLevel.Trace => "[SoloCoop][TRACE] ",
            LogLevel.Info => "[SoloCoop] ",
            LogLevel.Warn => "[SoloCoop][WARN] ",
            LogLevel.Error => "[SoloCoop][ERROR] ",
            _ => "[SoloCoop] ",
        };

        string line = prefix + message;
        Action<string>? customSink = _sink;
        if (customSink != null)
        {
            customSink(line);
            return;
        }

        WriteToHost(level, line);
    }

    private static void WriteToHost(LogLevel level, string line)
    {
        try
        {
            if (level == LogLevel.Error)
            {
                Godot.GD.PrintErr(line);
            }
            else
            {
                Godot.GD.Print(line);
            }
        }
        catch
        {
            Console.WriteLine(line);
        }
    }
}
