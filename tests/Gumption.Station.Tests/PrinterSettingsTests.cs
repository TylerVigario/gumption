using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The Settings screen's Printer section offers each printer language Gumption encodes,
/// greys out one it does not yet, and keeps darkness and speed within the chosen
/// language's range.
/// </summary>
public sealed class PrinterSettingsTests
{
    private static SettingsViewModel Settings(TempFolder temp)
    {
        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(Repo.Root, "config", "gumption.jsonc"));
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return new SettingsViewModel(station.Session);
    }

    [Fact]
    public void EzplIsOfferedAndDplIsNotYet()
    {
        using var temp = new TempFolder();
        SettingsViewModel settings = Settings(temp);

        Assert.Equal(["Detect", "SBPL", "ZPL", "EPL", "TSPL", "DPL", "EZPL"], settings.Languages.Select(l => l.Label));
        Assert.Equal(["DPL"], settings.Languages.Where(l => !l.Enabled).Select(l => l.Label));
    }

    [Fact]
    public void EzplsDarknessStopsAt19AndItsSpeedAt1()
    {
        using var temp = new TempFolder();
        SettingsViewModel settings = Settings(temp);
        settings.Language = PrinterLanguage.Ezpl;

        for (int i = 0; i < 30; i++)
        {
            settings.DarknessCommand.Execute("+");
            settings.SpeedCommand.Execute("-");
        }

        Assert.Equal("19", settings.DarknessText);
        Assert.Equal("1", settings.SpeedText);
    }
}
