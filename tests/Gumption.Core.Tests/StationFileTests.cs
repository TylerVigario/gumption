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
        north.Products.Delimiter = "semicolon";
        string written = StationStore.Serialize(north);

        RemoveStations(site);
        StationStore.Save(config, north);

        LabelConfig again = Load(site);
        StationProfile copy = again.FindStation("north")!;
        Assert.Equal(written, StationStore.Serialize(copy));
        Assert.Null(copy.Products.Facts!.StatusColumn);
        Assert.Null(copy.Products.Offline.WarnAfterHours);
        Assert.Null(copy.Products.Offline.RefuseAfterDays);
        Assert.Equal("semicolon", copy.Products.Delimiter);
        Assert.Equal("B", Assert.Single(copy.TemplateCodes, c => c.Value == "small-footer").Key);
        Assert.Equal(180, copy.Printer.Rotation);
        Assert.Equal("facts.ingredients|ingredients", copy.Products.Columns["ingredients"]);
        Assert.Equal("north", copy.Products.Facts.Site);
    }

    [Fact]
    public void WhatAStationsAuthorTurnedOffStaysOffInTheStationItRunsAsAndInACopy()
    {
        // A station runs as a copy of its station with this computer's settings applied,
        // and Stations copies one the same way. Made through the files' options, which leave
        // a null out, such a copy came back with each default: "status", 24 hours, 7 days.
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        north.Products.Facts!.StatusColumn = null;
        north.Products.Offline.WarnAfterHours = null;
        north.Products.Offline.RefuseAfterDays = null;

        StationProfile running = new LocalSettings { Printer = new PrinterProfile { Dpi = 300 } }.Apply(config, "north")!;
        StationProfile copied = DesignStore.Clone(north);

        foreach (StationProfile station in new[] { running, copied })
        {
            Assert.Null(station.Products.Facts!.StatusColumn);
            Assert.Null(station.Products.Offline.WarnAfterHours);
            Assert.Null(station.Products.Offline.RefuseAfterDays);
        }

        Assert.Equal(300, running.Printer.Dpi);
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

    [Fact]
    public void AStationMovedOutOfTheConfigurationTakesItsEntryAndCommentsAndLeavesTheRest()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        string before = File.ReadAllText(configFile);
        LabelConfig config = Load(site);
        StationProfile north = config.FindStation("north")!;
        north.Name = "North Market";

        string file = StationStore.MoveOut(config, north);

        Assert.Equal(Path.Combine(site, "stations", "north.json"), file);
        Assert.Equal(file, north.SourceFile);
        string after = File.ReadAllText(configFile);
        Assert.DoesNotContain("North Store", after, StringComparison.Ordinal);
        Assert.DoesNotContain("The same code means different designs", after, StringComparison.Ordinal);
        Assert.Equal(before[..before.IndexOf("    {", StringComparison.Ordinal)], after[..after.IndexOf("    {", StringComparison.Ordinal)]);
        int south = before.LastIndexOf('{', before.IndexOf("\"id\": \"south\"", StringComparison.Ordinal));
        Assert.EndsWith(before[(before.LastIndexOf('\n', south) + 1)..], after, StringComparison.Ordinal);

        LabelConfig again = Load(site);
        Assert.Equal("North Market", again.FindStation("north")!.Name);
        Assert.Equal(file, again.FindStation("north")!.SourceFile);
        Assert.Null(again.FindStation("south")!.SourceFile);
        Assert.Equal(StationStore.Serialize(north), File.ReadAllText(file));
    }

    [Fact]
    public void AMoveThatCannotChangeTheConfigurationLeavesTheStationWhereItWas()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        string before = File.ReadAllText(configFile);
        LabelConfig config = Load(site);
        File.SetAttributes(configFile, FileAttributes.ReadOnly);
        try
        {
            Assert.ThrowsAny<UnauthorizedAccessException>(() => StationStore.MoveOut(config, config.FindStation("north")!));
        }
        finally
        {
            File.SetAttributes(configFile, FileAttributes.Normal);
        }

        Assert.Equal(before, File.ReadAllText(configFile));
        Assert.Empty(Directory.GetFiles(Path.Combine(site, "stations")));
        Assert.Equal(["gumption.jsonc"], Directory.GetFiles(site).Select(Path.GetFileName));
        Assert.Null(config.FindStation("north")!.SourceFile);
        Load(site);
    }

    [Fact]
    public void AStationIsNotMovedOverAFileAlreadyThere()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        LabelConfig config = Load(site);
        Directory.CreateDirectory(Path.Combine(site, "stations"));
        File.WriteAllText(Path.Combine(site, "stations", "north.json"), "{}");

        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => StationStore.MoveOut(config, config.FindStation("north")!));

        Assert.Equal("stations/north.json already exists, so station \"north\" cannot be moved there from gumption.jsonc", refused.Message);
        Assert.Equal("{}", File.ReadAllText(Path.Combine(site, "stations", "north.json")));
    }

    [Fact]
    public void ANewStationIsNotSavedOverAFileAlreadyThere()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        Directory.CreateDirectory(Path.Combine(site, "stations"));
        string east = Path.Combine(site, "stations", "east.json");
        File.WriteAllText(east, """{ "id": "far-east", "name": "Far East", "template": "standard", "printer": {}, "products": { "path": "items/north.csv" } }""");
        LabelConfig config = Load(site);
        Assert.Equal(["east"], StationStore.FileIds(config));

        var station = new StationProfile { Id = "east", Name = "East", Template = "standard", Printer = new PrinterProfile(), Products = new ProductSourceSpec { Path = "items/north.csv" } };
        InvalidOperationException refused = Assert.Throws<InvalidOperationException>(() => StationStore.Save(config, station));

        Assert.Equal("stations/east.json already exists, so the new station \"east\" is not saved over it", refused.Message);
        Assert.Contains("far-east", File.ReadAllText(east), StringComparison.Ordinal);
        Assert.Null(station.SourceFile);
    }

    [Fact]
    public void ADeletedStationLeavesItsFileOrItsEntry()
    {
        using var temp = new TempFolder();
        string site = CopyFixture(temp.File("site"));
        LabelConfig config = Load(site);
        StationStore.MoveOut(config, config.FindStation("north")!);

        StationStore.Remove(config, config.FindStation("north")!);
        StationStore.Remove(config, config.FindStation("south")!);

        Assert.Empty(Directory.GetFiles(Path.Combine(site, "stations")));
        LoadResult left = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc"));
        Assert.Empty(left.Config!.Stations);
        Assert.Contains(left.Issues, i => i.Where == "stations" && i.Message == "no stations are defined");
    }

    [Theory]
    [InlineData("North Store", "north-store")]
    [InlineData("  North   Store!  ", "north-store")]
    [InlineData("Store #2 (back)", "store-2-back")]
    [InlineData("north", "north-2")]
    [InlineData("Con", "con-station")]
    [InlineData("NUL", "nul-station")]
    [InlineData("!!!", "station")]
    public void ANewStationsIdComesFromItsNameMadeUnique(string name, string id)
    {
        Assert.Equal(id, StationStore.IdFrom(name, ["north", "south"]));
    }

    [Fact]
    public void TheTabOffersTheFieldsAndValuesTheDesignsRead()
    {
        LabelConfig config = ConfigLoader.Load(Fixture.ConfigPath).Config!;
        StationProfile north = config.FindStation("north")!;

        IReadOnlyList<string> fields = DesignFields.ProductFields(config, north);

        Assert.Equal(["itemNumber", "name", "price"], fields.Take(3));
        Assert.DoesNotContain("template", fields); // set beside the design each value gets
        Assert.Contains("ingredients", fields);
        Assert.Contains("uom", fields); // {weight}
        Assert.Contains("fixedWeight", fields); // {netQuantity}
        Assert.DoesNotContain(fields, f => f.StartsWith("station.", StringComparison.Ordinal) || f.Equals("packDate", StringComparison.OrdinalIgnoreCase) || f.Equals("netQuantity", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(fields.Count, fields.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal(["packedBy", "facility"], DesignFields.StationValues(config, north));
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
