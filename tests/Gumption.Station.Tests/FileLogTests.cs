using System.Globalization;
using Gumption.Station.Services;
using Gumption.Tests;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Gumption's own log: a file a day, kept for a season, never in the way of a print.</summary>
public sealed class FileLogTests
{
    [Fact]
    public void WhatGoesWrongIsWrittenToTheDaysFileWithItsError()
    {
        using var temp = new TempFolder();
        var clock = new TestClock(new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero));
        var log = new FileLog(temp.File("logs"), clock);
        ILogger logger = log.CreateLogger("Gumption.Station.Test");

        logger.LogInformation("Station {Station}: {Count} products", "label-station", 4);
        logger.LogError(new InvalidOperationException("the printer went away"), "Print failed for {Code}", "100001");

        string[] lines = File.ReadAllLines(log.Today);
        Assert.EndsWith("info   Gumption.Station.Test  Station label-station: 4 products", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("ERROR  Gumption.Station.Test  Print failed for 100001", lines[1], StringComparison.Ordinal);
        Assert.Equal("    System.InvalidOperationException: the printer went away", lines[2]);
        Assert.StartsWith(clock.GetLocalNow().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), lines[0], StringComparison.Ordinal);

        clock.Now += TimeSpan.FromDays(1);
        logger.LogWarning("the next day");
        Assert.Single(File.ReadAllLines(log.Today));
        Assert.Equal(2, Directory.GetFiles(log.Folder).Length);
    }

    [Fact]
    public void OnlyItsOwnDaysPastKeepingAreDeleted()
    {
        using var temp = new TempFolder();
        var clock = new TestClock(new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero));
        string folder = Directory.CreateDirectory(temp.File("logs")).FullName;
        DateTime today = clock.GetLocalNow().Date;
        string Day(int daysAgo) => Path.Combine(folder, $"gumption-{today.AddDays(-daysAgo):yyyy-MM-dd}.log");
        string[] old = [Day(FileLog.KeepDays + 1), Day(400)];
        string[] kept = [Day(FileLog.KeepDays), Day(1), Path.Combine(folder, "prints.csv"), Path.Combine(folder, "gumption-notes.log")];
        foreach (string file in old.Concat(kept))
        {
            File.WriteAllText(file, "x");
        }

        new FileLog(folder, clock).Prune();

        Assert.All(old, file => Assert.False(File.Exists(file), file));
        Assert.All(kept, file => Assert.True(File.Exists(file), file));
    }

    [Fact]
    public void ALogThatCannotBeWrittenStopsNothing()
    {
        using var temp = new TempFolder();
        string notAFolder = temp.File("logs");
        File.WriteAllText(notAFolder, "a file where the folder would go");
        var log = new FileLog(notAFolder, new TestClock(DateTimeOffset.UnixEpoch));

        log.CreateLogger("Gumption.Station.Test").LogError(new IOException("disk full"), "Print failed");
        log.Prune();
    }
}
