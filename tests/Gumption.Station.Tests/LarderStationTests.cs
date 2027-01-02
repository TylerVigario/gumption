using System.Text.Json;
using System.Text.Json.Nodes;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;
using static Gumption.Station.Tests.Waiting;

namespace Gumption.Station.Tests;

/// <summary>
/// A station that reads Larder's file (D84): chosen and said to be this store's on Stations, and
/// at the counter a label for the recipe staff have in hand.
/// </summary>
public sealed class LarderStationTests
{
    private static string Example => Path.Combine(Repo.Root, "third_party", "larder-snapshot", "example.json");

    private static JsonNode Product(JsonNode file, string id) => file["products"]!.AsArray().Single(p => (string?)p!["product"] == $"example:{id}")!;

    /// <summary>The trail mix with both of its recipes approved, and no warning, which the starter's design has no box for.</summary>
    private static void BothReady(JsonNode file)
    {
        JsonArray versions = Product(file, "trail-mix")["versions"]!.AsArray();
        versions[0]!["statements"]!["disclosures"] = new JsonArray();
        JsonNode statements = versions[0]!["statements"]!.DeepClone();
        statements["statements"]![0]!["statement"]!["words"] = "Raisins, peanuts, dark chocolate (sugar, chocolate liquor, cocoa butter), almonds.";
        statements["statements"]![1]!["statement"]!["words"] = "Contains: Peanuts, almonds.";
        versions[1]!["statements"] = statements;
    }

    private static void Write(string site, Action<JsonNode>? change)
    {
        JsonNode file = JsonNode.Parse(File.ReadAllText(Example))!;
        change?.Invoke(file);
        File.WriteAllText(Path.Combine(site, "north.json"), file.ToJsonString());
    }

    /// <summary>A shop with the example's items in its list, and its file beside it, which its station does not read yet.</summary>
    private static (string Site, string Config) Shop(TempFolder temp, Action<JsonNode>? change = null)
    {
        string site = Sites.CopyStarter(temp.File("site"));
        File.WriteAllText(Path.Combine(site, "list.csv"),
            "itemNumber,name,price,uom,fixedWeight,ingredients\n1001,ALMONDS RSTD,7.99,FW,8,\n1004,CHIPS,3.49,FW,5,\n1005,TRAIL MIX,8.99,FW,10,\n1008,CHEWS,3.99,FW,6,\n0012,GIFT CARD,25,EA,,\n9999,NEW THING,1.99,FW,4,\n");
        Write(site, change);
        Sites.Edit(Path.Combine(site, "designs", "templates", "product-4x6.json"), "\\n{allergens}", "\\n{allergens}\\n{statements}");
        return (site, Path.Combine(site, "gumption.jsonc"));
    }

    private static TestStation Station(TempFolder temp, Action<JsonNode>? change = null)
    {
        (string site, string config) = Shop(temp, change ?? BothReady);
        string file = Directory.GetFiles(Path.Combine(site, "stations")).Single();
        JsonNode station = JsonNode.Parse(File.ReadAllText(file))!;
        station["products"] = new JsonObject
        {
            ["path"] = "list.csv",
            ["facts"] = new JsonObject { ["table"] = "north.json", ["site"] = "north" },
        };
        File.WriteAllText(file, station.ToJsonString());
        TestStation running = TestStation.Own(temp.File("station"), config, new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png } });
        running.Clock.Now = new DateTime(2027, 1, 20, 12, 0, 0, DateTimeKind.Local);
        running.View.Initialize();
        Assert.False(running.View.HasLoadErrors, string.Join(Environment.NewLine, running.View.LoadErrors));
        return running;
    }

    private static async Task Pick(MainViewModel view, string code)
    {
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == code);
        await Settled(view);
    }

    // ---- at the counter ----

    [Fact]
    public async Task StaffChooseTheRecipeInHandAndItsLabelPrints()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        MainViewModel view = station.View;

        await Pick(view, "1005");
        CounterEntry recipe = Assert.Single(view.Entries);
        Assert.Equal(("Which recipe", true, true), (recipe.Label, recipe.IsChoice, recipe.IsMissing));
        Assert.Null(recipe.Chosen); // none is taken for them
        Assert.Equal((NoticeKind.Waiting, "Not ready to print: Which recipe is not chosen"), (view.NoteKind, view.NoteText)); // nothing is wrong with it
        Assert.False(view.PrintCommand.CanExecute(null));
        Assert.Equal(["1", "2"], recipe.Choices.Select(c => c.Value));

        recipe.Text = "7"; // as from a run saved before that recipe was gone
        Assert.True(recipe.IsMissing);
        Assert.Null(recipe.Chosen);

        recipe.Chosen = recipe.Choices[1];
        await Settled(view);
        Assert.True(view.LabelPrintable, view.NoteText);
        Assert.Contains("Contains: Peanuts, almonds.", view.PreviewText, StringComparison.Ordinal);
        Assert.Contains("Chocolate trail mix", view.PreviewText, StringComparison.Ordinal);

        recipe.Chosen = recipe.Choices[0];
        await Settled(view);
        Assert.Contains("Contains: Peanuts, cashews.", view.PreviewText, StringComparison.Ordinal);
        recipe.Chosen = null; // as the screen says while its list is filled
        Assert.Equal("1", recipe.Text);
        await view.PrintCommand.ExecuteAsync(null);
        Assert.DoesNotContain("NOT PRINTED", view.StatusMessage, StringComparison.Ordinal);
        string last = File.ReadAllLines(station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!))[^1];
        Assert.EndsWith(",example:trail-mix 1", last, StringComparison.Ordinal);
        Assert.Contains(",Which recipe: 1,", last, StringComparison.Ordinal);

        // The next of the same product is of the same batch; another product's recipe is another question.
        Assert.Equal("1", recipe.Text);
        await Pick(view, "1001");
        Assert.Empty(view.Entries);
        await Pick(view, "1005");
        Assert.Null(Assert.Single(view.Entries).Chosen);

        // Printing it again is of the recipe it was.
        Assert.True(view.PrintAgain((await view.PrintedLabelsAsync())[0]));
        Assert.Equal("1", Assert.Single(view.Entries).Chosen!.Value);
    }

    /// <summary>A recipe approved in the meantime, or a day with fewer of them, is not chosen from the old list.</summary>
    [Fact]
    public async Task TheRecipesToChooseFromAreTheDaysOwn()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, f =>
        {
            BothReady(f);
            JsonArray versions = Product(f, "trail-mix")["versions"]!.AsArray();
            JsonNode third = versions[1]!.DeepClone();
            (third["version"], third["from"], third["differs"]) = (3, "2027-01-21", "Has pecans.");
            versions.Add(third);
        });
        MainViewModel view = station.View;
        await Pick(view, "1005");
        Assert.Equal(2, Assert.Single(view.Entries).Choices.Count);

        station.Clock.Now = new DateTime(2027, 1, 21, 9, 0, 0, DateTimeKind.Local);
        view.CheckDay();
        await Settled(view);

        Assert.Equal(["1", "2", "3"], Assert.Single(view.Entries).Choices.Select(c => c.Value));
    }

    [Fact]
    public async Task AStoppedProductSaysWhyAndIsMarked()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, f => Product(f, "cherry-chews")["stops"]![0]!["versions"] = "all");
        MainViewModel view = station.View;

        await Pick(view, "1008");

        Assert.Equal(NoticeKind.Problem, view.NoteKind);
        Assert.Contains("stopped since 2027-01-02: Has a color that this store no longer sells.", view.Problems);
        ProductRow chews = view.VisibleProducts.Single(p => p.Code == "1008");
        for (int i = 0; i < 200 && chews.Status is null; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.Equal(PreflightStatus.Blocked, chews.Status);
        Assert.Equal("CHEWS", chews.Name); // staff know it by the register's name
    }

    // ---- how old the file is ----

    private static string Snapshot(TestStation station) => Path.Combine(station.Session.Config!.BaseDirectory, "north.json");

    private static void MakeAgain(TestStation station, Action<JsonNode> change)
    {
        JsonNode file = JsonNode.Parse(File.ReadAllText(Snapshot(station)))!;
        change(file);
        File.WriteAllText(Snapshot(station), file.ToJsonString());
    }

    /// <summary>The file is read every few minutes and never changes: what the counter says of it grows, until nothing prints; and the next file starts it again.</summary>
    [Fact]
    public async Task AFileThatIsNeverMadeAgainWarnsAndThenHolds()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        MainViewModel view = station.View;
        DateTimeOffset made = station.Clock.Now.AddMinutes(-30);
        MakeAgain(station, f => f["madeAt"] = made);
        await view.CheckSourcesAsync();
        IReadOnlyList<Product> loaded = station.Session.Products;
        Assert.Equal((made, string.Empty), (station.Session.FactsConfirmed, view.AgeNote));

        station.Clock.Now = made.AddHours(25);
        await view.CheckSourcesAsync();
        Assert.Equal(made, station.Session.FactsConfirmed);
        Assert.Equal(("Larder's file is 25 h old, and what was stopped or corrected since is not known here. Labels are held after 7 days.", false, PreflightStatus.Review), (view.AgeNote, view.AgeHolds, view.AgeMark));
        Assert.Same(loaded, station.Session.Products); // Nothing else changed, and what staff have picked stays.

        // Made again with nothing changed in it: no load, and the age starts again.
        MakeAgain(station, f => f["madeAt"] = made.AddHours(25));
        await view.CheckSourcesAsync();
        Assert.Equal((made.AddHours(25), string.Empty), (station.Session.FactsConfirmed, view.AgeNote));
        Assert.Same(loaded, station.Session.Products);

        station.Clock.Now = made.AddHours(25).AddDays(8);
        await view.CheckSourcesAsync();
        Assert.False(station.Session.FactsFromCopy);
        Assert.Equal(("Larder's file is 8 days old, and what was stopped or corrected since is not known here. No label prints until this station has a newer one.", true, PreflightStatus.Blocked), (view.AgeNote, view.AgeHolds, view.AgeMark));
        Assert.All(station.Session.Products, p => Assert.Contains(p.Holds, h => h.StartsWith("Larder's file is 8 days old, more than the 7 days", StringComparison.Ordinal)));

        IReadOnlyList<Product> held = station.Session.Products;
        await view.CheckSourcesAsync();
        Assert.Same(held, station.Session.Products); // Held already: nothing to load for.

        MakeAgain(station, f => f["madeAt"] = station.Clock.Now);
        await view.CheckSourcesAsync();
        Assert.All(station.Session.Products, p => Assert.DoesNotContain(p.Holds, h => h.Contains("days old", StringComparison.Ordinal)));
        Assert.Equal((string.Empty, false), (view.AgeNote, view.AgeHolds));
    }

    /// <summary>A station started on an old file says so at once, and one that grows too old between two checks is held in the same words.</summary>
    [Fact]
    public void AnOldFileIsSaidAsTheStationStarts()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, f => f["madeAt"] = "2027-01-18T12:00:00Z"); // two days before this station's clock

        Assert.StartsWith("Larder's file is 2 days old, ", station.View.AgeNote, StringComparison.Ordinal);
        Assert.Null(station.Session.HoldNow(station.Clock.Now));
        Assert.StartsWith("Larder's file is 8 days old, more than the 7 days", station.Session.HoldNow(station.Clock.Now.AddDays(6)), StringComparison.Ordinal);
    }

    /// <summary>What was stopped in the next file still reaches the counter with it.</summary>
    [Fact]
    public async Task AStopInTheNextFileIsLoaded()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        IReadOnlyList<Product> loaded = station.Session.Products;

        MakeAgain(station, f =>
        {
            f["madeAt"] = station.Clock.Now;
            Product(f, "roasted-almonds")["stops"] = Product(f, "cherry-chews")["stops"]!.DeepClone();
        });
        await station.View.CheckSourcesAsync();

        Assert.NotSame(loaded, station.Session.Products);
        Assert.NotEmpty(station.Session.Products.Single(p => p.Code == "1001").Larder!.File!.Product("example:roasted-almonds", out _)!.Stops);
    }

    [Fact]
    public async Task AFileDatedAheadSaysThatAClockIsWrong()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        DateTimeOffset first = station.Clock.Now;
        MakeAgain(station, f => f["madeAt"] = first.AddDays(2));

        await station.View.CheckSourcesAsync();
        Assert.StartsWith("Larder's file is dated Jan 22, 2027, ", station.View.AgeNote, StringComparison.Ordinal);
        Assert.EndsWith("ahead of this computer's clock when it was read. Check this clock first: it dates the labels.", station.View.AgeNote, StringComparison.Ordinal);
        Assert.False(station.View.AgeHolds);

        // It ages all the same, from the day it came, and is still said to be dated wrong.
        station.Clock.Now = first.AddDays(3);
        await station.View.CheckSourcesAsync();
        Assert.Equal(first, station.Session.FactsConfirmed);
        Assert.StartsWith("Larder's file is 3 days old, ", station.View.AgeNote, StringComparison.Ordinal);
        Assert.Contains("ahead of this computer's clock", station.View.AgeNote, StringComparison.Ordinal);
    }

    /// <summary>A file that is gone is printed from the copy, as old as the file was; the status line does not say that anything confirmed it.</summary>
    [Fact]
    public async Task TheCopyOfAFileThatIsGoneIsAsOldAsTheFile()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        MakeAgain(station, f => f["madeAt"] = station.Clock.Now.AddHours(-3));
        await station.View.CheckSourcesAsync();
        File.Delete(Snapshot(station));

        await station.View.CheckSourcesAsync();

        Assert.True(station.Session.FactsFromCopy);
        Assert.Contains("; facts from this station's copy, 3 h old", station.View.StatusMessage, StringComparison.Ordinal);
        Assert.DoesNotContain("confirmed", station.View.StatusMessage, StringComparison.Ordinal);
    }

    // ---- Stations ----

    private static DesignerViewModel Design(TempFolder temp, Action<JsonNode>? change = null, Action<DesignerViewModel>? before = null, DateTimeOffset? now = null)
    {
        (_, string config) = Shop(temp, change);
        TestStation desk = TestStation.Own(temp.File("desk"), config);
        desk.Clock.Now = now ?? new DateTimeOffset(2027, 1, 15, 20, 0, 0, TimeSpan.Zero); // the day the example was made
        DesignerViewModel design = desk.Design();
        design.Start(null);
        design.ProductsPath = "list.csv";
        before?.Invoke(design);
        design.ChooseFacts(Path.Combine(design.Config!.BaseDirectory, "north.json"));
        return design;
    }

    private static PartEntry Part(DesignerViewModel design) => design.Part[nameof(StationPart.Facts)];

    private static ProductSourceSpec Products(DesignerViewModel design) => design.SelectedStation!.Products;

    [Fact]
    public async Task TheFileIsChosenAndSaidToBeThisStoresOnTheScreen()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp);
        Assert.Equal(("north.json", true, false, false, false), (design.FactsPath, design.HasLarder, design.HasFactsTable, design.LinksByColumn, design.LinksByFile));
        Assert.Equal(("Not chosen yet", "This station is at Example Market, North Street"), (design.LarderStore, design.LarderStoreOffer));
        Assert.Equal(("Say whether this station is at Example Market, North Street, the store the file is for: one item number can be a different product at each store.", NoticeKind.Waiting),
            (design.FactsNote, design.FactsKind));
        Assert.Equal("1 problem", Part(design).Note); // no station loads it until that is said
        Assert.Contains(Part(design).Problems, p => p.Blocks && p.Text.Contains("does not say which store this station is at", StringComparison.Ordinal));

        design.UseLarderStoreCommand.Execute(null);
        Assert.Equal("north", Products(design).Facts!.Site);
        Assert.Equal(("Example Market, North Street (north)", false), (design.LarderStore, design.OffersLarderStore));
        Assert.EndsWith("It lists 5 of the station's 6 products. Without: 9999.", design.FactsNote, StringComparison.Ordinal);
        Assert.StartsWith("Made Jan 15, 2027, ", design.FactsNote, StringComparison.Ordinal);
        Assert.Equal("north.json: for 5 of 6 products.", Part(design).Summary);
        Assert.DoesNotContain(Part(design).Problems, p => p.Blocks);

        // What Larder gives is not asked of the list, and its own fields are there to put in a design.
        Assert.DoesNotContain(design.StationColumns, c => c.Field is "ingredients" or "allergens" or "approval");
        Assert.Contains("{statements}", design.Fields);

        await design.SaveStationsCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        LoadResult saved = ConfigLoader.Load(Path.Combine(design.Config!.BaseDirectory, "gumption.jsonc"));
        Assert.True(saved.Ok, string.Join(Environment.NewLine, saved.Issues));
        Assert.Equal(("north.json", "north"), (saved.Config!.Stations[0].Products.Facts!.Table, saved.Config.Stations[0].Products.Facts!.Site));
    }

    /// <summary>A file nobody makes any more reads as well as ever, so its age is said where it is chosen (D86).</summary>
    [Theory]
    [InlineData(20, "Made Jan 15, 2027, ", "Larder's file is 20 h old", false)]
    [InlineData(30, "Made Jan 15, 2027, ", "Larder's file is 30 h old, and what was stopped or corrected since is not known here. Labels are held after 7 days. It lists", true)]
    [InlineData(-30, "Made Jan 15, 2027, ", "ahead of this computer's clock", true)]
    public void StationsSaysHowOldTheFileIs(int hours, string made, string age, bool said)
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp, now: new DateTimeOffset(2027, 1, 15, 14, 30, 0, TimeSpan.Zero).AddHours(hours));
        design.UseLarderStoreCommand.Execute(null);

        Assert.StartsWith(made, design.FactsNote, StringComparison.Ordinal);
        Assert.Equal(said, design.FactsNote.Contains(age, StringComparison.Ordinal));
        Assert.Equal(NoticeKind.Caution, design.FactsKind); // one product is not in it, whatever its age
    }

    /// <summary>With no product list read yet there is nothing to count, and the age is said all the same.</summary>
    [Theory]
    [InlineData(20, NoticeKind.None)]
    [InlineData(30, NoticeKind.Caution)]
    public void TheAgeIsSaidBeforeAnyProductListIsRead(int hours, NoticeKind kind)
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp, now: new DateTimeOffset(2027, 1, 15, 14, 30, 0, TimeSpan.Zero).AddHours(hours), before: d => d.ProductsPath = "not-there.csv");
        design.UseLarderStoreCommand.Execute(null);

        Assert.EndsWith("Once the station's product list is read, how many of its products the file lists is said here.", design.FactsNote, StringComparison.Ordinal);
        Assert.Equal((kind, kind == NoticeKind.Caution), (design.FactsKind, design.FactsNote.Contains("Larder's file is 30 h old", StringComparison.Ordinal)));
    }

    /// <summary>The times set beside it are the ones it goes by, and a file that lists every product is good until it is old.</summary>
    [Fact]
    public void WhatIsSaidOfTheFileGoesByTheTimesJustSet()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp, now: new DateTimeOffset(2027, 1, 16, 20, 30, 0, TimeSpan.Zero), before: d =>
        {
            File.WriteAllText(Path.Combine(d.Config!.BaseDirectory, "one.csv"), "itemNumber,name,price,uom,fixedWeight\n1001,ALMONDS RSTD,7.99,FW,8\n");
            d.ProductsPath = "one.csv";
        });
        design.UseLarderStoreCommand.Execute(null);
        Assert.Contains("Larder's file is 30 h old", design.FactsNote, StringComparison.Ordinal);
        NoticeKind old = design.FactsKind;

        design.WarnAfterHours = "48";
        Assert.DoesNotContain("old", design.FactsNote, StringComparison.Ordinal);
        Assert.Equal((NoticeKind.Caution, NoticeKind.Good), (old, design.FactsKind));

        design.HoldAfterDays = "1";
        Assert.Contains("No label prints until this station has a newer one.", design.FactsNote, StringComparison.Ordinal);
    }

    /// <summary>What named a table's columns goes with the table, and comes back with it.</summary>
    [Fact]
    public void ATablesSettingsGoAndComeBack()
    {
        using var temp = new TempFolder();
        string table = string.Empty, set = string.Empty;
        DesignerViewModel design = Design(temp, before: d =>
        {
            File.WriteAllText(Path.Combine(d.Config!.BaseDirectory, "facts.csv"), "item,ingredients,allergens,size,ok\n1001,Almonds.,Contains: Almonds.,8 oz,yes\n");
            d.ChooseFacts(Path.Combine(d.Config.BaseDirectory, "facts.csv"));
            d.FactsProductColumn = "item";
            d.FactsListColumn = "itemNumber";
            d.SelectedStation!.Products.Columns["ingredients"] = "facts.ingredients|ingredients";
            d.SelectedStation.Products.Columns["size"] = "size|facts.size";
            d.SelectedStation.Products.Columns["approval"] = "facts.ok";
            d.SelectedStation.Products.ItemValuesColumns["approval"] = "ok";
            d.FactsInUse = "now";
            (table, set) = (d.FactsPath, JsonSerializer.Serialize(d.SelectedStation.Products));
        });

        Assert.Equal(["size=size"], Products(design).Columns.Where(c => c.Key is "ingredients" or "size" or "approval").Select(c => $"{c.Key}={c.Value}"));
        Assert.DoesNotContain("approval", Products(design).ItemValuesColumns.Keys);
        Assert.Null(Products(design).Facts!.Site);

        design.FactsPath = table;
        Assert.Equal(set, JsonSerializer.Serialize(Products(design)));

        design.FactsPath = "north.json";
        design.FactsPath = string.Empty;
        Assert.Null(Products(design).Facts);
        design.FactsPath = table;
        Assert.Equal(set, JsonSerializer.Serialize(Products(design)));
    }

    [Fact]
    public void AnotherStoresFileSaysWhoseItIs()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp);
        design.UseLarderStoreCommand.Execute(null);

        Write(design.Config!.BaseDirectory, f => (f["site"]!["id"], f["site"]!["name"]) = ("south", "Example Market, South Street"));
        File.Move(Path.Combine(design.Config.BaseDirectory, "north.json"), Path.Combine(design.Config.BaseDirectory, "south.json"));
        design.FactsPath = "south.json";

        Assert.Equal(("The file is for Example Market, South Street, and this station is set to north. Choose that store's file, or say that the station is at Example Market, South Street.", NoticeKind.Waiting),
            (design.FactsNote, design.FactsKind));
        Assert.Equal(("north", "This station is at Example Market, South Street"), (design.LarderStore, design.LarderStoreOffer));
    }

    [Theory]
    [InlineData("half", "Larder's file cannot be read here: it is not whole, or not JSON")]
    [InlineData("later", "Larder's file cannot be read here: it is in the format \"larder.snapshot/2\", and this version of Gumption reads larder.snapshot/1")]
    public void AFileThatCannotBeReadSaysWhy(string what, string says)
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp, change: f => f["format"] = what == "later" ? "larder.snapshot/2" : "larder.snapshot/1", before: d =>
        {
            string file = Path.Combine(d.Config!.BaseDirectory, "north.json");
            File.WriteAllText(file, what == "half" ? File.ReadAllText(file)[..500] : File.ReadAllText(file));
        });

        Assert.StartsWith(says, design.FactsNote, StringComparison.Ordinal);
        Assert.Equal((NoticeKind.Caution, false), (design.FactsKind, design.OffersLarderStore));
    }

    [Fact]
    public void AProductTheFileHasWrongIsSaid()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp, f => Product(f, "potato-chips")["versions"]![0]!.AsObject().Remove("name"));
        design.UseLarderStoreCommand.Execute(null);

        Assert.Contains("1 product in it cannot be read, the first: example:potato-chips is not as the format has it", design.FactsNote, StringComparison.Ordinal);
        Assert.Equal(NoticeKind.Caution, design.FactsKind);
    }

    // ---- the Design screen ----

    /// <summary>An element that prints a statement has a face for its bold words to be given, though the design has no run of its own.</summary>
    [Fact]
    public void AStatementsBoldFaceIsAskedForWhereLarderIsRead()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        ZoneViewModel statements = design.Zones.Single(z => z.Id == "ingredients");
        ZoneViewModel name = design.Zones.First(z => z.Text.Contains("{name}", StringComparison.Ordinal));

        Assert.True(statements.ShowsBoldFace);
        Assert.StartsWith("Larder says which words of a statement are bold", statements.BoldFaceNote, StringComparison.Ordinal);
        Assert.False(name.ShowsBoldFace);

        statements.UseBoldFaceCommand.Execute(null);
        Assert.Empty(statements.BoldFaceNote);
        statements.RemoveBoldFaceCommand.Execute(null);

        design.FactsPath = string.Empty;
        Assert.False(statements.ShowsBoldFace);
    }
}
