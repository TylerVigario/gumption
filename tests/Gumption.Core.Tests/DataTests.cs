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

    [Fact]
    public void TheFallbackSiteIsUsedButFlagged()
    {
        Product almonds = Fixture.Products("south").Single(p => p.Code == "100001");
        Assert.Equal("Almonds, sea salt.", almonds.Get("ingredients"));
        Assert.Contains(almonds.Notes, n => n.Contains("north's mapping", StringComparison.Ordinal));
    }

    /// <summary>
    /// The same code can be another product at another store. A row of this site's own in
    /// the keys file with no product says so: the code is listed, has no facts, and takes
    /// none from the fallback site, which would print the other store's ingredients.
    /// </summary>
    [Fact]
    public void ASiteRowWithNoProductStopsTheFallbackSite()
    {
        IReadOnlyList<Product> products = SouthWith(
            keys: "site,code,product\r\nnorth,100001,almonds\r\nnorth,100002,cashews\r\nsouth,100001,\r\nsouth,100006,brittle\r\n",
            items: "code,name,price,uom,net_wt\r\n100001,Roasted Almonds,8.49,FW,7\r\n100006,Peanut Brittle,6.99,FW,9\r\n",
            fallbackWhere: null);

        Product almonds = products.Single(p => p.Code == "100001");
        Assert.Equal(string.Empty, almonds.Get("ingredients"));
        Assert.Contains(almonds.Notes, n => n.Contains("the keys file names no product for south's code 100001, so it has no facts and none are taken from north's", StringComparison.Ordinal));
        Assert.DoesNotContain(almonds.Notes, n => n.Contains("north's mapping", StringComparison.Ordinal));
        Assert.Equal("Sugar, corn syrup, peanuts, butter (cream, salt), baking soda.", products.Single(p => p.Code == "100006").Get("ingredients"));
    }

    /// <summary>
    /// fallbackWhere takes another store's product only for an item whose columns match,
    /// such as a list that marks a code whose maker differs between the stores; the rest
    /// have no facts, and say why. This site's own keys are never filtered.
    /// </summary>
    [Fact]
    public void FallbackWhereLendsAnotherSitesProductOnlyToItemsItMatches()
    {
        IReadOnlyList<Product> products = SouthWith(
            keys: "site,code,product\r\nnorth,100001,almonds\r\nnorth,100004,everything\r\nsouth,100006,brittle\r\n",
            items: "code,name,price,uom,net_wt,vendor_differs\r\n100001,Roasted Almonds,8.49,FW,7,\r\n100004,Everything Mix,5.99,FW,6,yes\r\n100006,Peanut Brittle,6.99,FW,9,yes\r\n",
            fallbackWhere: new() { ["vendor_differs"] = "^$" });

        Product almonds = products.Single(p => p.Code == "100001");
        Assert.Equal("Almonds, sea salt.", almonds.Get("ingredients"));
        Assert.Contains(almonds.Notes, n => n.Contains("north's mapping", StringComparison.Ordinal));

        Product mix = products.Single(p => p.Code == "100004");
        Assert.Equal(string.Empty, mix.Get("ingredients"));
        Assert.Contains(mix.Notes, n => n.Contains("no facts: north's mapping (everything) is not used for this item, whose vendor_differs is \"yes\", and fallbackWhere takes ^$", StringComparison.Ordinal));

        Assert.Equal("Sugar, corn syrup, peanuts, butter (cream, salt), baking soda.", products.Single(p => p.Code == "100006").Get("ingredients"));
    }

    [Fact]
    public void FallbackWhereIsKeptWhenAStationIsSavedAndALoadErrorWhenItCannotRun()
    {
        LabelConfig config = Fixture.Load();
        StationProfile south = config.FindStation("south")!;
        south.Products.Facts!.FallbackWhere["vendor_differs"] = "^$";
        Assert.Contains("\"fallbackWhere\": {", StationStore.Serialize(south), StringComparison.Ordinal);

        south.Products.Facts.FallbackWhere["vendor_differs"] = "(a{0,1000}){1000}";
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Where == "stations[south].products.facts.fallbackWhere[vendor_differs]");
    }

    private static IReadOnlyList<Product> SouthWith(string keys, string items, Dictionary<string, string>? fallbackWhere)
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), items);
        File.WriteAllText(dir.File("keys.csv"), keys);
        File.Copy(Path.Combine(Fixture.Folder, "facts", "products.csv"), dir.File("facts.csv"));
        var facts = new FactsSpec { Table = "facts.csv", Keys = "keys.csv", Site = "south", FallbackSite = "north" };
        foreach ((string column, string pattern) in fallbackWhere ?? [])
        {
            facts.FallbackWhere[column] = pattern;
        }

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
                Facts = new FactsSpec { Table = "facts.csv", Keys = "keys.csv", Site = "south", FallbackSite = "north" },
            },
        };

        IReadOnlyList<Product> products = ProductLoader.Load(config, station).Products;
        Assert.Equal("Roasted Almonds", products[0].Name);
        Assert.Equal("Pistachios, salt.", products[0].Get("ingredients"));
        Assert.Equal(string.Empty, products[1].Get("ingredients"));
        Assert.Contains(products[1].Notes, n => n.Contains("no facts key", StringComparison.Ordinal));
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
