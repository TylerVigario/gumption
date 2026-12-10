using System.Globalization;
using Microsoft.Extensions.Logging;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Gumption.Station.Services;

/// <summary>
/// Gumption's own log: what it did and what went wrong, a file a day in a <c>logs</c>
/// folder beside this machine's settings, so <c>C:\ProgramData\Gumption\logs</c>. A site's
/// print log usually sits in the same folder. Read on a visit, or sent from one.
/// </summary>
/// <remarks>
/// <para>
/// Serilog's file sink behind the standard <c>ILogger</c>: .NET has no file logger of its
/// own, and Microsoft's documentation points to Serilog or NLog for one. The code logs
/// through <c>ILogger</c> as before, and only this class knows Serilog is there.
/// </para>
/// <para>
/// Shared, so a station and a Design screen opened alone on the same computer can both
/// write to the day's file. Not buffered, so a crash loses nothing already logged. A line
/// that cannot be written is dropped by Serilog, never thrown: the log must not stop a
/// print.
/// </para>
/// <para>
/// How much is logged is the standard setting, <c>Logging:LogLevel:Default</c>:
/// Information unless a command line says otherwise, such as
/// <c>--Logging:LogLevel:Default=Debug</c>. Serilog's provider asks .NET's logging to pass
/// it every level and filters for itself, so the setting is handed to Serilog here.
/// </para>
/// </remarks>
public static class GumptionLog
{
    /// <summary>The standard setting for how much is logged.</summary>
    public const string LevelSetting = "Logging:LogLevel:Default";

    /// <summary>
    /// How long a day's file is kept. A day's log is a few kilobytes, and a fault found on a
    /// visit may have started weeks before it, so a season of them is kept.
    /// </summary>
    public static readonly TimeSpan Kept = TimeSpan.FromDays(90);

    /// <summary>The line: when, how serious, which part of Gumption, what; an error's details beneath it.</summary>
    public const string Line = "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz}  {Level:u3}  {SourceContext}  {Message:lj}{NewLine}{Exception}";

    /// <summary>The log writing into <paramref name="folder"/>, from <paramref name="least"/> up. Disposed with the host's logging.</summary>
    public static Logger Create(string folder, LogLevel least = LogLevel.Information) => new LoggerConfiguration()
        .MinimumLevel.Is(least switch
        {
            LogLevel.Trace => LogEventLevel.Verbose,
            LogLevel.Debug => LogEventLevel.Debug,
            LogLevel.Information => LogEventLevel.Information,
            LogLevel.Warning => LogEventLevel.Warning,
            LogLevel.Error => LogEventLevel.Error,
            LogLevel.Critical => LogEventLevel.Fatal,
            _ => LevelAlias.Off,
        })
        .WriteTo.File(
            Path.Combine(folder, "gumption-.log"),
            outputTemplate: Line,
            formatProvider: CultureInfo.InvariantCulture,
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: null,
            retainedFileTimeLimit: Kept,
            shared: true)
        .CreateLogger();

    /// <summary>The day's file, as Serilog names it: <c>gumption-20261210.log</c>.</summary>
    public static string FileFor(string folder, DateTime day) =>
        Path.Combine(folder, $"gumption-{day.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.log");
}
