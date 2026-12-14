using Gumption.Configuration;
using Xunit;

namespace Gumption.Tests;

/// <summary>A station as a file of its own, which Gumption writes (D14).</summary>
public sealed class StationFileTests
{
    [Fact]
    public void TheStartersStationIsAFileAsGumptionWouldWriteIt()
    {
        LoadResult loaded = ConfigLoader.Load(Repo.StarterConfigPath);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));

        StationProfile station = Assert.Single(loaded.Config!.Stations);
        string file = Path.Combine(Repo.Root, "config", "stations", "station.json");
        Assert.Equal(file, station.SourceFile, ignoreCase: true);

        // The first save changes nothing that was not changed: the file is already what a save writes.
        Assert.Equal(Lines(File.ReadAllText(file)), Lines(StationStore.Serialize(station)));
    }

    [Fact]
    public void AStationLeftAsItWasWritesOnlyWhatItMustHave()
    {
        var station = new StationProfile
        {
            Id = "east",
            Name = "East Store",
            Template = "standard",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec { Path = "items/east.csv" },
        };

        Assert.Equal(
            Lines("""
            {
              "id": "east",
              "name": "East Store",
              "template": "standard",
              "printer": {},
              "products": {
                "path": "items/east.csv"
              }
            }

            """),
            Lines(StationStore.Serialize(station)));
    }

    [Fact]
    public void WhatAStationsAuthorSetComesBackFromItsFileIncludingWhatTheyTurnedOff()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        LabelConfig config = Load(site);

        StationProfile north = config.FindStation("north")!;
        north.Products.Facts!.StatusColumn = null; // the facts table has no status column
        north.Products.Offline.WarnAfterHours = null; // never warn that the copy is old
        north.Products.Offline.RefuseAfterDays = null;
        north.PrintLog = "logs/north.csv";
        string written = StationStore.Serialize(north);

        RemoveStations(site);
        StationStore.Save(config, north);

        LabelConfig again = Load(site);
        StationProfile copy = again.FindStation("north")!;
        Assert.Equal(written, StationStore.Serialize(copy));
        Assert.Null(copy.Products.Facts!.StatusColumn);
        Assert.Null(copy.Products.Offline.WarnAfterHours);
        Assert.Null(copy.Products.Offline.RefuseAfterDays);
        Assert.Equal("B", Assert.Single(copy.TemplateCodes, c => c.Value == "small-footer").Key);
        Assert.Equal(180, copy.Printer.Rotation);
        Assert.Equal("facts.ingredients|ingredients", copy.Products.Columns["ingredients"]);
        Assert.Equal("north", copy.Products.Facts.Site);
    }

    [Fact]
    public void AStationSavedAgainIsWrittenToTheFileItCameFrom()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        Directory.CreateDirectory(Path.Combine(site, "stations"));
        File.WriteAllText(Path.Combine(site, "stations", "East Store.json"), """
            { "id": "east", "name": "East Store", "template": "standard", "printer": {}, "products": { "path": "items/north.csv" } }
            """);

        LabelConfig config = Load(site);
        StationProfile east = config.FindStation("east")!;
        east.Name = "East Market";
        StationStore.Save(config, east);

        Assert.Equal(["East Store.json"], Directory.GetFiles(Path.Combine(site, "stations")).Select(Path.GetFileName));
        Assert.Equal("East Market", Load(site).FindStation("east")!.Name);
    }

    [Fact]
    public void StationsLoadFromTheirFilesAndFromTheConfigurationAndAnIdInBothIsAnError()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        Directory.CreateDirectory(Path.Combine(site, "stations"));
        File.WriteAllText(Path.Combine(site, "stations", "east.json"), """
            { "id": "east", "name": "East Store", "template": "standard", "printer": {}, "products": { "path": "items/north.csv" } }
            """);

        LoadResult both = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc"));
        Assert.True(both.Ok, string.Join(Environment.NewLine, both.Issues));
        Assert.Equal(["north", "south", "east"], both.Config!.Stations.Select(s => s.Id));
        Assert.Null(both.Config.FindStation("north")!.SourceFile);

        File.WriteAllText(Path.Combine(site, "stations", "north.json"), """
            { "id": "North", "name": "North Store", "template": "standard", "printer": {}, "products": { "path": "items/north.csv" } }
            """);

        ConfigIssue twice = Assert.Single(ConfigLoader.Load(Path.Combine(site, "gumption.jsonc")).Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Equal("stations[north]", twice.Where);
        Assert.Equal("station id is defined more than once: in gumption.jsonc, stations/north.json", twice.Message);
    }

    [Fact]
    public void AProblemInAStationsFileNamesTheFile()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        Directory.CreateDirectory(Path.Combine(site, "stations"));
        File.WriteAllText(Path.Combine(site, "stations", "east.json"), """
            { "id": "east", "name": "East Store", "template": "nowhere", "printer": { "dpi": 5 }, "products": { "path": "items/north.csv" } }
            """);
        File.WriteAllText(Path.Combine(site, "stations", "west.json"), """
            { "id": "west", "name": "West Store", "template": "standard", "printer": { "dpi": "high" }, "products": { "path": "items/north.csv" } }
            """);

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc")).Issues;

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where == "stations/east.json $.template");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where == "stations/east.json $.printer.dpi");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where == "stations/west.json $.printer.dpi");
    }

    [Fact]
    public void AStationWithThisComputersPrinterStillNamesItsFile()
    {
        LabelConfig config = ConfigLoader.Load(Repo.StarterConfigPath).Config!;

        StationProfile station = new LocalSettings { Printer = new PrinterProfile { Dpi = 300 } }.Apply(config, null)!;

        Assert.Equal(300, station.Printer.Dpi);
        Assert.Equal(config.Stations[0].SourceFile, station.SourceFile);
        Assert.Equal("stations/station.json $", StationStore.Where(config, station));
    }

    [Fact]
    public void ANewStationsFileIsNamedForItsIdAndAnIdThatCannotNameAFileIsRefused()
    {
        using var temp = new TempFolder();
        LabelConfig config = Load(CopyFixture(temp.File("site")));

        Assert.Equal(Path.Combine(temp.File("site"), "stations", "east.json"), StationStore.PathFor(config, "east"));
        Assert.Throws<InvalidOperationException>(() => StationStore.PathFor(config, "east/west"));
        Assert.Throws<InvalidOperationException>(() => StationStore.PathFor(config, string.Empty));
    }

    private static LabelConfig Load(string site)
    {
        LoadResult loaded = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc"));
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        return loaded.Config!;
    }

    /// <summary>Takes the stations out of the fixture's configuration, leaving its other settings.</summary>
    private static void RemoveStations(string site)
    {
        string path = Path.Combine(site, "gumption.jsonc");
        string text = File.ReadAllText(path);
        int start = text.IndexOf("\"stations\"", StringComparison.Ordinal);
        File.WriteAllText(path, text[..start] + "\"stations\": []\n}\n");
    }

    private static string CopyFixture(string to)
    {
        foreach (string file in Directory.EnumerateFiles(Fixture.Folder, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(Fixture.Folder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return to;
    }

    private static string Lines(string text) => text.ReplaceLineEndings("\n");
}
