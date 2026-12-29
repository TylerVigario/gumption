using System.Xml.Linq;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The station screen: what it loads, when it holds labels, and what it says.</summary>
public sealed class StationScreenTests
{
    [Fact]
    public async Task ReloadCanBePressed()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        MainViewModel view = TestStation.Following(temp.File("station"), Sites.Folder(site.Share)).View;
        view.Initialize();
        Assert.False(view.HasLoadErrors, string.Join(Environment.NewLine, view.LoadErrors));

        // As its buttons call it: with no parameter.
        Assert.True(view.ReloadCommand.CanExecute(null));
        view.ReloadCommand.ExecuteAndWait();
        Assert.False(view.HasLoadErrors);
    }

    [Fact]
    public async Task AStationPrintsWhatAnotherGumptionInstalledOnItsComputer()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        station.View.Initialize();
        Assert.Contains("by the desk", station.View.SiteStatus, StringComparison.Ordinal);

        // A Design screen in another Gumption on the same computer publishes, and installs what it published.
        PublishResult second = await site.PublishChange("the other Gumption", site.First.Pointer!.Snapshot);
        Assert.Equal(FollowOutcome.Installed, new SiteFollower(station.Machine, Sites.Folder(site.Share)).Install(second.Pointer!, second.Zip!).Outcome);

        // The station's own check finds the share current, and still moves to the copy installed.
        await station.View.CheckSiteAsync();
        Assert.Contains("by the other Gumption", station.View.SiteStatus, StringComparison.Ordinal);
        Assert.Contains(second.Pointer!.Name, station.Session.ConfigPath, StringComparison.Ordinal);
    }

    [Fact]
    public async Task LabelsAreHeldWhileTheStationRunsAndLetGoWhenTheShareIsBack()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        MainViewModel view = station.View;
        view.Initialize();
        Assert.False(view.HasLoadErrors);

        // The share goes. Within the starter's 7 days, the station prints from its copy.
        Directory.Move(site.Share, site.Share + "-away");
        station.Clock.Now += TimeSpan.FromDays(6);
        await view.CheckSiteAsync();
        Assert.False(view.HasLoadErrors);
        Assert.StartsWith("Printing from this computer's copy", view.SiteStatus, StringComparison.Ordinal);

        // Past them, every label is held, with no restart, and a hold is not called a configuration error.
        station.Clock.Now += TimeSpan.FromDays(2);
        await view.CheckSiteAsync();
        Assert.True(view.HasLoadErrors);
        Assert.StartsWith("Labels are held", view.LoadErrorTitle, StringComparison.Ordinal);
        Assert.Equal("Gumption: labels held", view.StationTitle);
        Assert.Contains(view.LoadErrors, e => e.Contains("reconnect", StringComparison.Ordinal));
        Assert.DoesNotContain(view.LoadErrors, e => e.StartsWith("siteCopy", StringComparison.Ordinal));
        Assert.StartsWith("Labels held", view.SiteStatus, StringComparison.Ordinal);

        // While the share is still away, a check keeps them held.
        await view.CheckSiteAsync();
        Assert.True(view.HasLoadErrors);

        // The share back: the next check lets them go.
        Directory.Move(site.Share + "-away", site.Share);
        await view.CheckSiteAsync();
        Assert.False(view.HasLoadErrors, string.Join(Environment.NewLine, view.LoadErrors));
    }

    [Fact]
    public async Task ACopyIsHeldPastTheSitesLimitThoughItsLastCheckFoundNothingWrong()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors);

        // The last check found the share current, and none has finished since: the computer
        // was off, and its first check is still out, slower than the 15 s a start waits. The
        // copy's age counts from that check whatever it found, as the site's limits say.
        station.Clock.Now += TimeSpan.FromHours(30);
        station.Session.Load(refresh: false);
        Assert.Null(station.Session.Held);
        Assert.True(station.Session.SiteNeedsAttention);
        Assert.StartsWith("Printing from this computer's copy, confirmed current 30 h ago", station.Session.SiteStatus, StringComparison.Ordinal);

        station.Clock.Now += TimeSpan.FromDays(20);
        station.Session.Load(refresh: false);
        Assert.Contains("reconnect", station.Session.Held, StringComparison.Ordinal);
        Assert.StartsWith("Labels held", station.Session.SiteStatus, StringComparison.Ordinal);
        Assert.DoesNotContain(": ", station.Session.SiteStatus.Split(" by ")[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReloadLetsHeldLabelsGoOnceTheShareIsBack()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        MainViewModel view = station.View;
        view.Initialize();

        Directory.Move(site.Share, site.Share + "-away");
        station.Clock.Now += TimeSpan.FromDays(8);
        view.ReloadCommand.ExecuteAndWait();
        Assert.True(view.HasLoadErrors);
        Assert.StartsWith("Labels are held", view.LoadErrorTitle, StringComparison.Ordinal);

        Directory.Move(site.Share + "-away", site.Share);
        view.ReloadCommand.ExecuteAndWait();
        Assert.False(view.HasLoadErrors, string.Join(Environment.NewLine, view.LoadErrors));
    }

    [Fact]
    public void AConfigurationErrorIsCalledOne()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        Sites.Edit(Path.Combine(site, "gumption.jsonc"), "\"designFolder\": \"designs\",", "\"designFolder\": \"designs\", \"defaultStation\": \"nowhere\",");
        MainViewModel view = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).View;

        view.Initialize();
        Assert.True(view.HasLoadErrors);
        Assert.StartsWith("The configuration has errors", view.LoadErrorTitle, StringComparison.Ordinal);
        Assert.Equal("Gumption: configuration needs attention", view.StationTitle);
        Assert.Contains(view.LoadErrors, e => e.Contains("nowhere", StringComparison.Ordinal));
    }

    [Fact]
    public async Task APrintIsNotCalledFailedWhenOnlyItsLogCouldNotBeWritten()
    {
        using var temp = new TempFolder();
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        MainViewModel view = station.View;
        view.Initialize();
        Assert.False(view.HasLoadErrors, string.Join(Environment.NewLine, view.LoadErrors));
        Assert.True(view.IsTestSink, "this saves pictures; it would print on a real printer");
        view.SelectedProduct = view.VisibleProducts[0];
        Assert.NotNull(view.SelectedTemplate);

        // The print log open elsewhere, as a spreadsheet holds a file it has open.
        string log = station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!);
        Directory.CreateDirectory(Path.GetDirectoryName(log)!);
        using (new FileStream(log, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
        {
            await view.PrintCommand.ExecuteAsync(null);
        }

        Assert.DoesNotContain("NOT PRINTED", view.StatusMessage, StringComparison.Ordinal);
        Assert.Contains("not written to the print log", view.StatusMessage, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMenuOpensAndClosesFromTheSameButton()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        MainViewModel view = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).View;
        view.Initialize();

        Assert.False(view.IsMenuOpen);
        view.ToggleMenuCommand.Execute(null);
        Assert.True(view.IsMenuOpen);
        view.ToggleMenuCommand.Execute(null);
        Assert.False(view.IsMenuOpen);
    }

    /// <summary>
    /// The menu's entries, in order. Sharing is not among them: it is reached from the
    /// setup's first step and Settings' Sharing section, and from the screen shown when the
    /// setup cannot load, where Settings cannot open (D15).
    /// </summary>
    [Fact]
    public void TheMenuHoldsPrintedLabelsRunsSetUpSettingsStationsDesignReloadAboutAndClose()
    {
        string screens = Path.Combine(Repo.Root, "src", "Gumption.Station");
        XDocument main = XDocument.Load(Path.Combine(screens, "MainWindow.xaml"));
        var entries = main.Descendants()
            .Where(e => e.Name.LocalName == "Button" && (string?)e.Attribute("Style") == "{StaticResource MenuEntry}")
            .Select(e => (string?)e.Attribute("AutomationProperties.Name"))
            .ToList();

        XElement errors = Assert.Single(main.Descendants(), e => e.Name.LocalName == "ItemsControl" && (string?)e.Attribute("ItemsSource") == "{Binding LoadFixes}");
        Assert.Contains(errors.Descendants(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("Click") == "OnFix");
        Assert.Contains(
            XDocument.Load(Path.Combine(screens, "SetupWindow.xaml")).Descendants(),
            e => e.Name.LocalName == "Button" && (string?)e.Attribute("Content") == "Sharing..." && (string?)e.Attribute("Click") == "OnSharedSite");
        Assert.Contains(
            XDocument.Load(Path.Combine(screens, "SettingsWindow.xaml")).Descendants(),
            e => e.Name.LocalName == "Button" && (string?)e.Attribute("Click") == "OnSharedSite");
        Assert.Equal("Sharing between stations", (string?)XDocument.Load(Path.Combine(screens, "SharedSiteWindow.xaml")).Root!.Attribute("Title"));
    }

    /// <summary>The notice of a sign-in that failed has the button that opens where the password is entered (D65).</summary>
    [Fact]
    public void TheNoticeOfAFailedSignInHasItsButton()
    {
        XDocument main = XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "MainWindow.xaml"));
        XElement said = Assert.Single(main.Descendants(), e => e.Name.LocalName == "TextBlock" && (string?)e.Attribute("Text") == "{Binding SignInProblem}");
        XElement button = Assert.Single(said.Parent!.Elements(), e => e.Name.LocalName == "Button");
        Assert.Equal(("{Binding SignInFix}", "{Binding Name}", "OnFix"), ((string?)button.Attribute("DataContext"), (string?)button.Attribute("Content"), (string?)button.Attribute("Click")));
    }

    [Fact]
    public void CloseGumptionWaitsForAPrintToFinish()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        MainViewModel view = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).View;
        view.Initialize();
        int closed = 0, told = 0;
        view.CloseRequested += (_, _) => closed++;
        view.CloseGumptionCommand.CanExecuteChanged += (_, _) => told++;
        view.ToggleMenuCommand.Execute(null);

        // A print under way: the entry is greyed, and the button is told so.
        view.IsBusy = true;
        Assert.False(view.CloseGumptionCommand.CanExecute(null));
        Assert.Equal(1, told);

        view.IsBusy = false;
        Assert.Equal(2, told);
        Assert.True(view.CloseGumptionCommand.CanExecute(null));
        view.CloseGumptionCommand.Execute(null);
        Assert.Equal(1, closed);
        Assert.False(view.IsMenuOpen);
    }
}
