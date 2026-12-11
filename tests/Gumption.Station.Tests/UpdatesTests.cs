using System.Globalization;
using System.Xml.Linq;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Gumption's own updates (D11): it looks when it starts, if the site lets it and its
/// installer installed it; it offers what it finds on Settings; and it installs only when
/// asked, never in the middle of a print. The installation is a stand-in, so nothing here
/// touches Velopack or the network.
/// </summary>
public sealed class UpdatesTests
{
    private static string Screen(string file) => Path.Combine(Repo.Root, "src", "Gumption.Station", file);

    /// <summary>A station on a copy of the starter, with <paramref name="updates"/> as its site's <c>updates</c>, if given.</summary>
    private static TestStation Station(TempFolder temp, string? updates = null)
    {
        string site = Sites.CopyStarter(temp.File("site"));
        string config = Path.Combine(site, "gumption.jsonc");
        if (updates is not null)
        {
            string text = File.ReadAllText(config);
            File.WriteAllText(config, text.Replace("\"designFolder\": \"designs\",", $"\"designFolder\": \"designs\",\n  \"updates\": {updates},", StringComparison.Ordinal));
        }

        TestStation station = TestStation.Own(temp.File("station"), config);
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return station;
    }

    private static UpdatesViewModel Updates(TestStation station, StandInInstall install) =>
        new(install, station.Session, NullLogger<UpdatesViewModel>.Instance);

    private static string Time(TestStation station) => station.Clock.GetLocalNow().ToString("t", CultureInfo.CurrentCulture);

    [Fact]
    public async Task ACopyItsInstallerDidNotInstallNeverLooks()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        var install = new StandInInstall { Installed = false, Newer = "9.0.0" };
        UpdatesViewModel updates = Updates(station, install);

        await updates.CheckAsync();

        Assert.Empty(install.LookedIn);
        Assert.False(updates.CheckCommand.CanExecute(null));
        Assert.Null(updates.Newer);
        Assert.Equal("This copy of Gumption was not installed by its installer, so it does not update itself.", updates.Status);
    }

    [Fact]
    public async Task ASiteThatTurnsLookingOffIsNeverLookedFor()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "{ \"check\": false }");
        var install = new StandInInstall { Newer = "9.0.0" };
        UpdatesViewModel updates = Updates(station, install);

        await updates.CheckAsync();

        Assert.Empty(install.LookedIn);
        Assert.False(updates.CheckCommand.CanExecute(null));
        Assert.Contains("updates.check", updates.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ItLooksInGumptionsOwnReleasesUnlessTheSiteNamesASource()
    {
        using var temp = new TempFolder();
        var install = new StandInInstall();

        await Updates(Station(temp), install).CheckAsync();
        Assert.StartsWith("https://", BuildInfo.SourceUrl, StringComparison.Ordinal);
        Assert.Equal([BuildInfo.SourceUrl], install.LookedIn);

        install.LookedIn.Clear();
        using var other = new TempFolder();
        UpdatesViewModel updates = Updates(Station(other, @"{ ""source"": ""\\\\server\\releases\\gumption"" }"), install);
        await updates.CheckAsync();
        Assert.Equal([@"\\server\releases\gumption"], install.LookedIn);
        Assert.Equal(@"Looks in \\server\releases\gumption", updates.Where);
    }

    [Fact]
    public async Task NothingNewerIsSaidWithWhenItWasLooked()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        UpdatesViewModel updates = Updates(station, new StandInInstall());

        await updates.CheckAsync();

        Assert.Null(updates.Newer);
        Assert.False(updates.HasNewer);
        Assert.False(updates.InstallCommand.CanExecute(null));
        Assert.Equal($"This is the newest version, as of {Time(station)}.", updates.Status);
    }

    [Fact]
    public async Task ANewerVersionIsOfferedToInstall()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        UpdatesViewModel updates = Updates(station, new StandInInstall { Newer = "0.2.0" });

        await updates.CheckAsync();

        Assert.Equal("0.2.0", updates.Newer);
        Assert.True(updates.HasNewer);
        Assert.Equal("Install 0.2.0 and restart", updates.InstallText);
        Assert.True(updates.InstallCommand.CanExecute(null));
        Assert.Equal($"Gumption 0.2.0 is ready to install. It was found at {Time(station)}.", updates.Status);
    }

    [Fact]
    public async Task ASourceThatCannotBeReadIsSaidAndTheStationCarriesOn()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        UpdatesViewModel updates = Updates(station, new StandInInstall { Fails = new System.Net.Http.HttpRequestException("No such host is known.") });

        await updates.CheckAsync();

        Assert.Null(updates.Newer);
        Assert.True(updates.CheckCommand.CanExecute(null));
        Assert.Equal($"Could not look for updates at {Time(station)}: No such host is known.", updates.Status);
        Assert.True(station.Session.Ready);
    }

    [Fact]
    public async Task InstallingDownloadsHandsItToTheUpdaterAndClosesGumption()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        var install = new StandInInstall { Newer = "0.2.0" };
        UpdatesViewModel updates = Updates(station, install);
        int restarts = 0;
        updates.RestartRequested += (_, _) => restarts++;

        await updates.CheckAsync();
        await updates.InstallAsync();

        Assert.Equal(["0.2.0"], install.Downloaded);
        Assert.Equal(["0.2.0"], install.InstalledOnExit);
        Assert.Equal(1, restarts);
        Assert.Equal("Gumption closes to install 0.2.0, and opens again.", updates.Status);
    }

    [Fact]
    public async Task NothingIsInstalledWhileTheStationPrints()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        var install = new StandInInstall { Newer = "0.2.0" };
        UpdatesViewModel updates = Updates(station, install);
        int restarts = 0;
        updates.RestartRequested += (_, _) => restarts++;
        await updates.CheckAsync();

        // The station screen's print is what makes the session say it is printing.
        station.View.IsBusy = true;
        Assert.True(station.Session.Printing);
        await updates.InstallAsync();

        Assert.Empty(install.Downloaded);
        Assert.Empty(install.InstalledOnExit);
        Assert.Equal(0, restarts);
        Assert.Equal("Gumption is printing. Install once the print has finished.", updates.Status);

        // A print begun while it downloads: downloaded, but not installed until asked again.
        station.View.IsBusy = false;
        install.WhileDownloading = () => station.View.IsBusy = true;
        await updates.InstallAsync();

        Assert.Equal(["0.2.0"], install.Downloaded);
        Assert.Empty(install.InstalledOnExit);
        Assert.Equal(0, restarts);
        Assert.Equal("Gumption 0.2.0 is downloaded. Gumption is printing; install once the print has finished.", updates.Status);
        Assert.True(updates.InstallCommand.CanExecute(null));

        station.View.IsBusy = false;
        install.WhileDownloading = null;
        await updates.InstallAsync();
        Assert.Equal(["0.2.0"], install.InstalledOnExit);
        Assert.Equal(1, restarts);
    }

    [Fact]
    public async Task ADownloadThatFailsInstallsNothingAndCanBeTriedAgain()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        var install = new StandInInstall { Newer = "0.2.0", DownloadFails = new IOException("There is not enough space on the disk.") };
        UpdatesViewModel updates = Updates(station, install);
        int restarts = 0;
        updates.RestartRequested += (_, _) => restarts++;

        await updates.CheckAsync();
        await updates.InstallAsync();

        Assert.Empty(install.InstalledOnExit);
        Assert.Equal(0, restarts);
        Assert.Equal("Gumption 0.2.0 was not installed: There is not enough space on the disk.", updates.Status);
        Assert.True(updates.InstallCommand.CanExecute(null));
    }

    [Fact]
    public void SettingsShowsUpdatesAsASectionBoundToItsViewModel()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        UpdatesViewModel updates = Updates(station, new StandInInstall());
        var settings = new SettingsViewModel(station.Session, updates);
        XDocument window = XDocument.Load(Screen("SettingsWindow.xaml"));

        Assert.Contains("Updates", settings.Sections);
        Assert.Same(updates, settings.Updates);
        Assert.Contains(window.Descendants(), e => e.Name.LocalName == "Binding" && (string?)e.Attribute("ConverterParameter") == "Updates");
        Assert.Contains(window.Descendants(), e => e.Name.LocalName == "StackPanel" && (string?)e.Attribute("DataContext") == "{Binding Updates}");
        Assert.Contains(window.Descendants(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("Command") == "{Binding InstallCommand}");
        Assert.Contains(window.Descendants(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("Command") == "{Binding CheckCommand}");
    }

    [Theory]
    [InlineData("https://github.com/someone/gumption", true)]
    [InlineData("https://github.com/someone/gumption/", true)]
    [InlineData("https://github.com/someone", false)]
    [InlineData("https://github.com/someone/gumption/releases", false)]
    [InlineData("http://github.com/someone/gumption", false)]
    [InlineData("https://updates.example/gumption", false)]
    [InlineData(@"C:\Releases\Gumption", false)]
    public void OnlyARepositorysOwnAddressIsReadAsGitHubReleases(string source, bool github) =>
        Assert.Equal(github, VelopackInstall.IsGitHubRepository(source));
}

/// <summary>An installation that does what a test says, and records what it was asked.</summary>
internal sealed class StandInInstall : IProgramInstall
{
    public bool Installed { get; init; } = true;

    /// <summary>The version a source has that is newer than this copy, or null for none.</summary>
    public string? Newer { get; init; }

    public Exception? Fails { get; init; }

    public Exception? DownloadFails { get; init; }

    public Action? WhileDownloading { get; set; }

    public List<string> LookedIn { get; } = [];

    public List<string> Downloaded { get; } = [];

    public List<string> InstalledOnExit { get; } = [];

    public Task<ProgramRelease?> FindNewerAsync(string source, CancellationToken cancel = default)
    {
        LookedIn.Add(source);
        return Fails is not null
            ? Task.FromException<ProgramRelease?>(Fails)
            : Task.FromResult(Newer is null ? null : new ProgramRelease(Newer, source));
    }

    public Task DownloadAsync(ProgramRelease release, IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        if (DownloadFails is not null)
        {
            return Task.FromException(DownloadFails);
        }

        WhileDownloading?.Invoke();
        Downloaded.Add(release.Version);
        return Task.CompletedTask;
    }

    public void InstallOnExit(ProgramRelease release) => InstalledOnExit.Add(release.Version);
}
