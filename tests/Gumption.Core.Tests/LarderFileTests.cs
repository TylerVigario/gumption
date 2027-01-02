using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>A made-up store whose labels come from Larder's own example of its file, changed as a test needs.</summary>
internal sealed class LarderStore : IDisposable
{
    public static readonly string Example = Path.Combine(Repo.Root, "third_party", "larder-snapshot", "example.json");

    /// <summary>A day on which the trail mix on hand may be of either recipe.</summary>
    public static readonly DateTime Day = new(2027, 1, 20);

    private readonly TempFolder _temp = Fixture.Temp();
    private readonly bool _measured;

    /// <param name="measured">Whether the items are as big as the example says (D87). Without it nobody has measured one, and a package is as the design has it.</param>
    public LarderStore(Action<JsonNode>? change = null, string? items = null, bool measured = false)
    {
        _measured = measured;
        Snapshot = Path.Combine(_temp.Path, "north.json");
        Write(change);
        File.WriteAllText(Path.Combine(_temp.Path, "items.csv"), items ?? string.Join('\n',
            "code,name,price,uom,net_wt",
            "1001,ALMONDS RSTD 8OZ,7.99,FW,8",
            "1004,CHIPS,3.49,FW,5",
            "1005,TRAIL MIX CHOC,8.99,FW,10",
            "1006,TRAIL MIX OLD,7.99,FW,10",
            "1007,MINTS SF,2.99,FW,2",
            "1008,CHERRY CHEWS,3.99,FW,6",
            "1009,SPECIAL,4.99,FW,5",
            "1010,COFFEE,12.99,FW,12",
            "1011,WALNUTS,9.99,FW,16",
            "0012,GIFT CARD,25.00,EA,0",
            "9999,NEW THING,1.99,FW,4",
            string.Empty));
        Config = Fixture.Load();
        Station = Config.FindStation("north")!;
        Station.TemplateCodes.Clear();
        Station.Products.Path = Path.Combine(_temp.Path, "items.csv");
        Station.Products.Columns.Clear();
        foreach ((string field, string column) in new[] { ("itemNumber", "code"), ("name", "name"), ("price", "price"), ("uom", "uom"), ("fixedWeight", "net_wt") })
        {
            Station.Products.Columns[field] = column;
        }

        Station.Products.Facts = new FactsSpec { Table = Snapshot, Site = "north" };
    }

    public string Folder => _temp.Path;

    public string Snapshot { get; }

    public LabelConfig Config { get; }

    public StationProfile Station { get; }

    public void Write(Action<JsonNode>? change = null) => File.WriteAllText(Snapshot, Changed(file =>
    {
        if (!_measured)
        {
            file.Unmeasured();
        }

        change?.Invoke(file);
    }));

    public static string Changed(Action<JsonNode>? change)
    {
        JsonNode file = JsonNode.Parse(File.ReadAllText(Example))!;
        change?.Invoke(file);
        return file.ToJsonString();
    }

    public ProductLoadResult Load() => ProductLoader.Load(Config, Station);

    public Product Product(string code) => Load().Products.Single(p => p.Code == code);

    public void Dispose() => _temp.Dispose();
}

internal static class LarderEdits
{
    public static JsonNode Of(this JsonNode file, string product) => file["products"]!.AsArray().Single(p => (string?)p!["product"] == $"example:{product}")!;

    public static JsonNode Version(this JsonNode file, string product, int at = 0) => file.Of(product)["versions"]![at]!;

    public static JsonNode Item(this JsonNode file, string item) => file["items"]!.AsArray().First(i => (string?)i!["item"] == item)!;

    /// <summary>Every item as if nobody had measured a package of it.</summary>
    public static void Unmeasured(this JsonNode file)
    {
        foreach (JsonNode? item in file["items"]!.AsArray())
        {
            item!.AsObject().Remove("package");
        }
    }
}

/// <summary>
/// Reading Larder's file (D84): a file that is not whole, not in the format or not for this store
/// gives nothing, one product that is not as it should be stops itself alone, and what the
/// format adds later does not stop a reader that does not know it.
/// </summary>
public sealed class LarderFileTests
{
    private static LarderFile Read(Action<JsonNode>? change = null) => LarderFile.Read(Encoding.UTF8.GetBytes(LarderStore.Changed(change)));

    [Fact]
    public void TheExampleIsReadWhole()
    {
        LarderFile file = LarderFile.Read(File.ReadAllBytes(LarderStore.Example));

        Assert.Equal(("north", "Example Market, North Street"), (file.Site.Id, file.Site.Name));
        Assert.Equal(new DateTimeOffset(2027, 1, 15, 6, 30, 0, TimeSpan.FromHours(-8)), file.MadeAt);
        Assert.Equal(12, file.ItemCount);
        Assert.Empty(file.Problems);
        using JsonDocument raw = JsonDocument.Parse(File.ReadAllText(LarderStore.Example));
        foreach (string id in raw.RootElement.GetProperty("products").EnumerateArray().Select(p => p.GetProperty("product").GetString()!))
        {
            Assert.NotNull(file.Product(id, out string? problem));
            Assert.Null(problem);
        }
    }

    [Theory]
    [InlineData("north.json", true)]
    [InlineData(@"\\server\share\NORTH.JSON ", true)]
    [InlineData("facts.csv", false)]
    [InlineData("facts.xlsx", false)]
    [InlineData("", false)]
    public void ItsNameSaysWhatItIs(string name, bool larder) => Assert.Equal(larder, LarderFile.IsNamed(name));

    [Theory]
    [InlineData("", "not whole, or not JSON")]
    [InlineData("{\"format\": \"larder.snapshot/1\", \"madeAt\": \"2027-01-", "not whole, or not JSON")]
    [InlineData("[]", "does not say that it is in the format larder.snapshot/1")]
    [InlineData("{\"format\": \"larder.snapshot/2\"}", "is in the format \"larder.snapshot/2\", and this version of Gumption reads larder.snapshot/1")]
    [InlineData("{\"format\": \"larder.snapshot/1\"}", "is not as the format larder.snapshot/1 has it")]
    [InlineData("{\"format\": \"larder.snapshot/1\", \"format\": \"larder.snapshot/1\"}", "not whole, or not JSON")]
    public void AFileThatIsNotWholeIsNotRead(string text, string why)
    {
        InvalidDataException refused = Assert.Throws<InvalidDataException>(() => LarderFile.Read(Encoding.UTF8.GetBytes(text)));

        Assert.Contains(why, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AMarkOfUtf8AtItsStartIsNoFault() =>
        Assert.Equal("north", LarderFile.Read([.. Encoding.UTF8.Preamble, .. File.ReadAllBytes(LarderStore.Example)]).Site.Id);

    public static TheoryData<string, string> NotAsTheFormatHasIt => new()
    {
        { "site", "is not as the format" },
        { "madeAt", "is not as the format" },
        { "items", "is not as the format" },
        { "products", "is not as the format" },
    };

    [Theory]
    [MemberData(nameof(NotAsTheFormatHasIt))]
    public void AFileWithAPartMissingIsNotRead(string part, string why) =>
        Assert.Contains(why, Assert.Throws<InvalidDataException>(() => Read(f => f.AsObject().Remove(part))).Message, StringComparison.Ordinal);

    [Fact]
    public void AnItemThatIsTwoThingsFromOneDayIsNotRead()
    {
        InvalidDataException refused = Assert.Throws<InvalidDataException>(() => Read(f => f["items"]!.AsArray().Add(f.Item("1009").DeepClone())));

        Assert.Equal("it says twice from one day what item 1009 is", refused.Message);
    }

    /// <summary>What the format adds later, a reader that does not know it passes over.</summary>
    [Fact]
    public void WhatItDoesNotKnowIsPassedOver()
    {
        LarderFile file = Read(f =>
        {
            f["added"] = "later";
            f["site"]!["added"] = 1;
            f.Item("1001")["added"] = new JsonArray(1, 2);
            f.Version("roasted-almonds")["statements"]!["statements"]![0]!["added"] = new JsonObject { ["a"] = 1 };
        });

        Assert.Empty(file.Problems);
    }

    /// <summary>One product's mistake stops that product and no other, and never hides another's stop.</summary>
    [Theory]
    [InlineData("name")]
    [InlineData("front")]
    [InlineData("words")]
    [InlineData("null words")]
    [InlineData("no identity")]
    [InlineData("no statements")]
    [InlineData("no versions")]
    [InlineData("no ingredients")]
    [InlineData("bold")]
    [InlineData("needed without words")]
    [InlineData("order")]
    [InlineData("day")]
    [InlineData("twice")]
    public void AProductThatIsNotAsItShouldBeStopsItselfAlone(string mistake)
    {
        LarderFile file = Read(f =>
        {
            JsonNode version = f.Version("trail-mix");
            JsonNode statements = version["statements"]!;
            switch (mistake)
            {
                case "name": version.AsObject().Remove("name"); break;
                case "front": version.AsObject().Remove("front"); break;
                case "words": statements["statements"]![0]!["statement"]!["words"] = "  "; break;
                case "null words": statements["statements"]![0]!["statement"]!["words"] = null; break;
                case "no identity": version["front"]!.AsObject().Remove("identity"); break;
                case "no statements": statements.AsObject().Remove("statements"); break;
                case "no versions": f.Of("trail-mix")["versions"] = new JsonArray(); break;
                case "no ingredients": statements["statements"]!.AsArray().RemoveAt(0); break;
                case "bold": statements["disclosures"]![1]!["statement"]!["bold"] = "DANGER:"; break;
                case "needed without words": statements["disclosures"]![1]!.AsObject().Remove("statement"); break;
                case "order": version["version"] = 2; break;
                case "day": version["from"] = "June"; break;
                case "twice": f["products"]!.AsArray().Add(f.Of("trail-mix").DeepClone()); break;
            }
        });

        Assert.Null(file.Product("example:trail-mix", out string? problem));
        Assert.NotNull(problem);
        Assert.Contains("example:trail-mix is not as the format has it, and prints no label", Assert.Single(file.Problems), StringComparison.Ordinal);
        Assert.NotEmpty(file.Product("example:cherry-chews", out _)!.Stops);
    }

    // ---- the store, and the station's copy ----

    [Theory]
    [InlineData("south", "south")]
    [InlineData("North", "North")]
    [InlineData(null, "no store")]
    public void AnotherStoresFileIsNotTaken(string? site, string said)
    {
        using var store = new LarderStore();
        store.Station.Products.Facts!.Site = site;

        ProductLoadResult read = store.Load();

        Assert.Contains(read.Problems, p => p.Contains($"it is for Example Market, North Street (north), and this station is set to {said}", StringComparison.Ordinal));
        Assert.All(read.Products, p => Assert.Equal("no whole file from Larder could be read", p.NoFacts));
    }

    [Fact]
    public void AListsProductsAreFoundByTheirNumbersAsText()
    {
        using var store = new LarderStore(items: "code,name,price,uom,net_wt\n0012,GIFT CARD,1,EA,0\n12,OTHER,1,FW,1\n1001,ALMONDS,1,FW,8\n");

        Assert.Equal(["Larder's file has it as no food", "Larder's file does not list it", null], store.Load().Products.Select(p => p.NoFacts));
    }

    private static readonly DateTimeOffset T0 = new(2027, 1, 20, 8, 0, 0, TimeSpan.Zero);

    private static OfflineFactsSource Offline(LarderStore store, TestClock clock) =>
        new(ProductSources.Facts(store.Config, store.Station.Products)!, new FactsCopyStore(Path.Combine(store.Folder, "copy")), new OfflineSpec(), clock);

    /// <summary>The copy has the file whole, stops and all; and a file that is no good leaves it as it was.</summary>
    [Theory]
    [InlineData("gone")]
    [InlineData("half")]
    [InlineData("format")]
    [InlineData("store")]
    public void AStationGoesOnFromTheLastWholeFile(string what)
    {
        using var store = new LarderStore();
        var clock = new TestClock(T0);
        ProductLoadResult first = ProductLoader.Load(store.Station.Products, ProductSources.Items(store.Config, store.Station.Products), Offline(store, clock));
        switch (what)
        {
            case "gone": File.Delete(store.Snapshot); break;
            case "half": File.WriteAllText(store.Snapshot, File.ReadAllText(store.Snapshot)[..2000]); break;
            case "format": store.Write(f => f["format"] = "larder.snapshot/2"); break;
            case "store": store.Write(f => f["site"]!["id"] = "south"); break;
        }

        clock.Now = T0.AddHours(3);
        ProductLoadResult then = ProductLoader.Load(store.Station.Products, ProductSources.Items(store.Config, store.Station.Products), Offline(store, clock));

        Assert.Null(first.FactsCopyConfirmed);
        Assert.Equal(new DateTimeOffset(2027, 1, 15, 14, 30, 0, TimeSpan.Zero), then.FactsCopyConfirmed); // when it was made, and not when it was read (D86)
        Product almonds = then.Products.Single(p => p.Code == "1001");
        Assert.Null(almonds.NoFacts);
        Assert.Equal("example:roasted-almonds", almonds.Larder!.On(new DateOnly(2027, 1, 20))!.Product);
        Assert.NotEmpty(then.Products.Single(p => p.Code == "1008").Larder!.File!.Product("example:cherry-chews", out _)!.Stops);
    }

    /// <summary>An old file put back would let what was stopped since print again.</summary>
    [Fact]
    public void AnOlderFileThanTheStationHasIsNotTaken()
    {
        using var store = new LarderStore();
        var clock = new TestClock(T0);
        Offline(store, clock).Load();
        store.Write(f =>
        {
            f["madeAt"] = "2027-01-01T06:30:00-08:00";
            f.Of("cherry-chews")["stops"] = new JsonArray();
        });

        FactsLoad older = Offline(store, clock).Load();

        Assert.NotNull(older.CopyConfirmed);
        Assert.NotEmpty(older.Copy.Larder!.Product("example:cherry-chews", out _)!.Stops);
        Assert.Contains(older.Problems, p => p.Contains("it was made 2027-01-01", StringComparison.Ordinal) && p.Contains("have Larder make it again", StringComparison.Ordinal));

        store.Write(f => f["madeAt"] = "2027-01-16T06:30:00-08:00");
        Assert.Null(Offline(store, clock).Load().CopyConfirmed);
    }

    /// <summary>A file made by a clock that was years ahead does not keep every file after it out.</summary>
    [Fact]
    public void AFileFromADayToComeDoesNotHoldBackTheNext()
    {
        using var store = new LarderStore(f => f["madeAt"] = "2031-01-15T06:30:00-08:00");
        var clock = new TestClock(T0);
        Offline(store, clock).Load();
        store.Write();

        FactsLoad next = Offline(store, clock).Load();

        Assert.Null(next.CopyConfirmed);
        Assert.Equal(2027, next.Copy.Larder!.MadeAt.Year);
    }

    /// <summary>A station that read a table before, and now another store's file, prints from neither's leavings.</summary>
    [Fact]
    public void ACopyOfATableIsReadAsItWas()
    {
        using TempFolder dir = Fixture.Temp();
        FactsCopy table = new FactsTableSource(new FactsSpec { Table = "t" }, Path.Combine(Fixture.Folder, "facts", "products.csv"), null).Read();

        Assert.Equal(FactsCopy.CurrentFormat, FactsCopy.FromJson(table.ToJson()).Format);
        Assert.DoesNotContain("\"larder\"", Encoding.UTF8.GetString(table.ToJson()), StringComparison.Ordinal);
    }

    // ---- the configuration ----

    private static IReadOnlyList<ConfigIssue> Issues(Action<ProductSourceSpec> change)
    {
        using var store = new LarderStore();
        change(store.Station.Products);
        return [.. ConfigLoader.ValidateStation(store.Config, store.Station).Where(i => i.Where.Contains(".products", StringComparison.Ordinal))];
    }

    [Fact]
    public void AStationThatReadsItNeedsNothingElse() => Assert.Empty(Issues(_ => { }));

    [Fact]
    public void AStationSaysWhichStoreItIsAt() =>
        Assert.Contains("does not say which store this station is at", Assert.Single(Issues(p => p.Facts!.Site = " ")).Message, StringComparison.Ordinal);

    [Theory]
    [InlineData("approval", "ok", IssueSeverity.Error, "asks which rows are approved")]
    [InlineData("ingredients", "facts.ingredients", IssueSeverity.Error, "names a column of a facts table")]
    [InlineData("size", "size|facts.size", IssueSeverity.Error, "names a column of a facts table")]
    [InlineData("ingredients", "what is in it", IssueSeverity.Warning, "is not used at this station")]
    public void AColumnThatWouldNotPrintIsSaid(string field, string column, IssueSeverity severity, string why)
    {
        ConfigIssue issue = Assert.Single(Issues(p => p.Columns[field] = column));

        Assert.Equal(severity, issue.Severity);
        Assert.Contains(why, issue.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsOfATableAreSaidToBeUnused() =>
        Assert.Contains("keys, encoding are for a table", Assert.Single(Issues(p =>
        {
            p.Facts!.Keys = "keys.csv";
            p.Facts.Encoding = "windows-1252";
        })).Message, StringComparison.Ordinal);

    [Fact]
    public void AStationIsNotAskedForWhatLarderGives()
    {
        using var store = new LarderStore();

        IReadOnlyList<string> fields = DesignFields.ProductFields(store.Config, store.Station);

        Assert.DoesNotContain(fields, f => f is "ingredients" or "allergens" or "warnings" or "noIngredientList" or "approval");
        Assert.Contains("price", fields);
    }
}
