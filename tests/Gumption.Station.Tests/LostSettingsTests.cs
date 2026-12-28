using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A station whose own settings file is damaged (D62). Until 2026-12-28 it became the site's
/// default station, ready to print another store's products and prices, with no PIN.
/// </summary>
public sealed class LostSettingsTests
{
    [Fact]
    public void ADamagedFileIsPutBackAndTheStationStaysWhichItIs() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        TestStation station = South(temp);
        File.WriteAllText(station.SettingsPath, "\0\0\0\0");

        await station.View.LoadAsync();
        Assert.Equal((true, "south"), (station.Session.Ready, station.Session.Station?.Id));
        Assert.True(station.Session.Local.PinRequired(station.Session.Config!));
        Assert.Contains("; this computer's settings were damaged, and are put back from their copy", station.View.StatusMessage, StringComparison.Ordinal);

        await station.View.LoadAsync();
        Assert.DoesNotContain("damaged", station.View.StatusMessage, StringComparison.Ordinal); // said once
        Assert.NotNull(LocalSettings.Load(station.SettingsPath, out _).DatabasePassword);
    });

    /// <summary>With the copy gone too, nothing prints, and nothing can be saved over what is left.</summary>
    [Fact]
    public void ALostStationPrintsNothingAndSavesNothing() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        TestStation station = South(temp);
        var settings = new SettingsViewModel(station.Session); // open as it happens
        Lose(station);

        await station.View.LoadAsync();
        Assert.Equal((false, false, true, true, true), (station.Session.Ready, station.View.NeedsSetup, station.View.HasLoadErrors, station.View.SettingsLost, station.View.CanStartSettingsAgain));
        Assert.Equal("This computer's settings are lost. Nothing can print until it is set up again.", station.View.LoadErrorTitle);
        Assert.Equal(3, station.View.LoadErrors.Count);
        Assert.StartsWith("settings: This computer no longer knows what it is for", station.View.LoadErrors[0], StringComparison.Ordinal);
        Assert.StartsWith($"settings: {station.SettingsPath} is damaged: ", station.View.LoadErrors[1], StringComparison.Ordinal);
        Assert.Equal("settings: there is no copy of it in settings-kept.", station.View.LoadErrors[2]);

        Assert.False(settings.TrySave());
        Assert.StartsWith("Not saved: this computer's settings cannot be read, so they were not changed", settings.Status, StringComparison.Ordinal);
        DesignerViewModel design = station.Design();
        design.Start(null);
        Assert.Null(design.Config); // whose designs it would open is not known either
        Assert.Equal(3, design.Issues.Count);
        Assert.Equal("{ half", File.ReadAllText(station.SettingsPath));
    });

    /// <summary>
    /// Begun again, it is not the site's default station, though it could print as that at once:
    /// nothing prints until the setup has asked which station it is, wherever it is left.
    /// </summary>
    [Fact]
    public void ALostStationIsSetUpAgainBeforeItPrints() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        TestStation station = South(temp);
        Assert.Equal("north", station.Session.Config!.DefaultStation);
        Lose(station);
        await station.View.LoadAsync();

        station.Session.StartSettingsAgain();
        await station.View.LoadAsync();
        Assert.Equal((true, false, false), (station.View.NeedsSetup, station.Session.Ready, station.View.SettingsLost));
        Assert.StartsWith("This computer's settings were lost.", Assert.Single(station.View.SetupGaps), StringComparison.Ordinal);

        SetupViewModel setup = new(station.Session, station.Design());
        Assert.Null(setup.SelectedUse); // asked, not taken for a station's
        setup.SelectedUse = setup.Uses.Single(u => u.Use == ComputerUse.Print);
        await setup.NextCommand.ExecuteAsync(null);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal((SetupStep.Station, false), (setup.Step, station.Session.Ready));

        setup.Designer.SelectedStation = setup.Designer.Stations.Single(s => s.Id == "south");
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal((true, "south"), (station.Session.Ready, station.Session.Station?.Id));
        Assert.Null(LocalSettings.Load(station.SettingsPath, out _).SetUpAgain);
    });

    /// <summary>A station chosen in Settings before the setup is finished is still asked of the setup, which then lets it print.</summary>
    [Fact]
    public void AStationChosenInSettingsFirstIsNotStuck() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        TestStation station = South(temp);
        Lose(station);
        await station.View.LoadAsync();
        station.Session.StartSettingsAgain();
        await station.View.LoadAsync();

        var settings = new SettingsViewModel(station.Session);
        settings.SelectedStation = settings.Stations.Single(s => s.Id == "south");
        Assert.True(settings.TrySave(), settings.Status);
        await station.View.LoadAsync();
        Assert.True(station.View.NeedsSetup);

        SetupViewModel setup = new(station.Session, station.Design());
        setup.SelectedUse = setup.Uses.Single(u => u.Use == ComputerUse.Print);
        await setup.NextCommand.ExecuteAsync(null);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal((SetupStep.Station, "south"), (setup.Step, setup.Designer.SelectedStation?.Id));
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal((true, "south"), (station.Session.Ready, station.Session.Station?.Id));
    });

    /// <summary>A computer for designing says it too, still once what was published last has been fetched, and not on the next Reload.</summary>
    [Fact]
    public async Task TheDesignScreenAloneSaysTheFileWasPutBack()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation computer = TestStation.Following(temp.File("computer"), Sites.Folder(site.Share));
        await computer.View.LoadAsync(); // the copy of its settings is made as they are first read
        File.WriteAllText(computer.SettingsPath, string.Empty);

        DesignerViewModel design = computer.Design();
        design.StartAlone();
        await design.FetchAtStartAsync();
        Assert.True(design.IsShared); // still the shared setup, and not one of its own
        Assert.EndsWith("; this computer's settings were damaged, and are put back from their copy", design.Status, StringComparison.Ordinal);

        await design.ReloadAsync();
        Assert.DoesNotContain("damaged", design.Status, StringComparison.Ordinal);
    }

    /// <summary>A file another program holds, with no copy to read, may be sound: it is waited for, and not begun again.</summary>
    [Fact]
    public void AFileHeldByAnotherProgramIsWaitedFor() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        TestStation station = South(temp);
        File.Delete(LocalSettings.CopyOf(station.SettingsPath));
        using (new FileStream(station.SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            await station.View.LoadAsync();
            Assert.Equal((true, false), (station.View.SettingsLost, station.View.CanStartSettingsAgain));
            Assert.Equal("This computer's settings cannot be opened. Nothing can print until they can.", station.View.LoadErrorTitle);
        }

        await station.View.LoadAsync();
        Assert.Equal((true, "south"), (station.Session.Ready, station.Session.Station?.Id));
    });

    /// <summary>A computer that is the second of the site's stations, not its default, with a PIN and a database password.</summary>
    private static TestStation South(TempFolder temp)
    {
        TestStation station = new RunningStation(temp).Start().Station;
        LocalSettings settings = LocalSettings.Load(station.SettingsPath, out _);
        settings.Use = ComputerUse.Print;
        settings.Station = "south";
        settings.SettingsPin = LocalSettings.HashPin("1234");
        settings.DatabasePassword = SecretStore.Protect("correct horse", SecretUse.Database);
        settings.Save(station.SettingsPath);
        station.View.ReloadCommand.ExecuteAndWait();
        Assert.Equal((true, "south"), (station.Session.Ready, station.Session.Station?.Id));
        return station;
    }

    private static void Lose(TestStation station)
    {
        File.WriteAllText(station.SettingsPath, "{ half");
        File.Delete(LocalSettings.CopyOf(station.SettingsPath));
    }
}
