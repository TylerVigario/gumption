using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Xunit;

namespace Gumption.Tests;

public sealed class CsvTests
{
    [Fact]
    public void HandlesWhatIngredientStatementsContain()
    {
        string text = "﻿code,ingredients\r\n" +
                      "101,\"Sugar, cocoa butter, milk (\"\"whole\"\"), salt\"\r\n" +
                      "102,\"Line one\r\nline two\"\r\n";
        CsvTable t = CsvTable.Parse(text);

        Assert.Equal(["code", "ingredients"], t.Header);
        Assert.Equal(2, t.Rows.Count);
        Assert.Equal("Sugar, cocoa butter, milk (\"whole\"), salt", t.Get(t.Rows[0], "ingredients"));
        Assert.Equal("Line one\r\nline two", t.Get(t.Rows[1], "ingredients"));
        Assert.Empty(t.Problems);
    }

    [Fact]
    public void TheByteOrderMarkDoesNotStickToTheFirstHeader()
    {
        CsvTable t = CsvTable.Parse("﻿product,status\r\nx,current\r\n");
        Assert.True(t.HasColumn("product"));
    }

    [Fact]
    public void ARaggedRowIsReported()
    {
        CsvTable t = CsvTable.Parse("a,b\n1,2,3\n");
        Assert.Single(t.Problems);
    }
}

public sealed class ProductLoaderTests
{
    [Fact]
    public void TheCurrentFactsRowIsUsedAndASupersededOneIsIgnored()
    {
        Product cashews = Fixture.Products("north").Single(p => p.Code == "100002");
        Assert.StartsWith("Cashews, sugar, honey", cashews.Get("ingredients"));
        Assert.Equal("facts.ingredients", cashews.Sources["ingredients"]);
    }

    [Fact]
    public void AnUnmappedCodeFallsBackToTheItemListAndSaysSo()
    {
        Product apricots = Fixture.Products("north").Single(p => p.Code == "100003");
        Assert.StartsWith("Apricots", apricots.Get("ingredients"));
        Assert.Equal("ingredients", apricots.Sources["ingredients"]);
        Assert.Contains(apricots.Notes, n => n.Contains("no facts mapping", StringComparison.Ordinal));
    }

    /// <summary>
    /// Registers numbered apart reuse codes, so a code another store's row names can be
    /// another product here. A store takes nothing from another store's rows; a code its own
    /// do not list has no facts, and says so.
    /// </summary>
    [Fact]
    public void AStoreTakesNoFactsFromAnotherStoresRowForTheSameCode()
    {
        IReadOnlyList<Product> products = SouthWith(
            keys: "site,code,product\r\nnorth,100001,almonds\r\nsouth,100006,brittle\r\n",
            items: "code,name,price,uom,net_wt\r\n100001,Roasted Almonds,8.49,FW,7\r\n100006,Peanut Brittle,6.99,FW,9\r\n");

        Product almonds = products.Single(p => p.Code == "100001");
        Assert.Equal(string.Empty, almonds.Get("ingredients"));
        Assert.Contains(almonds.Notes, n => n.Contains("no facts mapping", StringComparison.Ordinal));
        Assert.Equal("Sugar, corn syrup, peanuts, butter (cream, salt), baking soda.", products.Single(p => p.Code == "100006").Get("ingredients"));
    }

    /// <summary>
    /// At a station whose statements come from a facts table, a product with no facts has no
    /// ingredients unless something else gives them, and says how it gets them, for the label
    /// that is refused without (D20, D66). The fixture's empty tin is linked, and says that it
    /// needs none.
    /// </summary>
    [Fact]
    public void AProductWithNoFactsSaysHowItGetsItsIngredients()
    {
        IReadOnlyList<Product> products = SouthWith(
            keys: "site,code,product\r\nnorth,100001,almonds\r\nsouth,100006,brittle\r\n",
            items: "code,name,price,uom,net_wt\r\n100001,Roasted Almonds,8.49,FW,7\r\n100006,Peanut Brittle,6.99,FW,9\r\n");
        Assert.Equal(
            "it has no facts, so give south's code a row in the keys file naming its product, or give its ingredients in the item values",
            products.Single(p => p.Code == "100001").IngredientsGoIn);
        Assert.All(products, p => Assert.Empty(p.Holds)); // Its label is refused where it prints ingredients, and a shelf tag is not.

        IReadOnlyList<Product> north = Fixture.Products("north");
        Product apricots = north.Single(p => p.Code == "100003");
        Assert.Equal("ingredients", apricots.Sources["ingredients"]);
        Assert.Empty(apricots.Holds);
        Product tin = north.Single(p => p.Code == "100005");
        Assert.Equal(string.Empty, tin.Get("ingredients"));
        Assert.Equal("yes", tin.Get("noIngredientList"));
    }

    /// <summary>
    /// fallbackSite once lent another store's rows. The loader would skip it without a word
    /// now, changing what prints and leaving no trace why; so it is read, lends nothing, and
    /// is warned of, naming the way to give this store rows of its own.
    /// </summary>
    [Fact]
    public void AFallbackSiteLendsNothingAndIsWarnedOf()
    {
        LabelConfig config = Fixture.Load();
        StationProfile south = config.FindStation("south")!;
        south.Products.Facts!.FallbackSite = "north";

        ConfigIssue issue = Assert.Single(ConfigLoader.Validate(config), i => i.Where == "stations[south].products.facts.fallbackSite");
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Contains("north's keys are no longer lent for codes south does not list", issue.Message, StringComparison.Ordinal);
        Assert.Contains("--propose-keys north", issue.Message, StringComparison.Ordinal);

        Product almonds = SouthWith(
            keys: "site,code,product\r\nnorth,100001,almonds\r\n",
            items: "code,name,price,uom,net_wt\r\n100001,Roasted Almonds,8.49,FW,7\r\n",
            fallbackSite: "north").Single();
        Assert.Equal(string.Empty, almonds.Get("ingredients"));
        Assert.Contains(almonds.Notes, n => n.Contains("no facts mapping", StringComparison.Ordinal));
    }

    /// <summary>
    /// A row of a store's own with no product says the code is no product here, which is
    /// how a store records that another store's product under the same code is not its own.
    /// </summary>
    [Fact]
    public void AStoreRowWithNoProductSaysTheCodeHasNoFacts()
    {
        IReadOnlyList<Product> products = SouthWith(
            keys: "site,code,product\r\nnorth,100001,almonds\r\nsouth,100001,\r\nsouth,100006,brittle\r\n",
            items: "code,name,price,uom,net_wt\r\n100001,Roasted Almonds,8.49,FW,7\r\n100006,Peanut Brittle,6.99,FW,9\r\n");

        Product almonds = products.Single(p => p.Code == "100001");
        Assert.Equal(string.Empty, almonds.Get("ingredients"));
        Assert.Contains(almonds.Notes, n => n.Contains("the keys file names no product for south's code 100001, so it has no facts", StringComparison.Ordinal));
        Assert.StartsWith("it has no facts, so give south's code a row in the keys file", almonds.IngredientsGoIn, StringComparison.Ordinal);
        Assert.Equal("Sugar, corn syrup, peanuts, butter (cream, salt), baking soda.", products.Single(p => p.Code == "100006").Get("ingredients"));
    }

    /// <summary>
    /// The proposal offers another store's row only for a code this store has no row for:
    /// not one it lists, even with no product, and not one the other store has no product for.
    /// </summary>
    [Fact]
    public void TheProposalOffersAnotherStoresRowsOnlyForCodesThisStoreDoesNotList()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("keys.csv"),
            "site,code,product,note\r\nnorth,100001,almonds,\r\nnorth,100002,cashews,\r\nnorth,100009,brittle,\r\nnorth,100010,,not sold\r\n" +
            "south,100002,cashews,\r\nsouth,100009,,another product here\r\n");
        CsvTable keys = CsvTable.Load(dir.File("keys.csv"));
        Product[] items = [.. new[] { "100001", "100002", "100009", "100010", "100011" }.Select(code => Product.FromFields(code, new Dictionary<string, string> { ["name"] = $"Item {code}" }))];

        IReadOnlyList<KeysProposal.Row> rows = KeysProposal.For(keys, "south", "north", items, new Dictionary<string, string> { ["100001"] = "Almonds" });

        KeysProposal.Row row = Assert.Single(rows);
        Assert.Equal(new KeysProposal.Row("100001", "Item 100001", "almonds", "Almonds"), row);
    }

    /// <summary>
    /// The proposal is written in the keys file's own columns, so a row a person keeps is
    /// added to the file as it is, and the store then has the product as its own row.
    /// </summary>
    [Fact]
    public void AProposedRowCopiedIntoTheKeysFileGivesTheStoreItsFacts()
    {
        using TempFolder dir = Fixture.Temp();
        string keys = "site,code,product,note\r\nnorth,100001,almonds,\r\nsouth,100006,brittle,\r\n";
        string items = "code,name,price,uom,net_wt\r\n100001,Roasted Almonds,8.49,FW,7\r\n100006,Peanut Brittle,6.99,FW,9\r\n";
        File.WriteAllText(dir.File("keys.csv"), keys);
        IReadOnlyList<KeysProposal.Row> rows = KeysProposal.For(
            CsvTable.Load(dir.File("keys.csv")), "south", "north", SouthWith(keys, items), new Dictionary<string, string> { ["100001"] = "Almonds, Roasted" });

        string csv = KeysProposal.ToCsv(CsvTable.Load(dir.File("keys.csv")).Header, "south", "north", rows);
        Assert.Equal(
            "site,code,product,note\r\n" +
            "south,100001,almonds,\"north's product for this code; \"\"Roasted Almonds\"\" at south, \"\"Almonds, Roasted\"\" at north\"\r\n",
            csv.ReplaceLineEndings("\r\n"));

        string kept = keys + csv.ReplaceLineEndings("\r\n").Split("\r\n", 2)[1];
        Product almonds = SouthWith(kept, items).Single(p => p.Code == "100001");
        Assert.Equal("Almonds, sea salt.", almonds.Get("ingredients"));
        Assert.DoesNotContain(almonds.Notes, n => n.Contains("mapping", StringComparison.Ordinal));
        Assert.Equal("site,code,product\r\nsouth,100001,almonds\r\n", KeysProposal.ToCsv(["site", "code", "product"], "south", "north", rows).ReplaceLineEndings("\r\n"));
    }

    /// <summary>
    /// A keys file kept under names of its own is read by them (D81), and rows proposed for it are
    /// written in them. A note of its own is where the proposal's goes.
    /// </summary>
    [Fact]
    public void AKeysFileMayCallItsColumnsAnything()
    {
        const string keys = "Recipe,Store,PLU,Remarks,Changed\r\nalmonds,north,100001,,May\r\nbrittle,south,100006,,May\r\n";
        const string items = "code,name,price,uom,net_wt\r\n100001,Roasted Almonds,8.49,FW,7\r\n100006,Peanut Brittle,6.99,FW,9\r\n";
        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["site"] = "Store", ["code"] = " PLU ", ["product"] = "Recipe", ["note"] = "Remarks" };
        var spec = new FactsSpec { Table = "facts.csv", KeysColumns = named };
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("keys.csv"), keys);
        CsvTable table = CsvTable.Load(dir.File("keys.csv"));

        IReadOnlyList<Product> products = SouthWith(keys, items, keysColumns: named);
        IReadOnlyList<KeysProposal.Row> rows = KeysProposal.For(table, "south", "north", products, spec: spec);
        string csv = KeysProposal.ToCsv(table.Header, "south", "north", rows, spec).ReplaceLineEndings("\r\n");

        Assert.StartsWith("Sugar, corn syrup, peanuts", products.Single(p => p.Code == "100006").Get("ingredients"), StringComparison.Ordinal);
        Assert.Equal("Recipe,Store,PLU,Remarks,Changed\r\nalmonds,south,100001,\"north's product for this code; \"\"Roasted Almonds\"\" at south\",\r\n", csv);
        Assert.Equal("Store,PLU,Recipe,Remarks\r\n", KeysProposal.ToCsv([], "south", "north", [], spec).ReplaceLineEndings("\r\n"));
        Assert.Equal("Almonds, sea salt.", SouthWith(keys + csv.Split("\r\n", 2)[1], items, keysColumns: named).Single(p => p.Code == "100001").Get("ingredients"));
    }

    /// <summary>A column it does not have is said by both names, and one that is not a keys file's is refused before it is relied on.</summary>
    [Fact]
    public void AKeysColumnThatIsNotThereIsSaid()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("keys.csv"), "Store,code,Recipe\r\nsouth,1,almonds\r\n");
        var spec = new FactsSpec { Table = "facts.csv", Site = "south", KeysColumns = new(StringComparer.OrdinalIgnoreCase) { ["site"] = "Store", ["code"] = "PLU" } };
        FactsCopy copy = new FactsTableSource(spec, Path.Combine(Fixture.Folder, "facts", "products.csv"), dir.File("keys.csv")).Read();

        Assert.Equal(
            [$"{dir.File("keys.csv")}: there is no column \"PLU\", which keysColumns names for the keys file's code", $"{dir.File("keys.csv")}: there is no column \"product\", which every keys file has"],
            copy.Faults!);

        LabelConfig config = Fixture.Load();
        FactsSpec south = config.FindStation("south")!.Products.Facts!;
        south.KeysColumns["Code"] = "PLU";
        Assert.DoesNotContain(ConfigLoader.Validate(config), i => i.Where.Contains("keysColumns", StringComparison.Ordinal));
        south.KeysColumns["store"] = "Store";
        ConfigIssue issue = Assert.Single(ConfigLoader.Validate(config), i => i.Where.Contains("keysColumns", StringComparison.Ordinal));
        Assert.Equal((IssueSeverity.Error, "is not one a keys file is read for; those are site, code, product, note"), (issue.Severity, issue.Message));
    }

    private static IReadOnlyList<Product> SouthWith(string keys, string items, string? fallbackSite = null, Dictionary<string, string>? keysColumns = null)
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), items);
        File.WriteAllText(dir.File("keys.csv"), keys);
        File.Copy(Path.Combine(Fixture.Folder, "facts", "products.csv"), dir.File("facts.csv"));
        var facts = new FactsSpec { Table = "facts.csv", Keys = "keys.csv", Site = "south", FallbackSite = fallbackSite, KeysColumns = keysColumns ?? [] };
        var station = new StationProfile
        {
            Id = "south",
            Name = "South",
            Template = "standard",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["ingredients"] = "facts.ingredients" },
                Facts = facts,
            },
        };

        return ProductLoader.Load(new LabelConfig { BaseDirectory = dir.Path }, station).Products;
    }

    [Fact]
    public void AProductKeyInTheItemListWinsAndIsMatchedByExactHeader()
    {
        // An item list can carry "Product" (the name) beside "product" (the facts key).
        // The key column is matched case-sensitively, and when present it overrides the
        // keys file -- including leaving a code unmapped.
        LabelConfig fixture = Fixture.Load();
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"),
            "UPC,Product,UnitPrice,product\r\n" +
            "100001,Roasted Almonds,8.49,pistachios\r\n" +
            "100002,Honey Cashews,8.99,\r\n");
        File.Copy(Path.Combine(Fixture.Folder, "facts", "products.csv"), dir.File("facts.csv"));
        File.Copy(Path.Combine(Fixture.Folder, "facts", "keys.csv"), dir.File("keys.csv"));

        var config = new LabelConfig { Templates = fixture.Templates, BaseDirectory = dir.Path };
        var station = new StationProfile
        {
            Id = "south",
            Name = "South",
            Template = "standard",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "UPC", ["name"] = "Product", ["ingredients"] = "facts.ingredients" },
                Facts = new FactsSpec { Table = "facts.csv", Keys = "keys.csv", Site = "south" },
            },
        };

        IReadOnlyList<Product> products = ProductLoader.Load(config, station).Products;
        Assert.Equal("Roasted Almonds", products[0].Name);
        Assert.Equal("Pistachios, salt.", products[0].Get("ingredients"));
        Assert.Equal(string.Empty, products[1].Get("ingredients"));
        Assert.Contains(products[1].Notes, n => n.Contains("no facts key", StringComparison.Ordinal));
        Assert.StartsWith("it has no facts, so name its product in the item list's product column", products[1].IngredientsGoIn, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFactsTableAloneNeedsNoKeysFile()
    {
        // The simplest join: the item list carries the facts key itself.
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), "code,name,product\r\n1,Brittle,brittle\r\n2,Nothing,no-such-product\r\n");
        File.Copy(Path.Combine(Fixture.Folder, "facts", "products.csv"), dir.File("facts.csv"));

        var config = new LabelConfig { BaseDirectory = dir.Path };
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["ingredients"] = "facts.ingredients" },
                Facts = new FactsSpec { Table = "facts.csv" },
            },
        };

        IReadOnlyList<Product> products = ProductLoader.Load(config, station).Products;
        Assert.StartsWith("Sugar, corn syrup", products[0].Get("ingredients"));
        Assert.Contains(products[1].Notes, n => n.Contains("no current row for no-such-product", StringComparison.Ordinal));
    }

    [Fact]
    public void AnExpectedValueThatDoesNotMatchFlagsTheProductButKeepsItsFacts()
    {
        // Unlike an include filter, which would drop the row and leave the product
        // without statements, expect keeps the facts and asks for a look.
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), "code,name,product\r\n1,Brittle,brittle\r\n2,Pistachios,pistachios\r\n");
        File.Copy(Path.Combine(Fixture.Folder, "facts", "products.csv"), dir.File("facts.csv"));

        var config = new LabelConfig { BaseDirectory = dir.Path };
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["ingredients"] = "facts.ingredients" },
                Facts = new FactsSpec { Table = "facts.csv", Expect = new(StringComparer.OrdinalIgnoreCase) { ["label"] = "(?i)^(house)?$" } },
            },
        };

        IReadOnlyList<Product> products = ProductLoader.Load(config, station).Products;
        Assert.DoesNotContain(products[0].Notes, n => n.Contains("expects", StringComparison.Ordinal));
        Assert.Equal("Pistachios, salt.", products[1].Get("ingredients"));
        Assert.Contains(products[1].Notes, n => n.Contains("label for pistachios is \"resale\"", StringComparison.Ordinal));
    }

    [Fact]
    public void TheLoaderNeedsNoFiles()
    {
        // The core depends on the source interfaces, not on CSV: a register's database or
        // a facts service is another adapter. This one keeps its own map from item codes
        // to products, as a facts service does, so the item list carries no product key.
        var items = new MemoryItems("register", ["ItemNum", "ItemName", "Price"], [["7", "Brittle", "4.99"], ["8", "Unmapped", "1.00"]]);
        var facts = new MemoryFacts(new() { ["7"] = ("brittle", new() { ["ingredients"] = "Sugar, peanuts." }) });
        var spec = new ProductSourceSpec
        {
            Path = "not read",
            Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "ItemNum", ["name"] = "ItemName", ["price"] = "Price", ["ingredients"] = "facts.ingredients" },
        };

        IReadOnlyList<Product> products = ProductLoader.Load(spec, items, facts).Products;

        Assert.Equal("Sugar, peanuts.", products[0].Get("ingredients"));
        Assert.Equal("facts.ingredients", products[0].Sources["ingredients"]);
        Assert.Equal("brittle", products[0].Get("facts.key"));
        Assert.Equal("4.99", products[0].Price);
        Assert.Equal(string.Empty, products[1].Get("ingredients"));
        Assert.Contains(products[1].Notes, n => n.Contains("no facts mapping", StringComparison.Ordinal));
    }

    private sealed class MemoryItems(string source, string[] header, string[][] rows) : IItemSource
    {
        public string Source => source;

        public ItemList Load() => new(source, header, rows, []);
    }

    private sealed class MemoryFacts(Dictionary<string, (string Product, Dictionary<string, string> Columns)> map) : IFactsSource
    {
        public string Source => "memory";

        public FactsLoad Load() => FactsLoad.Read(new FactsCopy
        {
            Source = "memory",
            Products = map.Values.ToDictionary(v => v.Product, v => new FactsCopyProduct(v.Columns, []), StringComparer.OrdinalIgnoreCase),
            Map = map.ToDictionary(kv => kv.Key, kv => new FactsCopyMapping(kv.Value.Product), StringComparer.OrdinalIgnoreCase),
        });
    }

    [Fact]
    public void EachSiteKeepsItsOwnPrice()
    {
        Assert.Equal("7.99", Fixture.Products("north").Single(p => p.Code == "100001").Price);
        Assert.Equal("8.49", Fixture.Products("south").Single(p => p.Code == "100001").Price);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void AStationWithNoListIsToldSoNotReadAsTheSiteFolder(string path)
    {
        // An empty path resolves to the site's own folder, which a read refuses as "access
        // denied": a message that sends whoever reads it looking at the wrong thing.
        var spec = new ProductSourceSpec { Path = path };
        InvalidDataException ex = Assert.Throws<InvalidDataException>(() => ProductSources.Items(new LabelConfig(), spec));
        Assert.Equal("the station has no product list yet: its guided setup, or Stations, names one", ex.Message);
    }

    [Theory]
    [InlineData(7, "198")]   // 198.45 g
    [InlineData(14, "396")]  // 396.89 g: rounds down, never overstates
    [InlineData(12, "340")]
    public void GramsAreRoundedDown(double ounces, string grams)
    {
        Assert.Equal(grams, Math.Floor((ounces * ProductLoader.GramsPerOunce) + 1e-9).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }
}

public sealed class FieldFormatterTests
{
    private static FieldContext Context(DateTime packDate)
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        Product product = ProductLoader.Load(config, station).Products.Single(p => p.Code == "100001");
        return new FieldContext(product, station, config.FindTemplate("standard")!, packDate);
    }

    [Fact]
    public void ThePackDateCodeIsTwoDigitYearAndJulianDay()
    {
        Assert.Equal("26313", FieldFormatter.Expand("{packDate:yyjjj}", Context(new DateTime(2026, 11, 9))));
        Assert.Equal("27001", FieldFormatter.Expand("{packDate:yyjjj}", Context(new DateTime(2027, 1, 1))));
    }

    [Fact]
    public void PriceAndWeightFormat()
    {
        FieldContext c = Context(DateTime.Today);
        Assert.Equal("$7.99", FieldFormatter.Expand("${price:0.00}", c));
        Assert.Equal("NET WT 7 OZ (198 g)", FieldFormatter.Expand("{weight}", c));
    }

    [Fact]
    public void StationValuesAreFields()
    {
        Assert.Equal("Packed by North Store, Northtown, ST 00001", FieldFormatter.Expand("{station.packedBy}", Context(DateTime.Today)));
    }

    [Fact]
    public void ALineWithOnlyEmptyFieldsIsDropped()
    {
        FieldContext c = Context(DateTime.Today);
        Assert.Equal("Almonds, sea salt.\nend", FieldFormatter.Expand("{ingredients}\nWarning: {warnings}\nend", c));
    }

    [Theory]
    [InlineData("{fixedWeight}", true)]
    [InlineData("{noSuchField}", false)]
    [InlineData("0", false)]
    [InlineData("0.0", false)]
    [InlineData("no", false)]
    [InlineData("yes", true)]
    public void ConditionsAreTruthy(string condition, bool expected)
    {
        Assert.Equal(expected, FieldFormatter.IsTruthy(condition, Context(DateTime.Today)));
    }
}

public sealed class IncludeFilterTests
{
    [Fact]
    public void OnlyRowsMatchingEveryFilterAreLoaded()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"),
            "code,name,status,kind\r\n" +
            "1,Kept,1 selling,packed here - own label\r\n" +
            "2,Discontinued,3 discontinued,packed here - own label\r\n" +
            "3,Resale,1 selling,resale (soda)\r\n");
        var config = new LabelConfig { BaseDirectory = dir.Path };
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["name"] = "name" },
                Include = new(StringComparer.OrdinalIgnoreCase) { ["status"] = "^1 ", ["kind"] = "^packed here" },
            },
        };

        ProductLoadResult result = ProductLoader.Load(config, station);
        Assert.Equal(["Kept"], result.Products.Select(p => p.Name));
        Assert.Contains(result.Problems, p => p.Contains("2 rows left out", StringComparison.Ordinal));
    }

    /// <summary>
    /// A pattern that takes exponential time to fail under the default engine, on a value
    /// that nearly matches, is read in linear time: the read finishes, and the row is left out.
    /// </summary>
    [Fact]
    public void AFilterThatWouldBacktrackForMinutesReadsAtOnce()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"),
            "code,name,status\r\n" +
            "1,Kept,aaaa\r\n" +
            $"2,Left out,{new string('a', 5000)}!\r\n");
        var config = new LabelConfig { BaseDirectory = dir.Path };
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["name"] = "name" },
                Include = new(StringComparer.OrdinalIgnoreCase) { ["status"] = "^(a+)+$" },
            },
        };

        var clock = System.Diagnostics.Stopwatch.StartNew();
        ProductLoadResult result = ProductLoader.Load(config, station);
        Assert.Equal(["Kept"], result.Products.Select(p => p.Name));
        Assert.True(clock.Elapsed < SitePattern.MatchTimeout, $"took {clock.Elapsed}");
    }
}
