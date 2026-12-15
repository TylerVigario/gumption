using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The Settings screen's Printer section offers each printer language Gumption encodes,
/// and keeps darkness and speed within the chosen language's range.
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
    public void EveryLanguageIsOffered()
    {
        using var temp = new TempFolder();
        SettingsViewModel settings = Settings(temp);

        Assert.Equal(["Detect", "SBPL", "ZPL", "EPL", "TSPL", "DPL", "EZPL"], settings.Languages.Select(l => l.Label));
        Assert.All(settings.Languages, l => Assert.True(l.Enabled, $"{l.Label} is greyed out"));
    }

    [Theory]
    [InlineData(PrinterLanguage.Ezpl, "19", "7")]
    [InlineData(PrinterLanguage.Dpl, "30", "20")]
    public void DarknessAndSpeedStopAtTheLanguagesTop(PrinterLanguage language, string darkness, string speed)
    {
        using var temp = new TempFolder();
        SettingsViewModel settings = Settings(temp);
        settings.Language = language;

        for (int i = 0; i < 40; i++)
        {
            settings.DarknessCommand.Execute("+");
            settings.SpeedCommand.Execute("+");
        }

        Assert.Equal(darkness, settings.DarknessText);
        Assert.Equal(speed, settings.SpeedText);
    }
}
