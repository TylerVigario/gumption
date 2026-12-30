using System.Reflection;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Stations (D14): a station edited on the Design screen's working copy, which its preview
/// is for too, saved as a file of its own, and moved out of <c>gumption.jsonc</c> the first time.
/// </summary>
public sealed class StationsTests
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

        HandBack(design, [nameof(design.StationName), nameof(design.StationTemplate), nameof(design.ProductsPath), nameof(design.ProductsEncoding), nameof(design.ProductsDelimiter), nameof(design.DesignColumn)]);
        foreach (StationColumn column in design.StationColumns)
        {
            column.Column = column.Column;
        }

        foreach (StationValue value in design.StationValues)
        {
            value.Value = value.Value;
        }

        foreach (StationDesignCode code in design.DesignCodes)
        {
            code.DesignId = code.DesignId;
        }

        Assert.False(design.IsDirty, "a field left as it was is not a change");

        // The preview's choice of station is made again so it shows the new name, and
        // nothing else follows from it: the product and the station's rows stay as they were.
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

        Assert.Equal(["itemNumber", "name", "price", "uom", "fixedWeight", "ingredients", "noIngredientList", "allergens", "panel"], design.ListColumns);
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

    /// <summary>
    /// Which design each product gets: the list's column that says which kind each is, each
    /// of its values with how many products carry it, and a design for each, the station's
    /// own unless another is chosen. It is what prints, and Save writes it.
    /// </summary>
    [Fact]
    public async Task EachKindOfProductInTheListIsGivenADesign()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        StationProfile north = design.SelectedStation!;

        // The fixture's north store maps A and B; every product in its list is A.
        Assert.Equal("template", design.DesignColumn);
        Assert.DoesNotContain(design.StationColumns, c => c.Field == "template");
        Assert.Equal(["A: 5 products", "B: no product in the list has it now"], design.DesignCodes.Select(c => c.ToString()));
        Assert.Equal(["standard", "small-footer"], design.DesignCodes.Select(c => c.DesignId));
        Assert.Equal(new DesignChoice(string.Empty, "The station's design, above"), design.DesignChoices[0]);
        Assert.Equal(design.Templates.Select(t => t.Id), design.DesignChoices.Skip(1).Select(c => c.Id));
        Assert.Equal(string.Empty, design.DesignCodesNote);

        design.DesignCodes.Single(c => c.Code == "A").DesignId = "roomy";
        Assert.True(design.IsDirty);
        Assert.Equal("roomy", north.TemplateCodes["A"]);
        Assert.Equal("roomy", TemplateSelection.For(design.Config!, north, design.Products[0]).Id);

        // The station's own design takes the value out of the map.
        design.DesignCodes.Single(c => c.Code == "B").DesignId = string.Empty;
        Assert.False(north.TemplateCodes.ContainsKey("B"));

        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        StationProfile saved = ConfigLoader.Load(configFile).Config!.FindStation("north")!;
        Assert.Equal(new Dictionary<string, string> { ["A"] = "roomy" }, saved.TemplateCodes);

        // Another column: each of its values is a row, and one the station still maps stays to be taken away.
        design.DesignColumn = "uom";
        Assert.Equal("uom", north.Products.Columns["template"]);
        Assert.Equal(["A: no product in the list has it now", "EA: 1 product", "FW: 4 products"], design.DesignCodes.Select(c => c.ToString()));
        design.DesignCodes.Single(c => c.Code == "EA").DesignId = "small-footer";
        Product tin = design.Products.Single(p => p.Code == "100005");
        Assert.Equal("small-footer", TemplateSelection.For(design.Config!, north, tin).Id);
        Assert.Equal("standard", TemplateSelection.For(design.Config!, north, design.Products[0]).Id);

        // None chosen: a column headed with the field's own name is read, as for every field, and said so.
        design.DesignColumn = string.Empty;
        Assert.False(north.Products.Columns.ContainsKey("template"));
        Assert.Equal("Read from the list's template column, which has the name of the field.", design.DesignCodesNote);
        Assert.Equal(["A: 5 products", "EA: no product in the list has it now"], design.DesignCodes.Select(c => c.ToString()));
        Assert.Equal("roomy", TemplateSelection.For(design.Config!, north, design.Products.Single(p => p.Code == "100005")).Id);

        // A list without one: every product prints with the station's design. And a column of a
        // value for each product is not one of kinds of product.
        File.WriteAllLines(Path.Combine(site, "items", "many.csv"), ["code,name,price,uom,net_wt", .. Enumerable.Range(1, 41).Select(i => $"{200000 + i},Item {i},1.00,EA,0")]);
        design.ProductsPath = "items/many.csv";
        Assert.Equal("Every product prints with the station's design. To give some another, choose the column of the list that says which kind each is.", design.DesignCodesNote);
        Assert.Equal("standard", TemplateSelection.For(design.Config!, north, design.Products[0]).Id);
        design.DesignColumn = "code";
        Assert.Equal("code has 41 different values, too many to be kinds of product: choose a column such as a department or a category.", design.DesignCodesNote);
        Assert.Equal(["A", "EA"], design.DesignCodes.Select(c => c.Code));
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
        Assert.EndsWith($"Publish sends it to every station that follows {share}.", design.StationSaveNote, StringComparison.Ordinal);

        design.StationValues.Single(v => v.Key == "packedBy").Value = "Packed by North Market, Northtown, ST 00001";
        await design.SaveStationsCommand.ExecuteAsync(null);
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
    /// A station's list comes from a file or a database, chosen in the panel, each keeping its
    /// settings while the other is chosen. A database's are checked as they are typed and
    /// read only on Test, away from the screen: an edit never waits on it. Its data source
    /// here is one no computer has, which ODBC refuses at once.
    /// </summary>
    [Fact]
    public void ADatabaseIsSetUpHereAndReadOnlyOnTest() => OneThread.Run(async () =>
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
        Assert.Equal(("A database", true, false), (design.ProductsSource, design.ProductsIsDatabase, design.ProductsIsFile));
        Assert.Equal(("DSN=Gumption Test Register", "SELECT code FROM Inventory"), (design.ProductsConnection, design.ProductsQuery));
        Assert.Equal("000000", Assert.Single(design.Products).Code);

        // Taken as typed, a space included, and checked as typed; nothing is read. The pipe is
        // one no server listens on, which the driver takes seconds to give up on.
        design.ProductsQuery = "SELECT ";
        Assert.Equal("SELECT ", design.ProductsQuery);
        DateTime before = DateTime.UtcNow;
        design.ProductsConnection = @"Driver={SQL Server};Server=np:\\.\pipe\gumption-test-nowhere\sql\query;Trusted_Connection=Yes;PWD=x";
        design.ProductsQuery = "DELETE FROM Inventory";
        Assert.True(DateTime.UtcNow - before < TimeSpan.FromSeconds(1), "an edit waited on the database");
        Assert.Contains("holds a password (PWD)", design.ConnectionProblem, StringComparison.Ordinal);
        Assert.StartsWith("the query must begin with SELECT", design.QueryProblem, StringComparison.Ordinal);
        Assert.Equal(("Not read with these settings yet: press Test.", true, (string?)null), (design.ListSummary, design.ListUnread, design.ListTest));

        await design.TestListCommand.ExecuteAsync(null);
        Assert.StartsWith("Not read: it holds a password (PWD)", design.ListTest, StringComparison.Ordinal);

        design.ProductsConnection = "DSN=Gumption Test Register";
        design.ProductsQuery = "SELECT code, name FROM Inventory";
        Assert.Null(design.ConnectionProblem);
        Assert.Null(design.QueryProblem);
        await design.TestListCommand.ExecuteAsync(null);
        Assert.StartsWith("Not read: ", design.ListTest, StringComparison.Ordinal);
        Assert.EndsWith("(SQLSTATE IM002)", design.ListTest, StringComparison.Ordinal);
        Assert.StartsWith("It cannot be read: ", design.ListSummary, StringComparison.Ordinal);
        Assert.True(design.ListUnread);

        // Settings read before are not said to be unread when they are come back to.
        design.ProductsQuery = "SELECT code, price FROM Inventory";
        Assert.Equal("Not read with these settings yet: press Test.", design.ListSummary);
        design.ProductsQuery = "SELECT code, name FROM Inventory";
        Assert.Null(design.ListTest);
        Assert.EndsWith("(SQLSTATE IM002)", design.ListSummary, StringComparison.Ordinal);

        // A file, chosen instead, is read at once; the database's settings wait to be chosen
        // again, and are not read when they are.
        string nowhere = @"Driver={SQL Server};Server=np:\\.\pipe\gumption-test-nowhere\sql\query;Trusted_Connection=Yes";
        design.ProductsConnection = nowhere;
        design.ProductsSource = "A file";
        Assert.Equal((ProductSourceKind.Csv, true), (design.SelectedStation!.Products.Kind, design.ProductsIsFile));
        design.ProductsPath = "items/north.csv";
        Assert.Contains(design.Products, p => p.Code == "100001");
        Assert.Contains("price", design.ListColumns);
        Assert.Matches(@"^\d+ products? read; the first \d are below\.", design.ListSummary);
        Assert.False(design.ListUnread);
        before = DateTime.UtcNow;
        design.ProductsSource = "A database";
        Assert.True(DateTime.UtcNow - before < TimeSpan.FromSeconds(2), "choosing the database read it");
        Assert.Equal((nowhere, "SELECT code, name FROM Inventory"), (design.ProductsConnection, design.ProductsQuery));
        Assert.Equal("Not read with these settings yet: press Test.", design.ListSummary);

        await design.SaveCommand.ExecuteAsync(null);
        ProductSourceSpec saved = ConfigLoader.Load(configFile).Config!.FindStation("north")!.Products;
        Assert.Equal((ProductSourceKind.Odbc, "items/north.csv", "SELECT code, name FROM Inventory"), (saved.Kind, saved.Path, saved.Odbc!.Query));

        // What a Test said is the station's: another station does not show it.
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        Assert.Null(design.ListTest);
    });

    /// <summary>
    /// Test reads this computer's own station with the database password its Settings keep.
    /// When a database user's login fails without a password, it says where one is entered:
    /// here, for this computer's station, or on the station's own computer for another.
    /// </summary>
    [Fact]
    public void TestSaysWhichComputerKeepsADatabaseUsersPassword() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        string configFile = Path.Combine(Copy(TwoStores, temp.File("site")), "gumption.jsonc");
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "south" }).Design();
        design.Start(null);

        foreach (string id in new[] { "north", "south" })
        {
            design.SelectedStation = design.Stations.Single(s => s.Id == id);
            design.ProductsSource = "A database";
            design.ProductsConnection = "DSN=Gumption Test Register;UID=reader";
            design.ProductsQuery = "SELECT code FROM Inventory";
            await design.TestListCommand.ExecuteAsync(null);
            Assert.StartsWith("Not read: ", design.ListTest, StringComparison.Ordinal);
            Assert.EndsWith(id == "north"
                ? "(SQLSTATE IM002) The database user's password is kept by each of the station's own computers: test it on one of them."
                : "(SQLSTATE IM002) This computer keeps no password for its database user: type it under Database password, and Test again.", design.ListTest, StringComparison.Ordinal);
        }

        // With a password kept, nothing more is said than what the driver said.
        DesignerViewModel kept = TestStation.Own(temp.File("kept"), configFile, new LocalSettings
        {
            Station = "south",
            DatabasePassword = SecretStore.Protect("correct horse", SecretUse.Database),
        }).Design();
        kept.Start(null);
        kept.SelectedStation = kept.Stations.Single(s => s.Id == "south");
        kept.ProductsSource = "A database";
        kept.ProductsConnection = "DSN=Gumption Test Register;UID=reader";
        kept.ProductsQuery = "SELECT code FROM Inventory";
        await kept.TestListCommand.ExecuteAsync(null);
        Assert.EndsWith("(SQLSTATE IM002)", kept.ListTest, StringComparison.Ordinal);
    });

    /// <summary>Test reads a real database, and what it read is the preview's and the column choices'.</summary>
    [Fact]
    public void TestReadsTheDatabaseForThePreviewAndTheColumns() => OneThread.Run(async () =>
    {
        using var database = new TestDatabase();
        database.Run(
            "CREATE TABLE Inventory (ItemNum char(10) NOT NULL, ItemName nvarchar(60) NOT NULL, Price money NOT NULL)",
            "INSERT INTO Inventory VALUES ('100001', N'Roasted Almonds', 7.99), ('100002', N'Honey Cashews', 8.99)");
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string configFile = Path.Combine(site, "gumption.jsonc");
        DesignerViewModel design = TestStation.Own(temp.File("station"), configFile, new LocalSettings { Station = "south" }).Design();
        design.Start(null);
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");

        design.ProductsSource = "A database";
        design.ProductsConnection = database.Connection;
        design.ProductsQuery = "SELECT ItemNum, ItemName, Price FROM Inventory ORDER BY ItemNum";
        design.StationColumns.Single(c => c.Field == "itemNumber").Column = "ItemNum";
        design.StationColumns.Single(c => c.Field == "name").Column = "ItemName";
        design.StationColumns.Single(c => c.Field == "price").Column = "Price";
        Assert.Equal("000000", Assert.Single(design.Products).Code);

        await design.TestListCommand.ExecuteAsync(null);

        Assert.StartsWith("Read 2 items, with the columns ItemNum, ItemName, Price. Not a whole list: ", design.ListTest, StringComparison.Ordinal);
        Assert.Equal(["Roasted Almonds", "Honey Cashews"], design.Products.Select(p => p.Name));
        Assert.Contains("ItemName", design.ListColumns);

        // Read once, until Reload reads it again.
        await design.SaveCommand.ExecuteAsync(null);
        database.Run("UPDATE Inventory SET ItemName = N'Salted Almonds' WHERE ItemNum = '100001'");
        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        Assert.Equal("Roasted Almonds", design.Products[0].Name);
        design.Reload();
        Assert.Equal("north", design.SelectedStation!.Id);
        Assert.NotNull(design.ProductsNote);
        await Waiting.Until(() => design.ProductsNote is null);
        Assert.Equal("Salted Almonds", design.Products[0].Name);
    });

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

    /// <summary>
    /// Everything about a station's products is set in the same panels on Stations and in the
    /// guided setup's products step, its source in one and its columns in the other (D72), this computer's database password and a file of its
    /// own included: neither window asks for the list itself, and Settings holds none of it,
    /// so no two places drift apart, as they did when the Design screen's tab offered a
    /// database and the setup did not, and as Settings did with a third way to choose a file.
    /// </summary>
    [Fact]
    public void StationsAndTheSetupSetTheListInTheSamePanels()
    {
        string folder = Path.Combine(Repo.Root, "src", "Gumption.Station");
        string panels = File.ReadAllText(Path.Combine(folder, "ProductListPanel.xaml")) + File.ReadAllText(Path.Combine(folder, "ColumnsPanel.xaml"));
        string[] asks =
        [
            "ProductsSource", "ProductsPath", "ProductsPathNote", "ProductsSheet", "ProductsEncoding", "ProductsDelimiter", "ProductsConnection", "ProductsQuery", "FieldRows",
            "TestListCommand", "ListSummary", "UseSampleCommand", "ItemsNote", "UseStationListCommand", "AsksDatabasePassword", "ForgetDatabasePasswordCommand",
        ];
        Assert.All(asks, ask => Assert.Matches($@"\{{Binding {ask}\b", panels));

        foreach (string window in new[] { "StationsWindow.xaml", "SetupWindow.xaml" })
        {
            string text = File.ReadAllText(Path.Combine(folder, window));
            Assert.Contains("<local:ProductListPanel", text, StringComparison.Ordinal);
            Assert.Contains("<local:ColumnsPanel", text, StringComparison.Ordinal);
            Assert.All(asks, ask => Assert.DoesNotMatch($@"Binding (Designer\.)?{ask}\b", text));
        }

        string settings = File.ReadAllText(Path.Combine(folder, "SettingsWindow.xaml"));
        Assert.DoesNotMatch(@"Binding (ItemsPath|ListTest|TestListCommand|\w*DatabasePassword\w*)\b", settings);
        Assert.DoesNotContain("<PasswordBox", settings, StringComparison.Ordinal);
    }

    /// <summary>
    /// A station is edited on Stations, a screen of its own, and the Design screen keeps to
    /// labels (D14, as amended). Both are ways into one working copy: from the menu Stations
    /// has its own, and asks before closing with changes unsaved; from the Design screen it
    /// shows that screen's, so the two never hold different unsaved changes to one site, and
    /// what is left unsaved is the Design screen's to save. Settings says where stations are.
    /// </summary>
    [Fact]
    public void AStationIsEditedOnStationsAndTheDesignScreenKeepsToLabels()
    {
        string folder = Path.Combine(Repo.Root, "src", "Gumption.Station");
        string stations = File.ReadAllText(Path.Combine(folder, "StationsWindow.xaml"));
        string design = File.ReadAllText(Path.Combine(folder, "DesignWindow.xaml"));
        string[] edits = ["NewStationCommand", "CopyStationCommand", "DeleteStationCommand", "StationName", "StationIdNote", "StationTemplate", "StationValues", "StationSaveNote", "StationError"];

        Assert.All(edits, edit => Assert.Matches($@"\{{Binding {edit}\b", stations));
        Assert.Contains("ItemsSource=\"{Binding Stations}\" SelectedItem=\"{Binding SelectedStation}\"", stations, StringComparison.Ordinal);
        Assert.Contains("{Binding StationsSiteNote}", stations, StringComparison.Ordinal);
        Assert.Contains("{Binding Status}", stations, StringComparison.Ordinal);

        Assert.DoesNotContain("<TabItem Header=\"Station\"", design, StringComparison.Ordinal);
        Assert.DoesNotContain("<local:ProductListPanel", design, StringComparison.Ordinal);
        Assert.All(edits, edit => Assert.DoesNotMatch($@"\{{Binding {edit}\b", design));
        Assert.Contains("Content=\"Stations...\" Click=\"OnStations\"", design, StringComparison.Ordinal);

        Assert.Contains("new StationsWindow(_vm, ownsWorkingCopy: false)", File.ReadAllText(Path.Combine(folder, "DesignWindow.xaml.cs")), StringComparison.Ordinal);
        Assert.Contains("new StationsWindow(stations, ownsWorkingCopy: true)", File.ReadAllText(Path.Combine(folder, "MainWindow.xaml.cs")), StringComparison.Ordinal);
        string code = File.ReadAllText(Path.Combine(folder, "StationsWindow.xaml.cs"));
        Assert.Matches(@"if \(_ownsWorkingCopy\)\s*\{\s*e\.Cancel = !_vm\.ConfirmClose\(\);", code);

        Assert.Contains("are changed on Stations, in the menu", File.ReadAllText(Path.Combine(folder, "SettingsWindow.xaml")), StringComparison.Ordinal);
    }

    /// <summary>
    /// What a file's path means for the station's computers: one in the setup's folder goes
    /// with the setup; a full path elsewhere is read by each computer where it is, as a
    /// register's export is; a full path into the setup's folder is one a shared setup will
    /// not publish, and the relative name to give it instead is said.
    /// </summary>
    [Fact]
    public void ThePathSaysWhereEachComputerReadsTheFile()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);

        Assert.Equal("In the setup's folder, so the file goes with the setup: if the setup is shared, the computers following it read the file as it was when the setup was last saved.", design.ProductsPathNote);

        design.ProductsPath = temp.File("exports\\items.csv");
        Assert.Equal("A full path outside the setup: each computer at the station reads the file there, on its own disk or a share, such as where its register saves an export. The file does not go with the setup.", design.ProductsPathNote);

        design.ProductsPath = Path.Combine(site, "items", "north.csv");
        Assert.Equal("A full path into the setup's folder: name it from the folder instead, as items/north.csv, or a shared setup is not published.", design.ProductsPathNote);

        design.ProductsSource = "A database";
        Assert.Null(design.ProductsPathNote);
    }

    /// <summary>
    /// A list file's separator is set in the panel, beside its encoding: the list is read
    /// again with it at once, and the station's file names it. Gumption's made-up sample is
    /// read with commas, whatever was set before.
    /// </summary>
    [Fact]
    public async Task TheSeparatorIsSetInThePanelAndTheListReadWithIt()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        Assert.Equal(["Commas", "Tabs", "Semicolons", "Pipes ( | )"], design.Delimiters.Select(d => d.ToString()));
        Assert.Equal("comma", design.ProductsDelimiter?.Name);

        // The station's list, as a register might export it: tab-separated.
        CsvTable list = CsvTable.Load(Path.Combine(site, "items", "north.csv"));
        string tabbed = temp.File("items.txt");
        IEnumerable<string>[] rows = [list.Header, .. list.Rows];
        File.WriteAllLines(tabbed, rows.Select(row =>
            string.Join('\t', row.Select(f => f.Contains(',', StringComparison.Ordinal) ? $"\"{f}\"" : f))));
        design.ProductsPath = tabbed;
        Assert.True(design.ListUnread);
        Assert.Contains("its header reads as one column holding tabs: the file looks separated by tabs, and is read as separated by commas", design.ListSummary, StringComparison.Ordinal);

        design.ProductsDelimiter = design.Delimiters.Single(d => d.Name == "tab");
        Assert.False(design.ListUnread);
        Assert.StartsWith($"{list.Rows.Count} products read", design.ListSummary, StringComparison.Ordinal);
        Assert.DoesNotContain("separated by", design.ListSummary, StringComparison.Ordinal);
        Assert.Equal(list.Rows.Take(5).Select(r => r[0]), design.ListProducts.Select(p => p.Code));
        Assert.True(design.IsDirty);

        await design.SaveCommand.ExecuteAsync(null);
        StationProfile saved = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc")).Config!.FindStation("north")!;
        Assert.Equal("tab", saved.Products.Delimiter);
        Assert.Contains("\"delimiter\": \"tab\"", File.ReadAllText(saved.SourceFile!), StringComparison.Ordinal);

        design.UseSampleCommand.Execute(null);
        Assert.Equal("comma", design.ProductsDelimiter?.Name);
    }

    /// <summary>
    /// A station's list may be an Excel workbook (D32): the panel asks which sheet holds the
    /// products in place of how a text file was saved. With one sheet there is nothing to
    /// ask; with several none is guessed, and the station's file names the one chosen.
    /// </summary>
    [Fact]
    public async Task AWorkbooksSheetIsChosenInThePanel()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Station = "north" }).Design();
        design.Start(null);
        Assert.True(design.ProductsIsText);
        Assert.False(design.ProductsIsWorkbook);
        Assert.Empty(design.ListSheets);

        XCell[] header = ["code", "name", "price", "uom", "net_wt", "template", "ingredients"];
        XCell[] almonds = [XCell.Number("100001"), "Roasted Almonds", XCell.Number("7.49", "\"$\"#,##0.00"), "FW", XCell.Number("7"), "A"];
        design.ProductsPath = new TestWorkbook().Sheet("Items", header, almonds).Sheet("Sheet2").Save(temp.File("one.xlsx"));
        Assert.True(design.ProductsIsWorkbook);
        Assert.False(design.ProductsIsText);
        Assert.Equal(["Items"], design.ListSheets);
        Assert.Equal("Items", design.ProductsSheet);
        Assert.Null(design.SelectedStation!.Products.Sheet);
        Assert.Equal("7.49", Assert.Single(design.ListProducts).Price);

        design.ProductsPath = new TestWorkbook().Sheet("Notes", ["to do"]).Sheet("Items", header, almonds).Save(temp.File("two.xlsx"));
        Assert.Equal(["Notes", "Items"], design.ListSheets);
        Assert.Null(design.ProductsSheet);
        Assert.True(design.ListUnread);
        Assert.Contains("it has more than one sheet, \"Notes\", \"Items\": choose the one that holds the products", design.ListSummary, StringComparison.Ordinal);

        design.ProductsSheet = "Items";
        Assert.Equal("Items", design.ProductsSheet);
        Assert.False(design.ListUnread);
        Assert.Equal("Roasted Almonds", Assert.Single(design.ListProducts).Name);
        await design.SaveCommand.ExecuteAsync(null);
        StationProfile saved = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc")).Config!.FindStation("north")!;
        Assert.Equal("Items", saved.Products.Sheet);
        Assert.Contains("\"kind\": \"excel\"", File.ReadAllText(saved.SourceFile!), StringComparison.Ordinal);
        Assert.Contains("\"sheet\": \"Items\"", File.ReadAllText(saved.SourceFile!), StringComparison.Ordinal);

        // A database looked at and left again leaves the workbook as it was.
        design.ProductsSource = "A database";
        Assert.False(design.ProductsIsWorkbook);
        design.ProductsSource = "A file";
        Assert.True(design.ProductsIsWorkbook);
        Assert.Equal("Items", design.ProductsSheet);

        // A sheet renamed in Excel is offered beside those there now, and the list says it is gone.
        new TestWorkbook().Sheet("Notes", ["to do"]).Sheet("Products", header, almonds).Save(temp.File("two.xlsx"));
        await design.TestListCommand.ExecuteAsync(null);
        Assert.Equal(["Notes", "Products", "Items"], design.ListSheets);
        Assert.Equal("Items", design.ProductsSheet);
        Assert.Contains("it has no sheet called \"Items\", only \"Notes\", \"Products\"", design.ListTest, StringComparison.Ordinal);

        // Another file's sheets are its own.
        design.ProductsPath = temp.File("one.xlsx");
        Assert.Null(design.SelectedStation!.Products.Sheet);
        Assert.False(design.ListUnread);

        // The made-up sample is a file of text again. This site has none to read.
        design.UseSampleCommand.Execute(null);
        Assert.Equal(ProductSourceKind.Csv, design.SelectedStation!.Products.Kind);
        Assert.True(design.ProductsIsText);
    }
}
