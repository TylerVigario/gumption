using Gumption.Station.Services;
using Gumption.Tests;
using Microsoft.Extensions.Logging;
using Serilog;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Gumption's own log as App sets it up: a file a day, kept for a season, shared, never in the way of a print.</summary>
public sealed class GumptionLogTests
{
    [Fact]
    public void WhatGoesWrongIsWrittenToTheDaysFileWithItsError()
    {
        using var temp = new TempFolder();
        string folder = temp.File("logs");

        using (ILoggerFactory factory = LoggerFactory.Create(b => b.AddSerilog(GumptionLog.Create(folder), dispose: true)))
        {
            Microsoft.Extensions.Logging.ILogger logger = factory.CreateLogger("Gumption.Station.Test");
            logger.LogInformation("Station {Station}: {Count} products", "label-station", 4);
            logger.LogError(new InvalidOperationException("the printer went away"), "Print failed for {Code}", "100001");
        }

        string[] lines = File.ReadAllLines(GumptionLog.FileFor(folder, DateTime.Now));
        Assert.EndsWith("  INF  Gumption.Station.Test  Station label-station: 4 products", lines[0], StringComparison.Ordinal);
        Assert.EndsWith("  ERR  Gumption.Station.Test  Print failed for 100001", lines[1], StringComparison.Ordinal);
        Assert.Equal("System.InvalidOperationException: the printer went away", lines[2]);
        Assert.Matches(@"^\d{4}-\d\d-\d\d \d\d:\d\d:\d\d\.\d{3} [+-]\d\d:\d\d  ", lines[0]);
    }

    [Theory]
    [InlineData(LogLevel.Information, new[] { "INF", "WRN" })]
    [InlineData(LogLevel.Debug, new[] { "DBG", "INF", "WRN" })]
    [InlineData(LogLevel.Warning, new[] { "WRN" })]
    public void HowMuchIsLoggedIsTheStandardSetting(LogLevel least, string[] written)
    {
        using var temp = new TempFolder();
        string folder = temp.File("logs");

        using (ILoggerFactory factory = LoggerFactory.Create(b => b.AddSerilog(GumptionLog.Create(folder, least), dispose: true)))
        {
            Microsoft.Extensions.Logging.ILogger logger = factory.CreateLogger("Gumption.Station.Test");
            logger.LogDebug("detail");
            logger.LogInformation("what happened");
            logger.LogWarning("what needs a look");
        }

        Assert.Equal(written, File.ReadAllLines(GumptionLog.FileFor(folder, DateTime.Now)).Select(line => line.Split("  ")[1]));
    }

    [Fact]
    public void TwoGumptionsOnOneComputerBothWriteToTheDaysFile()
    {
        using var temp = new TempFolder();
        string folder = temp.File("logs");
        using Serilog.Core.Logger station = GumptionLog.Create(folder);
        using Serilog.Core.Logger desk = GumptionLog.Create(folder);

        Parallel.For(0, 400, i => (i % 2 == 0 ? station : desk).Information("line {Number}", i));
        station.Dispose();
        desk.Dispose();

        string[] lines = File.ReadAllLines(GumptionLog.FileFor(folder, DateTime.Now));
        Assert.Equal(400, lines.Length);
        Assert.All(lines, line => Assert.Matches(@"  INF    line \d+$", line));
        Assert.Equal(400, lines.Select(line => line[(line.LastIndexOf(' ') + 1)..]).Distinct().Count());
    }

    [Fact]
    public void OnlyItsOwnDaysPastKeepingAreDeleted()
    {
        using var temp = new TempFolder();
        string folder = Directory.CreateDirectory(temp.File("logs")).FullName;
        DateTime today = DateTime.Now.Date;
        string[] old = [GumptionLog.FileFor(folder, today - GumptionLog.Kept - TimeSpan.FromDays(2)), GumptionLog.FileFor(folder, today.AddDays(-400))];
        string[] kept = [GumptionLog.FileFor(folder, today.AddDays(-30)), Path.Combine(folder, "prints.csv"), Path.Combine(folder, "gumption-notes.log")];
        foreach (string file in old.Concat(kept))
        {
            File.WriteAllText(file, "x");
        }

        using (Serilog.Core.Logger log = GumptionLog.Create(folder))
        {
            log.Information("a new day");
        }

        Assert.All(old, file => Assert.False(File.Exists(file), file));
        Assert.All(kept, file => Assert.True(File.Exists(file), file));
    }

    [Fact]
    public void ALogThatCannotBeWrittenStopsNothing()
    {
        using var temp = new TempFolder();
        string notAFolder = temp.File("logs");
        File.WriteAllText(notAFolder, "a file where the folder would go");

        using ILoggerFactory factory = LoggerFactory.Create(b => b.AddSerilog(GumptionLog.Create(notAFolder), dispose: true));
        factory.CreateLogger("Gumption.Station.Test").LogError(new IOException("disk full"), "Print failed");
    }
}
