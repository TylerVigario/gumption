using Gumption.Configuration;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A computer whose station the site does not have (D14, D15): deleted on Stations, or left
/// behind when the computer starts to follow a shared site whose stations are named
/// otherwise, as a store's first computer is when it moves from the starter to its
/// business's site. It stops with an error, and its Settings open to choose another.
/// </summary>
public sealed class MissingStationTests
{
    [Fact]
    public void SettingsOpenToChooseAnotherAndKeepThisComputersPrinter()
    {
        using var temp = new TempFolder();
        string config = Path.Combine(new RunningStation(temp).Site, "gumption.jsonc");
        var printer = new PrinterProfile { Output = PrinterOutput.Png, OutputFolder = "pictures" };
        TestStation computer = TestStation.Own(temp.File("station"), config, new LocalSettings { Station = "station", Printer = printer });
        computer.View.Initialize();

        Assert.True(computer.View.HasLoadErrors);
        Assert.Contains("station: no station \"station\" in the configuration; choose this computer's station in Settings", computer.View.LoadErrors);
        Assert.NotNull(computer.Session.Config);
        Assert.Null(computer.Session.Station);

        // The station first offered is preselected, and this computer's printer is the one
        // shown: saved as it stands, the printer is not lost.
        var settings = new SettingsViewModel(computer.Session);
        Assert.Equal(("Station", "north"), (settings.Section, settings.SelectedStation?.Id));
        settings.SelectedStation = settings.Stations.Single(s => s.Id == "south");
        Assert.True(settings.TrySave(), settings.Status);
        computer.View.ShowSession();

        Assert.False(computer.View.HasLoadErrors, string.Join(Environment.NewLine, computer.View.LoadErrors));
        Assert.Equal("south", computer.Session.Station?.Id);
        LocalSettings saved = LocalSettings.Load(computer.SettingsPath, out _);
        Assert.Equal(("south", PrinterOutput.Png, "pictures"), (saved.Station, saved.Printer?.Output, saved.Printer?.OutputFolder));
    }

    [Fact]
    public void OneNamedOnTheCommandLineIsChangedThere()
    {
        using var temp = new TempFolder();
        string config = Path.Combine(new RunningStation(temp).Site, "gumption.jsonc");
        string settingsPath = Path.Combine(Directory.CreateDirectory(temp.File("station")).FullName, "settings.json");
        new LocalSettings { Station = "north" }.Save(settingsPath);
        var options = Microsoft.Extensions.Options.Options.Create(new LabelAppOptions { Settings = settingsPath, Config = config, Station = "gone" });
        var session = new LabelSession(options, NullLogger<LabelSession>.Instance, new TestClock(DateTimeOffset.UtcNow));

        session.Load();

        // Settings would choose a station the command line overrules, so they do not open.
        Assert.Null(session.Config);
        ConfigIssue issue = Assert.Single(session.Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Equal(("station", "no station \"gone\" in the configuration; --station names it, so start Gumption with one the configuration has, or without --station"), (issue.Where, issue.Message));
    }
}
