using System.Globalization;
using System.Xml.Linq;
using Gumption.Configuration;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Gumption's own updates (D11): it looks when it starts and again while it runs, if the
/// site lets it and its installer installed it; it offers what it finds on About, and says
/// on the station screen that it found it; and it installs only when asked, by someone the
/// station lets, never in the middle of a print. The installation is a stand-in, so nothing here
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

        TestStation station = TestStation.Own(temp.File("station"), config, new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png } });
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

        // Nor while it runs, however long.
        station.Clock.Now += TimeSpan.FromDays(30);
        await updates.LookIfDueAsync();
        Assert.Empty(install.LookedIn);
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
        Assert.Equal(@"Looks in \\server\releases\gumption when Gumption starts, and every 24 hours while it runs.", updates.Where);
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
    public async Task TheStationScreenSaysANewerVersionWaits()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        var install = new StandInInstall();
        UpdatesViewModel updates = Updates(station, install);

        await updates.CheckAsync();
        Assert.False(updates.HasNewer);
        Assert.Equal(string.Empty, updates.Notice);

        install.Newer = "0.2.0";
        await updates.CheckAsync();
        Assert.True(updates.HasNewer);
        Assert.Equal("Gumption 0.2.0 is available", updates.Notice);
    }

    [Fact]
    public async Task ARunningStationLooksAgainOnceTheSitesHoursHavePassed()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "{ \"checkHours\": 6 }");
        var install = new StandInInstall();
        UpdatesViewModel updates = Updates(station, install);
        Assert.Equal($"Looks in {BuildInfo.SourceUrl} when Gumption starts, and every 6 hours while it runs.", updates.Where);

        await updates.CheckAsync();
        Assert.Single(install.LookedIn);

        station.Clock.Now += TimeSpan.FromHours(6) - TimeSpan.FromMinutes(1);
        await updates.LookIfDueAsync();
        Assert.Single(install.LookedIn);

        // A release published since is found, and the station screen says so.
        install.Newer = "0.2.0";
        station.Clock.Now += TimeSpan.FromMinutes(1);
        await updates.LookIfDueAsync();
        Assert.Equal(2, install.LookedIn.Count);
        Assert.Equal("0.2.0", updates.Newer);
        Assert.True(updates.HasNewer);

        // Looking now, on Settings, starts the hours again.
        station.Clock.Now += TimeSpan.FromHours(3);
        await updates.CheckAsync();
        station.Clock.Now += TimeSpan.FromHours(5);
        await updates.LookIfDueAsync();
        Assert.Equal(3, install.LookedIn.Count);
    }

    [Fact]
    public async Task ByDefaultARunningStationLooksAgainADayLater()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        var install = new StandInInstall();
        UpdatesViewModel updates = Updates(station, install);

        await updates.StartAsync();
        Assert.Single(install.LookedIn);

        station.Clock.Now += TimeSpan.FromHours(23);
        await updates.LookIfDueAsync();
        Assert.Single(install.LookedIn);

        station.Clock.Now += TimeSpan.FromHours(1);
        await updates.LookIfDueAsync();
        Assert.Equal(2, install.LookedIn.Count);
    }

    [Fact]
    public async Task ALookThatFailedIsTriedAgainInAnHourAndWhatWasFoundStaysOffered()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        var install = new StandInInstall { Fails = new System.Net.Http.HttpRequestException("No such host is known.") };
        UpdatesViewModel updates = Updates(station, install);

        // Started before the network was up.
        await updates.CheckAsync();
        station.Clock.Now += TimeSpan.FromMinutes(59);
        await updates.LookIfDueAsync();
        Assert.Single(install.LookedIn);

        install.Fails = null;
        install.Newer = "0.2.0";
        station.Clock.Now += TimeSpan.FromMinutes(1);
        await updates.LookIfDueAsync();
        Assert.Equal(2, install.LookedIn.Count);
        Assert.Equal("0.2.0", updates.Newer);

        // Found, so the next look is the site's hours away, not an hour.
        station.Clock.Now += TimeSpan.FromHours(1);
        await updates.LookIfDueAsync();
        Assert.Equal(2, install.LookedIn.Count);

        // A source down for a while has not taken the newer version back.
        install.Fails = new System.Net.Http.HttpRequestException("No such host is known.");
        station.Clock.Now += TimeSpan.FromHours(23);
        await updates.LookIfDueAsync();
        Assert.Equal(3, install.LookedIn.Count);
        Assert.Equal("0.2.0", updates.Newer);
        Assert.True(updates.HasNewer);
        Assert.True(updates.InstallCommand.CanExecute(null));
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

    /// <summary>
    /// About, which anyone may open, offers the newer version; installing it asks first, as
    /// the station screen asks for the settings PIN, and a refusal installs nothing. A
    /// station that is printing is not asked at all.
    /// </summary>
    [Fact]
    public async Task InstallingAsksFirstAndARefusalInstallsNothing()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        var install = new StandInInstall { Newer = "0.2.0" };
        UpdatesViewModel updates = Updates(station, install);
        int restarts = 0, asked = 0;
        bool allow = false;
        updates.RestartRequested += (_, _) => restarts++;
        updates.MayInstall = () =>
        {
            asked++;
            return allow;
        };
        await updates.CheckAsync();
        string offered = updates.Status;

        await updates.InstallAsync();
        Assert.Equal(1, asked);
        Assert.Empty(install.Downloaded);
        Assert.Equal(0, restarts);
        Assert.Equal(offered, updates.Status);
        Assert.True(updates.InstallCommand.CanExecute(null));

        station.View.IsBusy = true;
        await updates.InstallAsync();
        Assert.Equal(1, asked);

        station.View.IsBusy = false;
        allow = true;
        await updates.InstallAsync();
        Assert.Equal(2, asked);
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

    /// <summary>
    /// About offers the updates, bound to their view model, as Chrome's and Firefox's About
    /// do; Settings, which is what this computer is set to, does not.
    /// </summary>
    [Fact]
    public void AboutOffersUpdatesAndSettingsDoesNot()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        UpdatesViewModel updates = Updates(station, new StandInInstall());
        XDocument panel = XDocument.Load(Screen("AboutPanel.xaml"));
        XDocument settingsWindow = XDocument.Load(Screen("SettingsWindow.xaml"));

        var about = new AboutViewModel { Updates = updates };
        Assert.True(about.OffersUpdates);
        Assert.Same(updates, about.Updates);
        Assert.False(new AboutViewModel().OffersUpdates);
        XElement block = Assert.Single(panel.Descendants(), e => (string?)e.Attribute("DataContext") == "{Binding Updates}");
        Assert.Equal("{Binding OffersUpdates, Converter={StaticResource BoolToVisibility}}", (string?)block.Parent!.Attribute("Visibility"));
        Assert.Contains(block.Descendants(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("Command") == "{Binding InstallCommand}");
        Assert.Contains(block.Descendants(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("Command") == "{Binding CheckCommand}");

        Assert.DoesNotContain("Updates", new SettingsViewModel(station.Session).Sections);
        Assert.DoesNotContain(settingsWindow.Descendants(), e => (string?)e.Attribute("Command") is "{Binding InstallCommand}" or "{Binding CheckCommand}");
    }

    [Fact]
    public void TheStationScreensNoticeShowsOnlyWhileANewerVersionWaitsAndOpensAbout()
    {
        XDocument window = XDocument.Load(Screen("MainWindow.xaml"));
        XElement notice = Assert.Single(window.Descendants(), e => e.Name.LocalName == "Button" && (string?)e.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) == "UpdateNotice");

        Assert.Equal("{Binding Notice}", (string?)notice.Attribute("Content"));
        Assert.Equal("{Binding Notice}", (string?)notice.Attribute("AutomationProperties.Name"));
        Assert.Equal("{Binding HasNewer, Converter={StaticResource BoolToVisibility}}", (string?)notice.Attribute("Visibility"));
        Assert.Equal("OnUpdateNotice", (string?)notice.Attribute("Click"));
        Assert.True(double.Parse((string)notice.Attribute("MinHeight")!, CultureInfo.InvariantCulture) >= 48, "a finger's target");

        string code = File.ReadAllText(Screen("MainWindow.xaml.cs"));
        Assert.Contains("private void OnUpdateNotice(object sender, RoutedEventArgs e) => OpenAbout();", code, StringComparison.Ordinal);
        Assert.Contains("new AboutWindow(this, _updates)", code, StringComparison.Ordinal);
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
    public string? Newer { get; set; }

    public Exception? Fails { get; set; }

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
