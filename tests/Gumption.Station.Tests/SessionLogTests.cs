using Gumption.Configuration;
using Gumption.Station.Services;
using Gumption.Tests;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// What the station writes to its log as it loads. The log is what a technician reads from
/// somewhere else, so it says what is wrong, not only that something is.
/// </summary>
public sealed class SessionLogTests
{
    [Fact]
    public void AConfigurationThatDoesNotLoadIsLoggedWithEachErrorInWords()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        string design = Path.Combine(site, "designs", "templates", "product-4x6.json");
        string json = File.ReadAllText(design);
        // The net weight's face, written as one family string: the mistake WPF reads as
        // Arial's bold face, which a regulated zone refuses (D16).
        const string Bold = "{ \"family\": \"Noto Sans\", \"weight\": \"Bold\", \"source\": \"gumption\" }";
        int weight = json.IndexOf("\"id\": \"weight\"", StringComparison.Ordinal);
        int face = json.IndexOf(Bold, weight, StringComparison.Ordinal);
        Assert.True(weight >= 0 && face >= 0, "the starter's design has no net weight in bold to break");
        File.WriteAllText(design, string.Concat(json.AsSpan(0, face), "{ \"family\": \"Arial Bold\" }", json.AsSpan(face + Bold.Length)));

        var log = new RecordingLogger<LabelSession>();
        string settings = Path.Combine(Directory.CreateDirectory(temp.File("station")).FullName, "settings.json");
        var options = Microsoft.Extensions.Options.Options.Create(new LabelAppOptions { Settings = settings, Config = Path.Combine(site, "gumption.jsonc") });
        var session = new LabelSession(options, log, new TestClock(DateTimeOffset.UtcNow));

        session.Load();

        ConfigIssue error = Assert.Single(session.Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Contains("there is no family \"Arial Bold\"", error.Message, StringComparison.Ordinal);
        Assert.Contains((LogLevel.Error, $"Configuration error at {error.Where}: {error.Message}"), log.Entries);
    }

    [Fact]
    public void AStationTheConfigurationLacksIsLoggedInWords()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        var log = new RecordingLogger<LabelSession>();
        string settings = Path.Combine(Directory.CreateDirectory(temp.File("station")).FullName, "settings.json");
        new LocalSettings { Station = "gone" }.Save(settings);
        var options = Microsoft.Extensions.Options.Options.Create(new LabelAppOptions { Settings = settings, Config = Path.Combine(site, "gumption.jsonc") });
        var session = new LabelSession(options, log, new TestClock(DateTimeOffset.UtcNow));

        session.Load();

        Assert.Contains((LogLevel.Error, "Configuration error at station: no station \"gone\" in the configuration; choose this computer's station in Settings"), log.Entries);
    }
}

/// <summary>A logger that keeps what is written to it, as the log file would read.</summary>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    public List<(LogLevel Level, string Message)> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Entries.Add((logLevel, formatter(state, exception)));
}
