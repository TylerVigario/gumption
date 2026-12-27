using Gumption.Configuration;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A computer for designing labels (D45): its guided setup asks what it is for and then only
/// what that needs, Gumption opens there on the Design screen, and that screen does what a
/// station would have done for it: fetch the designs published last, and offer updates.
/// </summary>
public sealed class DesignComputerTests
{
    private static TestStation Fresh(TempFolder temp) =>
        TestStation.Own(temp.File("computer"), Path.Combine(Sites.CopyStarter(temp.File("site")), "gumption.jsonc"));

    private static SetupViewModel Setup(TestStation computer) => new(computer.Session, computer.Design());

    private static UseChoice For(SetupViewModel setup, ComputerUse use) => setup.Uses.Single(u => u.Use == use);

    private static LocalSettings Saved(TestStation computer) => LocalSettings.Load(computer.SettingsPath, out _);

    [Fact]
    public async Task ANewComputerIsAskedWhatItIsForWithNothingChosenForIt()
    {
        using var temp = new TempFolder();
        TestStation computer = Fresh(temp);
        computer.View.Initialize();
        SetupViewModel setup = Setup(computer);

        Assert.Equal(SetupStep.Use, setup.Step);
        Assert.True(setup.IsFirst);
        Assert.Null(setup.SelectedUse);

        await setup.NextCommand.ExecuteAsync(null);

        Assert.Equal(SetupStep.Use, setup.Step);
        Assert.Equal("Choose what this computer is for.", setup.Problem);
        Assert.Null(Saved(computer).Use);
        Assert.False(Saved(computer).OpensDesign(asked: false));
    }

    [Fact]
    public async Task AComputerForDesigningIsAskedNothingAStationIs()
    {
        using var temp = new TempFolder();
        TestStation computer = Fresh(temp);
        computer.View.Initialize();
        SetupViewModel setup = Setup(computer);
        Assert.Equal("Set up this station", setup.Heading);

        setup.SelectedUse = For(setup, ComputerUse.Design);

        Assert.Equal("Set up this computer", setup.Heading);
        Assert.Equal(
            ["1. What this computer is for", "2. Where the setup comes from", "3. The printer", "4. A settings PIN"],
            setup.Steps.Select(s => s.ToString()));

        // No printer is chosen, which stops a station and not this.
        for (int step = 0; step < 4; step++)
        {
            await setup.NextCommand.ExecuteAsync(null);
            Assert.Null(setup.Problem);
        }

        Assert.True(setup.IsFinished);
        LocalSettings saved = Saved(computer);
        Assert.Equal(ComputerUse.Design, saved.Use);
        Assert.True(saved.OpensDesign(asked: false));
        Assert.Null(saved.Station); // the site's first station is not taken for this computer
        Assert.Contains("\"use\": \"design\"", File.ReadAllText(computer.SettingsPath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task LeavingTheSetupAfterTheFirstStepIsEnoughToDesign()
    {
        using var temp = new TempFolder();
        TestStation computer = Fresh(temp);
        computer.View.Initialize();
        SetupViewModel setup = Setup(computer);
        setup.SelectedUse = For(setup, ComputerUse.Design);

        Assert.True(await setup.LeaveAsync());

        Assert.True(Saved(computer).OpensDesign(asked: false));
    }

    [Fact]
    public void AStationSetUpBeforeItWasAskedIsForPrinting()
    {
        using var temp = new TempFolder();
        TestStation computer = TestStation.Starter(temp.File("computer"), temp.File("site"));
        computer.View.Initialize();
        Assert.True(computer.Session.Ready);

        Assert.Equal(ComputerUse.Print, Setup(computer).SelectedUse?.Use);
        Assert.False(Saved(computer).OpensDesign(asked: false));
        Assert.True(Saved(computer).OpensDesign(asked: true)); // --design, on any computer
    }

    [Fact]
    public async Task AComputerForDesigningCanBecomeAStation()
    {
        using var temp = new TempFolder();
        TestStation computer = Fresh(temp);
        LocalSettings design = Saved(computer);
        design.Use = ComputerUse.Design;
        design.Save(computer.SettingsPath);
        computer.Session.Load(refresh: false);
        SetupViewModel setup = Setup(computer);
        Assert.Equal(ComputerUse.Design, setup.SelectedUse?.Use);

        setup.SelectedUse = For(setup, ComputerUse.Print);
        Assert.Equal(8, setup.Steps.Count);
        await setup.NextCommand.ExecuteAsync(null);

        Assert.Equal(ComputerUse.Print, Saved(computer).Use);
        Assert.False(Saved(computer).OpensDesign(asked: false));
    }

    [Fact]
    public async Task ASetupThatCannotBeLoadedStillGetsToTheStepThatPutsItRight()
    {
        using var temp = new TempFolder();
        TestStation computer = TestStation.Following(temp.File("computer"), Sites.Folder(temp.File("nowhere")));
        computer.Session.Load();
        Assert.Null(computer.Session.Config);
        SetupViewModel setup = Setup(computer);
        setup.SelectedUse = For(setup, ComputerUse.Design);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Source, setup.Step);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Source, setup.Step);
        Assert.NotNull(setup.Problem);
    }

    [Fact]
    public async Task SettingsKeepsWhatTheComputerIsFor()
    {
        using var temp = new TempFolder();
        TestStation computer = TestStation.Starter(temp.File("computer"), temp.File("site"));
        computer.View.Initialize();
        SetupViewModel setup = Setup(computer);
        await setup.NextCommand.ExecuteAsync(null);
        LocalSettings local = Saved(computer);
        local.Use = ComputerUse.Print;
        computer.Session.SaveLocal(local);
        await computer.Session.LoadAsync();

        Assert.True(new SettingsViewModel(computer.Session).TrySave());

        Assert.Equal(ComputerUse.Print, Saved(computer).Use);
        Assert.Equal("station", Saved(computer).Station);
    }

    [Fact]
    public async Task TheDesignScreenAloneOpensWhatWasPublishedLast()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation computer = TestStation.Following(temp.File("computer"), Sites.Folder(site.Share));

        // Its first start fetches the setup, with no station to have done it.
        DesignerViewModel design = computer.Design();
        design.StartAlone();
        await design.FetchAtStartAsync();
        Assert.NotNull(design.Config);
        Assert.NotEmpty(design.Templates);
        Assert.DoesNotContain("could not be checked", design.SiteNote, StringComparison.Ordinal);
        string name = design.Templates[0].Name;

        // Published from another desk since: the next time it is read, it is there.
        string file = design.Templates[0].Id + ".json";
        string path = Directory.EnumerateFiles(Path.Combine(site.Desk, "designs"), file, SearchOption.AllDirectories).Single();
        Sites.Edit(path, $"\"{name}\"", "\"Renamed elsewhere\"");
        await site.PublishChange("another desk", site.First.Pointer!.Snapshot);
        await design.ReloadAsync();
        Assert.Contains(design.Templates, t => t.Name == "Renamed elsewhere");

        // Opened from a station, which checks as it runs, it reads the copy that is here.
        Directory.Move(site.Share, site.Share + "-away");
        await design.ReloadAsync();
        Assert.NotEmpty(design.Templates);
        Assert.Contains("Whether anything newer is published could not be checked: ", design.SiteNote, StringComparison.Ordinal);
        DesignerViewModel over = computer.Design();
        over.Start(null);
        Assert.DoesNotContain("could not be checked", over.SiteNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnUpdateWaitsForDesignsNotYetSaved()
    {
        using var temp = new TempFolder();
        TestStation computer = Fresh(temp);
        DesignerViewModel design = computer.Design();
        design.StartAlone();
        await design.FetchAtStartAsync();
        var install = new StandInInstall { Newer = "9.0.0" };
        var updates = new UpdatesViewModel(install, computer.Session, NullLogger<UpdatesViewModel>.Instance)
        {
            Site = () => design.Config,
            Busy = () => design.KeepsOpen,
        };
        await updates.CheckAsync();
        Assert.True(updates.HasNewer);

        design.SelectedTemplate!.Name = "Changed";
        design.IsDirty = true;
        await updates.InstallCommand.ExecuteAsync(null);
        Assert.Empty(install.Downloaded);
        Assert.StartsWith("There are changes not yet saved.", updates.Status, StringComparison.Ordinal);

        design.Reopen();
        await updates.InstallCommand.ExecuteAsync(null);
        Assert.Single(install.InstalledOnExit);
    }

    [Fact]
    public async Task TheSiteOpenOnTheDesignScreenSaysWhetherToLookForUpdates()
    {
        using var temp = new TempFolder();
        TestStation computer = Fresh(temp);
        Sites.Edit(Path.Combine(temp.File("site"), "gumption.jsonc"), "\"designFolder\": \"designs\",", "\"designFolder\": \"designs\", \"updates\": { \"check\": false },");
        DesignerViewModel design = computer.Design();
        design.StartAlone();
        await design.FetchAtStartAsync();
        var install = new StandInInstall { Newer = "9.0.0" };
        var updates = new UpdatesViewModel(install, computer.Session, NullLogger<UpdatesViewModel>.Instance) { Site = () => design.Config };

        await updates.CheckAsync();

        Assert.Null(computer.Session.Config); // the station was never loaded
        Assert.Empty(install.LookedIn);
    }

    [Fact]
    public void OpenedAgainItIsNotToldToDesign() =>
        Assert.Equal(["--config", "a b.jsonc"], LabelAppOptions.WithoutDesign(["--design", "--config", "a b.jsonc", "/DESIGN", "--design=true"]));
}
