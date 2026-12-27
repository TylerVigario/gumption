using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Stations in five sections (D18): each says its problems and its unsaved changes in words,
/// worked out from the station's whole draft; a switch between them loses nothing, and one
/// Save saves them all; and a narrow window shows the station list as a page of its own.
/// </summary>
public sealed class StationSectionsTests
{
    private static string TwoStores => Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");

    private static SectionEntry Entry(DesignerViewModel design, StationSection section) => design.Sections[(int)section];

    [Fact]
    public void EachProblemIsSaidInTheSectionThatSetsItAndTheBarOpensIt()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp);

        Assert.Equal(["Station", "List", "Rules", "Review", "Labels"], design.Sections.Select(s => s.ToString()));
        Assert.Equal(StationSection.Station, design.Section);
        Assert.Equal(0, design.BlockingCount);
        Assert.False(design.ShowsBar);
        Assert.Equal(string.Empty, design.StationStatuses[design.SelectedStation!]);

        // An empty packer line is the label's problem; a rule with no units is the rules'.
        // A screen reader hears the section's name change, as the strip shows it.
        var restated = new List<string?>();
        Entry(design, StationSection.Labels).PropertyChanged += (_, e) => restated.Add(e.PropertyName);
        design.StationValues.Single(v => v.Key == "packedBy").Value = string.Empty;
        Assert.Contains(nameof(SectionEntry.Spoken), restated);
        design.WeightSource = DesignerViewModel.WeightSources[1];

        Assert.Equal("Labels, 1 problem, changed", Entry(design, StationSection.Labels).ToString());
        Assert.Equal("Rules, 1 problem, changed", Entry(design, StationSection.Rules).ToString());
        Assert.Equal("List", Entry(design, StationSection.List).ToString());
        Assert.Equal(2, design.BlockingCount);
        Assert.Equal("There are 2 problems", design.BarHeading);
        Assert.Equal([StationSection.Rules, StationSection.Labels], design.BarSections.Select(s => s.Section));
        Assert.Equal("2 problems, changed", design.StationStatuses[design.SelectedStation!]);

        // Station lists them all, the blocking first, so the bar is not shown there.
        Assert.False(design.ShowsBar);
        Assert.Empty(design.SectionProblems);
        Assert.Contains(design.Problems, p => p.Section == StationSection.Labels && p.Blocks && p.Text.Contains("packedBy", StringComparison.Ordinal));
        Assert.Contains(design.Problems, p => p.Section == StationSection.Rules && p.Blocks && p.Text.StartsWith("rules[0].units:", StringComparison.Ordinal));

        // A section opened from the bar shows its own problems at its top.
        StationSection? opened = null;
        design.SectionOpened += (_, s) => opened = s;
        design.OpenSectionCommand.Execute(design.BarSections.Last());
        Assert.Equal(StationSection.Labels, design.Section);
        Assert.Equal(StationSection.Labels, opened);
        Assert.True(design.ShowsBar);
        StationProblem packer = Assert.Single(design.SectionProblems);
        Assert.Equal(StationSection.Labels, packer.Section);

        // Put right, the problem goes, and the change stays said until it is saved.
        design.StationValues.Single(v => v.Key == "packedBy").Value = "Packed by North Store, Northtown, ST 00001";
        Assert.Equal("Labels", Entry(design, StationSection.Labels).ToString());
        Assert.Equal(1, design.BlockingCount);
        Assert.Equal("There is a problem", design.BarHeading);
        Assert.Empty(design.SectionProblems);
    }

    [Fact]
    public async Task ASwitchBetweenSectionsKeepsEveryEditAndOneSaveSavesThemAll()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp, out string configFile);

        design.StationName = "North Market";
        Assert.Equal("Station, changed", Entry(design, StationSection.Station).ToString());
        design.OpenSectionCommand.Execute(StationSection.Labels);
        design.StationValues.Single(v => v.Key == "packedBy").Value = "Packed by North Market, Northtown, ST 00001";
        design.NextSectionCommand.Execute(null);
        Assert.Equal(StationSection.Station, design.Section);
        Assert.Equal(
            ["Station, changed", "List", "Rules", "Review", "Labels, changed"],
            design.Sections.Select(s => s.ToString()));
        Assert.Equal("changed", design.StationStatuses[design.SelectedStation!]);

        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.All(design.Sections, s => Assert.False(s.Changed, s.Name));
        Assert.Equal(string.Empty, design.StationStatuses[design.SelectedStation!]);

        StationProfile saved = ConfigLoader.Load(configFile).Config!.FindStation("north")!;
        Assert.Equal("North Market", saved.Name);
        Assert.Equal("Packed by North Market, Northtown, ST 00001", saved.Values["packedBy"]);
    }

    /// <summary>
    /// Which states' date-label laws apply is asked with no answer given (D24): said on
    /// Labels while a design prints a date, chosen in a tap, and "none" is an answer where
    /// nothing chosen is not.
    /// </summary>
    [Fact]
    public async Task DateLabelLawsAreChosenOnLabelsAndNoneIsNotTheSameAsUnsaid()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp, out string configFile);
        Assert.Equal(["California", "New York, from 2028-07-01", "None of these states"], design.DateLaws.Select(l => l.ToString()));
        DateLawChoice california = design.DateLaws[0], newYork = design.DateLaws[1], none = design.DateLaws[2];
        List<string>? Named() => design.SelectedStation!.DateLabelLaws;
        bool[] Shown() => [.. design.DateLaws.Select(l => l.Chosen)];

        Assert.Null(Named());
        Assert.Equal([false, false, false], Shown());
        Assert.DoesNotContain(design.Problems, p => p.Text.Contains("dateLabelLaws", StringComparison.Ordinal));
        design.Config!.FindTemplate(design.SelectedStation!.Template)!.Zones.First(z => z.Type == ZoneType.Text).Text = "Best by {bestBy:MM/dd/yy}";

        california.Chosen = true;
        newYork.Chosen = true;
        Assert.Equal(["US-CA", "US-NY"], Named()!);
        Assert.Equal("Labels, changed", Entry(design, StationSection.Labels).ToString());

        // None puts the states out, a state puts none out, and the choices stay the same objects.
        none.Chosen = true;
        Assert.Empty(Named()!);
        Assert.Equal([false, false, true], Shown());
        california.Chosen = true;
        Assert.Equal(["US-CA"], Named()!);
        Assert.Equal([true, false, false], Shown());
        Assert.Same(california, design.DateLaws[0]);

        // The last put out is a question not answered again, and said on Labels.
        california.Chosen = false;
        Assert.Null(Named());
        Assert.Contains(design.Problems, p => p.Section == StationSection.Labels && !p.Blocks && p.Text.StartsWith("dateLabelLaws: design ", StringComparison.Ordinal));

        none.Chosen = true;
        Assert.DoesNotContain(design.Problems, p => p.Text.Contains("dateLabelLaws", StringComparison.Ordinal));
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.Empty(ConfigLoader.Load(configFile).Config!.FindStation("north")!.DateLabelLaws!);
    }

    /// <summary>
    /// An error the configuration would refuse is not saved, nor published: the station could
    /// not load with it. A value the station lacks, as its setup asks, is saved, and said.
    /// </summary>
    [Fact]
    public async Task SaveRefusesAStationTheConfigurationWouldRefuseAndKeepsOneThatIsOnlyUnfinished()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp, out string configFile);
        string before = File.ReadAllText(configFile);

        design.WeightSource = DesignerViewModel.WeightSources[1];
        StationProblem error = Assert.Single(design.Problems, p => p.Refused);
        Assert.Equal(StationSection.Rules, error.Section);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.StartsWith("Not saved: \"North Store\" has an error the station could not load with, on Rules: rules[0].units:", design.Status, StringComparison.Ordinal);
        Assert.True(design.IsDirty);
        Assert.Equal(before, File.ReadAllText(configFile));

        design.WeightSource = DesignerViewModel.WeightSources[0];
        design.StationValues.Single(v => v.Key == "packedBy").Value = string.Empty;
        Assert.Equal(1, design.BlockingCount);
        Assert.DoesNotContain(design.Problems, p => p.Refused);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.False(ConfigLoader.Load(configFile).Config!.FindStation("north")!.Values.ContainsKey("packedBy"));
        Assert.Equal("Labels, 1 problem", Entry(design, StationSection.Labels).ToString());
    }

    [Fact]
    public void TheSectionShownStaysAsTheStationsChangeAndTheKeysGoRound()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp);

        design.OpenSectionCommand.Execute("Rules");
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        Assert.Equal(StationSection.Rules, design.Section);

        design.PreviousSectionCommand.Execute(null);
        Assert.Equal(StationSection.List, design.Section);
        design.OpenSectionCommand.Execute(StationSection.Station);
        design.PreviousSectionCommand.Execute(null);
        Assert.Equal(StationSection.Labels, design.Section);

        // A list's selection is never left empty.
        design.SelectedSection = null;
        Assert.Equal(StationSection.Station, design.Section);
    }

    [Fact]
    public void ANarrowWindowShowsTheStationListAsAPageOfItsOwn()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = North(temp);

        design.FitTo(1024);
        Assert.False(design.IsNarrow);
        Assert.True(design.ShowsStationList && design.ShowsStationPage);

        design.FitTo(DesignerViewModel.NarrowBelow - 1);
        Assert.True(design.IsNarrow);
        Assert.False(design.ShowsStationList);
        Assert.True(design.ShowsStationPage);

        design.OpenStationListCommand.Execute(null);
        Assert.True(design.ShowsStationList);
        Assert.False(design.ShowsStationPage);

        // Choosing a station opens it.
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        Assert.False(design.ShowsStationList);
        Assert.True(design.ShowsStationPage);

        design.FitTo(DesignerViewModel.NarrowBelow);
        Assert.False(design.IsNarrow);
    }

    /// <summary>
    /// A setting this Gumption does not know, as a newer one following the same shared site
    /// may have written, is said on Stations, stops nothing, and is still in the station's file
    /// after a change made there is saved (D23).
    /// </summary>
    [Fact]
    public async Task ASettingANewerGumptionWroteIsSaidAndSurvivesASave()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string config = Path.Combine(site, "gumption.jsonc");
        StationProfile north = ConfigLoader.Load(config).Config!.FindStation("north")!;
        string written = StationStore.Serialize(north);
        string products = "\"products\": {";
        Assert.Contains(products, written, StringComparison.Ordinal);
        LabelConfig own = ConfigLoader.Load(config).Config!;
        string file = StationStore.MoveOut(own, own.FindStation("north")!);
        File.WriteAllText(file, written.Replace(products, products + " \"includeNewer\": { \"dept\": \"^A$\" },", StringComparison.Ordinal));

        DesignerViewModel design = TestStation.Own(temp.File("station"), config, new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        StationProblem said = Assert.Single(design.Problems, p => p.Text.Contains("includeNewer", StringComparison.Ordinal));
        Assert.Equal((StationSection.List, false), (said.Section, said.Blocks));

        design.StationName = "Renamed";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        string saved = File.ReadAllText(file);
        Assert.Contains("Renamed", saved, StringComparison.Ordinal);
        Assert.Contains("includeNewer", saved, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("name", StationSection.Station)]
    [InlineData("printer.dpi", StationSection.Station)]
    [InlineData("printLog", StationSection.Station)]
    [InlineData("orders.folder", StationSection.Station)]
    [InlineData("products.path", StationSection.List)]
    [InlineData("products.columns", StationSection.List)]
    [InlineData("products.odbc.query", StationSection.List)]
    [InlineData("products.facts.encoding", StationSection.List)]
    [InlineData("products.offline.checkMinutes", StationSection.List)]
    [InlineData("products.include", StationSection.Rules)]
    [InlineData("products.includeAny[dept]", StationSection.Rules)]
    [InlineData("products.exclude[dept]", StationSection.Rules)]
    [InlineData("products.rules[0].units", StationSection.Rules)]
    [InlineData("products.cases[1]", StationSection.Rules)]
    [InlineData("products.itemValues", StationSection.Rules)]
    [InlineData("template", StationSection.Labels)]
    [InlineData("templateCodes[A]", StationSection.Labels)]
    [InlineData("values", StationSection.Labels)]
    public void EachPartOfAStationsFileIsEditedInOneSection(string where, StationSection section) =>
        Assert.Equal(section, DesignerViewModel.SectionOf(where));

    private static DesignerViewModel North(TempFolder temp) => North(temp, out _);

    private static DesignerViewModel North(TempFolder temp, out string configFile)
    {
        string site = Copy(TwoStores, temp.File("site"));
        configFile = Path.Combine(site, "gumption.jsonc");
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        Assert.Equal("north", design.SelectedStation?.Id);
        return design;
    }

    private static string Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return to;
    }
}
