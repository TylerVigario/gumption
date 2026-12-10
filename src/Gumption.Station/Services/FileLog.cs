using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.Services;

/// <summary>
/// Gumption's own log: what it did and what went wrong, one file a day in a <c>logs</c>
/// folder beside this machine's settings, so <c>C:\ProgramData\Gumption\logs</c>. A
/// site's print log usually sits in the same folder. Read on a visit, or sent from one.
/// </summary>
/// <remarks>
/// Written line by line, the file opened and closed each time, so another Gumption on the
/// same computer can write to it too and a crash loses nothing already logged. A line
/// that cannot be written is dropped: the log must never stop a print. How much is logged
/// is the standard <c>Logging:LogLevel</c> setting, Information unless a command line says
/// otherwise, such as <c>--Logging:LogLevel:Default=Debug</c>.
/// </remarks>
public sealed partial class FileLog(string folder, TimeProvider clock) : ILoggerProvider
{
    /// <summary>
    /// How long a day's file is kept. A day's log is a few kilobytes, and a fault found on a
    /// visit may have started weeks before it, so a season of them is kept.
    /// </summary>
    public const int KeepDays = 90;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private readonly Lock _gate = new();

    public string Folder => folder;

    /// <summary>Today's file.</summary>
    public string Today => FileFor(clock.GetLocalNow());

    public ILogger CreateLogger(string categoryName) => new Category(this, categoryName);

    /// <summary>Deletes the days' files older than <see cref="KeepDays"/>; nothing else in the folder.</summary>
    public void Prune()
    {
        DateOnly oldest = DateOnly.FromDateTime(clock.GetLocalNow().DateTime).AddDays(-KeepDays);
        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, "gumption-*.log"))
            {
                Match day = DayFile().Match(Path.GetFileName(file));
                if (day.Success &&
                    DateOnly.TryParseExact(day.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date) &&
                    date < oldest)
                {
                    File.Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Old logs left in place are no reason to stop.
        }
    }

    public void Dispose()
    {
    }

    private string FileFor(DateTimeOffset when) =>
        Path.Combine(folder, $"gumption-{when.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.log");

    private void Write(LogLevel level, string category, string message, Exception? exception)
    {
        DateTimeOffset now = clock.GetLocalNow();
        var text = new StringBuilder()
            .Append(now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture))
            .Append("  ").Append(Name(level))
            .Append("  ").Append(category)
            .Append("  ").Append(Indented(message));
        if (exception is not null)
        {
            text.Append("\r\n    ").Append(Indented(exception.ToString()));
        }

        text.Append("\r\n");

        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(folder);
                using var file = new FileStream(FileFor(now), FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
                byte[] bytes = Utf8.GetBytes(text.ToString());
                file.Write(bytes);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Dropped: see the remarks.
            }
        }
    }

    private static string Indented(string text) => text.ReplaceLineEndings("\r\n    ");

    private static string Name(LogLevel level) => level switch
    {
        LogLevel.Trace => "trace",
        LogLevel.Debug => "debug",
        LogLevel.Information => "info ",
        LogLevel.Warning => "WARN ",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "CRASH",
        _ => "     ",
    };

    [GeneratedRegex(@"^gumption-(\d{4}-\d{2}-\d{2})\.log$", RegexOptions.CultureInvariant)]
    private static partial Regex DayFile();

    private sealed class Category(FileLog log, string name) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                log.Write(logLevel, name, formatter(state, exception), exception);
            }
        }
    }
}
