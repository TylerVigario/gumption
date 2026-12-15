using System.Reflection;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The Design screen's Station tab (D14): a station edited where its labels are previewed,
/// saved as a file of its own, and moved out of <c>gumption.jsonc</c> the first time.
/// </summary>
public sealed class StationTabTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string TwoStores => Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");

    [Fact]
    public async Task AStationWrittenInTheConfigurationMovesToItsOwnFileTheFirstTimeItIsSaved()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "north" }).Design();
        design.Start(null);

        Assert.Equal("north", design.SelectedStation?.Id);
        Assert.Equal("Written in gumption.jsonc. Save moves it to stations\\north.json, and takes it and its comments out of gumption.jsonc.", design.StationSaveNote);

        design.StationName = "North Market";
        Assert.True(design.IsDirty);
        Assert.Contains(design.Stations, s => s.Name == "North Market");
        await design.SaveCommand.ExecuteAsync(null);

        Assert.False(design.IsDirty, design.Status);
        Assert.Equal("Saved as stations\\north.json.", design.StationSaveNote);
        string moved = File.ReadAllText(configFile);
        Assert.DoesNotContain("North Store", moved, StringComparison.Ordinal);
        Assert.DoesNotContain("The same code means different designs", moved, StringComparison.Ordinal);
        Assert.Contains("South Store", moved, StringComparison.Ordinal);

        LoadResult loaded = ConfigLoader.Load(configFile);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        Assert.Equal("North Market", loaded.Config!.FindStation("north")!.Name);
        Assert.Equal(Path.Combine(site, "stations", "north.json"), loaded.Config.FindStation("north")!.SourceFile);

        // From then on, a save writes the station's file and leaves gumption.jsonc alone.
        design.StationName = "North Store";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal(moved, File.ReadAllText(configFile));
        Assert.Equal("North Store", ConfigLoader.Load(configFile).Config!.FindStation("north")!.Name);
    }

    [Fact]
    public void OnlyAChangeIsUnsavedAndAStationKeepsAName()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        Assert.Equal("Saved as stations\\station.json.", design.StationSaveNote);

        HandBack(design, [nameof(design.StationName), nameof(design.StationTemplate), nameof(design.ProductsPath), nameof(design.ProductsEncoding)]);
        foreach (StationColumn column in design.StationColumns)
        {
            column.Column = column.Column;
        }

        foreach (StationValue value in design.StationValues)
        {
            value.Value = value.Value;
        }

        Assert.False(design.IsDirty, "a field left as it was is not a change");

        // The preview's choice of station is made again so it shows the new name, and
        // nothing else follows from it: the product and the tab's rows stay as they were.
        design.SelectedProduct = design.Products[2];
        Product? product = design.SelectedProduct;
        StationColumn row = design.StationColumns[0];
        StationProfile station = design.SelectedStation!;
        design.StationName = "Back room";
        Assert.True(design.IsDirty);
        Assert.Same(station, design.SelectedStation);
        Assert.Same(product, design.SelectedProduct);
        Assert.Same(row, design.StationColumns[0]);
        design.StationName = "Label station";
        Assert.False(design.IsDirty, "a change undone by hand leaves nothing to save");

        design.StationName = "   ";
        Assert.Equal("A station needs a name.", design.StationError);
        Assert.Equal("Label station", design.StationName);
        Assert.False(design.IsDirty);
    }

    [Fact]
    public void TheTabOffersWhatTheDesignsReadAndAColumnChangeReadsTheListAgain()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);

        Assert.Equal(["itemNumber", "name", "price", "uom", "fixedWeight", "ingredients", "allergens"], design.ListColumns);
        Assert.Equal(["itemNumber", "name", "price"], design.StationColumns.Take(3).Select(c => c.Field));
        Assert.Equal(string.Empty, design.StationColumns.Single(c => c.Field == "fixedWeight").Column); // headed with its own name
        Assert.Equal(["packedBy"], design.StationValues.Select(v => v.Key));
        Assert.Equal(["utf-8", "windows-1252"], design.Encodings);
        Assert.Equal("Roasted Salted Almonds", design.SelectedProduct?.Name);

        design.StationColumns.Single(c => c.Field == "name").Column = "ingredients";
        Assert.Equal("Almonds, sea salt, sunflower oil.", design.SelectedProduct?.Name);
        Assert.Equal("100001", design.SelectedProduct?.Code);
        Assert.True(design.IsDirty);

        design.StationValues.Single(v => v.Key == "packedBy").Value = "Packed by the Test Kitchen";
        Assert.Equal("Packed by the Test Kitchen", design.Config!.FindStation("station")!.Values["packedBy"]);

        design.StationValues.Single(v => v.Key == "packedBy").Value = string.Empty;
        Assert.False(design.Config.FindStation("station")!.Values.ContainsKey("packedBy"));
    }

    [Fact]
    public async Task ANewStationIsAFileAndADeletedOneLeavesItsFileOrItsEntry()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "south" }).Design();
        design.Start(null);
        var asked = new List<string>();
        design.Confirm = question =>
        {
            asked.Add(question);
            return true;
        };

        design.NewStationCommand.Execute(null);
        Assert.Equal(("new-station", "New station"), (design.SelectedStation?.Id, design.SelectedStation?.Name));
        design.ProductsPath = "items/north.csv";
        Assert.DoesNotContain(design.Products, p => p.Code == "100001"); // no column is the item number yet
        Assert.Contains("code", design.ListColumns);
        design.StationColumns.Single(c => c.Field == "itemNumber").Column = "code";
        Assert.Contains(design.Products, p => p.Code == "100001");
        design.CopyStationCommand.Execute(null);
        Assert.Equal(("new-station-copy", "New station (copy)"), (design.SelectedStation?.Id, design.SelectedStation?.Name));
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.True(File.Exists(Path.Combine(site, "stations", "new-station.json")));
        Assert.True(File.Exists(Path.Combine(site, "stations", "new-station-copy.json")));

        // The site's default station stays until gumption.jsonc names another.
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        design.DeleteStationCommand.Execute(null);
        Assert.StartsWith("Not deleted: \"North Store\" is the site's default station", design.Status, StringComparison.Ordinal);
        Assert.Empty(asked);

        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        design.DeleteStationCommand.Execute(null);
        Assert.Equal("Delete the station \"South Store\"? Every computer that chose it, this one too, stops, saying there is no station \"south\", until its Settings picks another. The station is removed when you save.", Assert.Single(asked));
        design.SelectedStation = design.Stations.Single(s => s.Id == "new-station-copy");
        design.DeleteStationCommand.Execute(null);
        Assert.True(design.IsDirty);

        // A deleted station's file is there until Save takes it out, so a new station is
        // not given its name.
        design.SelectedStation = design.Stations.Single(s => s.Id == "new-station");
        design.CopyStationCommand.Execute(null);
        Assert.Equal("new-station-copy-2", design.SelectedStation?.Id);
        await design.SaveCommand.ExecuteAsync(null);

        Assert.DoesNotContain("South Store", File.ReadAllText(configFile), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(site, "stations", "new-station-copy.json")));
        LoadResult loaded = ConfigLoader.Load(configFile);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        Assert.Equal(["new-station", "new-station-copy-2", "north"], loaded.Config!.Stations.Select(s => s.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task ADeletedStationsIdIsNotGivenToANewOne()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        File.WriteAllText(configFile, File.ReadAllText(configFile).Replace("\"id\": \"south\"", "\"id\": \"new-station\"", StringComparison.Ordinal));
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile).Design();
        design.Start(null);
        design.Confirm = _ => true;

        // Computers that chose it were told they stop; they do not follow a new station instead.
        design.SelectedStation = design.Stations.Single(s => s.Id == "new-station");
        design.DeleteStationCommand.Execute(null);
        design.NewStationCommand.Execute(null);
        Assert.Equal("new-station-2", design.SelectedStation?.Id);
        await design.SaveCommand.ExecuteAsync(null);

        LoadResult loaded = ConfigLoader.Load(configFile);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
        Assert.Equal(["new-station-2", "north"], loaded.Config!.Stations.Select(s => s.Id).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void ANewStationDoesNotTakeTheNameOfAFileThatHoldsAnother()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        Directory.CreateDirectory(Path.Combine(site, "stations"));
        File.WriteAllText(
            Path.Combine(site, "stations", "new-station.json"),
            """{ "id": "east", "name": "East", "template": "standard", "printer": {}, "products": { "path": "items/north.csv" } }""");
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        Assert.Contains(design.Stations, s => s.Id == "east");

        design.NewStationCommand.Execute(null);

        Assert.Equal("new-station-2", design.SelectedStation?.Id);
    }

    [Fact]
    public void ASitesLastStationIsNotDeleted()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);

        design.DeleteStationCommand.Execute(null);

        Assert.Equal("Not deleted: a site needs a station.", design.Status);
        Assert.False(design.IsDirty);
    }

    [Fact]
    public async Task OnAComputerFollowingASharedSiteSaveMovesTheStationAndPublishesIt()
    {
        using var temp = new TempFolder();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string desk = Copy(TwoStores, temp.File("desk"));
        PublishResult first = await Sites.Publish(share, desk, null, by: "the desk");
        Assert.True(first.Outcome == PublishOutcome.Published, first.Message);

        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(share));
        Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(station.Machine, Sites.Folder(share)).RefreshAsync(Ct)).Outcome);
        DesignerViewModel design = station.Design();
        design.Start(null);
        Assert.EndsWith($"Save publishes it to every station that follows {share}.", design.StationSaveNote, StringComparison.Ordinal);

        design.StationValues.Single(v => v.Key == "packedBy").Value = "Packed by North Market, Northtown, ST 00001";
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);

        var another = new SiteFollower(temp.File("another"), Sites.Folder(share));
        Assert.Equal(FollowOutcome.Installed, (await another.RefreshAsync(Ct)).Outcome);
        string installed = another.InstalledFolder!;
        Assert.Contains("North Market", File.ReadAllText(Path.Combine(installed, "stations", "north.json")), StringComparison.Ordinal);
        Assert.DoesNotContain("North Store", File.ReadAllText(Path.Combine(installed, "gumption.jsonc")), StringComparison.Ordinal);
        Assert.Contains("North Store", File.ReadAllText(Path.Combine(desk, "gumption.jsonc")), StringComparison.Ordinal); // the desk's own copy is its own
    }

    private static void HandBack(object view, IEnumerable<string> names)
    {
        foreach (string name in names)
        {
            PropertyInfo property = view.GetType().GetProperty(name)!;
            property.SetValue(view, property.GetValue(view));
        }
    }

    /// <summary>
    /// A station that reads a database, which this tab does not set up, says so; and a file
    /// named for it is read instead. The database is a data source no computer has, which
    /// ODBC refuses at once.
    /// </summary>
    [Fact]
    public void AStationReadingADatabaseSaysSoAndAFileNamedForItIsReadInstead()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        File.WriteAllText(configFile, File.ReadAllText(configFile).Replace(
            "\"path\": \"items/north.csv\",",
            "\"kind\": \"odbc\", \"odbc\": { \"connection\": \"DSN=Gumption Test Register\", \"query\": \"SELECT code FROM Inventory\" },",
            StringComparison.Ordinal));
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "south" }).Design();
        design.Start(null);

        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        Assert.Equal("This station reads its products from a database, DSN=Gumption Test Register, with the query in its file. A file named here is read instead.", design.ItemsNote);
        Assert.Equal(string.Empty, design.ProductsPath);
        Assert.False(design.ProductsIsFile);
        Assert.DoesNotContain(design.Products, p => p.Code == "100001");

        design.ProductsPath = "items/north.csv";
        Assert.Null(design.ItemsNote);
        Assert.True(design.ProductsIsFile);
        Assert.Equal(ProductSourceKind.Csv, design.SelectedStation!.Products.Kind);
        Assert.Contains(design.Products, p => p.Code == "100001");
    }

    private static string Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(from, file);
            if (relative.StartsWith("output", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            string target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return to;
    }
}
