using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>What the facts files hold, for whoever sets a station up, and which columns match the product list's (D82).</summary>
public sealed class FactsTablesTests
{
    private static ProductSourceSpec Spec(string number = "code", string? status = null) => new()
    {
        Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = number },
        Facts = new FactsSpec { Table = "facts.csv", StatusColumn = status },
    };

    private static FactsTables Tables(string facts) => new(new FactsFile([], CsvTable.Parse(facts), null), null);

    [Fact]
    public void TheFilesSayWhatThereIsToChooseFrom()
    {
        LabelConfig config = Fixture.Load();
        FactsSpec facts = config.Stations[0].Products.Facts!;
        FactsTables read = FactsTables.Read(config, facts);

        Assert.Equal(["product", "version", "status", "label", "name", "ingredients", "allergens", "warnings", "notes", "noIngredientList"], read.Facts.Header);
        Assert.Equal(["current", "superseded"], read.Facts.Values("status"));
        Assert.Equal(["site", "code", "product"], read.Keys!.Header);
        Assert.Equal(["north", "south"], read.Keys.Values("SITE"));
        Assert.Single(read.Keys.Values("site", most: 1));
        Assert.Empty(read.Facts.Values("no such column"));
        Assert.True(read.Facts.Lacks("approved"));
        Assert.False(read.Facts.Lacks("Status"));
        Assert.Null(FactsTables.Read(config, new FactsSpec { Table = facts.Table }).Keys);
    }

    [Fact]
    public void AFileThatCannotBeReadSaysWhyAndLacksNothing()
    {
        LabelConfig config = Fixture.Load();
        FactsFile gone = FactsTables.Read(config, new FactsSpec { Table = "facts/none.csv" }).Facts;
        Assert.Contains("none.csv", gone.Failed, StringComparison.Ordinal);
        Assert.Empty(gone.Header);
        Assert.False(gone.Lacks("product")); // not known, which is not missing
    }

    /// <summary>Two sheets and none named is a choice to make; one sheet is the one.</summary>
    [Fact]
    public void AWorkbookWithSeveralSheetsAsksWhichAndSaysNoFailure()
    {
        using TempFolder temp = Fixture.Temp();
        XCell[][] facts = [["product", "ingredients"], ["almonds", "Almonds."]];
        new TestWorkbook().Sheet("Notes", ["Ask Sam"]).Sheet("Facts", facts).Save(temp.File("two.xlsx"));
        new TestWorkbook().Sheet("Only", facts).Save(temp.File("one.xlsx"));
        LabelConfig config = Fixture.Load();

        FactsFile two = FactsTables.Read(config, new FactsSpec { Table = temp.File("two.xlsx") }).Facts;
        Assert.Equal((null, null), (two.Table, two.Failed));
        Assert.Equal(["Notes", "Facts"], two.Sheets);
        Assert.Equal(["product", "ingredients"], FactsTables.Read(config, new FactsSpec { Table = temp.File("two.xlsx"), Sheet = "facts" }).Facts.Header);
        Assert.Equal(["product", "ingredients"], FactsTables.Read(config, new FactsSpec { Table = temp.File("one.xlsx") }).Facts.Header);

        // A sheet that is not there is a failure, with the sheets that are still offered.
        FactsFile wrong = FactsTables.Read(config, new FactsSpec { Table = temp.File("two.xlsx"), Sheet = "Old" }).Facts;
        Assert.Contains("Old", wrong.Failed, StringComparison.Ordinal);
        Assert.Equal(["Notes", "Facts"], wrong.Sheets);
    }

    [Fact]
    public void TheColumnsThatHoldTheSameProductsAreFoundTheBestFirst()
    {
        var items = new ItemList("list.csv", ["code", "maker", "dept"],
            [["0071", "AB-1", "1"], ["0072", "ab-2", "1"], ["0073", "", "2"], ["0074", "AB-9", "2"]], []);
        FactsTables tables = Tables("""
            sku,shop,group,ingredients
            AB-1,0071,1,Almonds.
            AB-2,0072,1,Cashews.
            AB-3,0073,2,Dates.
            AB-4,74,2,Figs.
            """);

        // 74 is not 0074: item numbers are text. A group is not a product, however well it matches.
        Assert.Equal([new FactsPair("shop", "code", 3, 4), new FactsPair("sku", "maker", 2, 4)], tables.Pairs(Spec(), items));

        // Where two match as well, the station's item number goes first.
        var twice = new ItemList("list.csv", ["also", "code"], [["0071", "0071"], ["0072", "0072"]], []);
        Assert.Equal(["code", "also"], tables.Pairs(Spec(), twice).Select(p => p.List));
        Assert.Equal(["also", "code"], tables.Pairs(Spec("also"), twice).Select(p => p.List));

        // And one that matches more goes before it.
        var more = new ItemList("list.csv", ["code", "maker"], [["0071", "AB-1"], ["0072", "AB-2"], ["1", "AB-3"], ["2", "AB-4"]], []);
        Assert.Equal(["maker", "code"], tables.Pairs(Spec(), more).Select(p => p.List));
    }

    /// <summary>A match by chance, such as a few small numbers, is not one to offer.</summary>
    [Fact]
    public void ColumnsThatShareOnlyAFewValuesAreNotOffered()
    {
        var items = new ItemList("list.csv", ["code", "price"], [["1", "4"], ["20", "5"], ["30", "6"], ["40", "7"], ["50", "8"]], []);
        FactsTables tables = Tables("id,ingredients\n1,A\n2,B\n3,C\n4,D\n9,E\n");
        Assert.Empty(tables.Pairs(Spec(), items));
        Assert.Empty(new FactsTables(new FactsFile([], null, "gone"), null).Pairs(Spec(), items));
    }

    /// <summary>A department has a few numbers on every row: matched on all of them, and still no product. A product sold in sizes is one on each.</summary>
    [Fact]
    public void ADepartmentsNumbersAreNotTakenForProducts()
    {
        string[][] rows = [.. Enumerable.Range(0, 60).Select(i => new[] { $"{5000 + i}", $"{1 + (i / 3)}", $"{1 + (i % 4)}" })];
        var items = new ItemList("list.csv", ["code", "makes", "dept"], rows, []);
        FactsTables tables = Tables("id,ingredients\n" + string.Concat(Enumerable.Range(1, 20).Select(i => $"{i},Made of {i}.\n")));
        Assert.Equal([new FactsPair("id", "makes", 60, 60)], tables.Pairs(Spec(), items));

        // Nor where it is all there is to match.
        Assert.Empty(tables.Pairs(Spec(), new ItemList("list.csv", ["code", "dept"], [.. rows.Select(r => new[] { r[0], r[2] })], [])));
    }

    [Fact]
    public void OnlyRowsInUseAndRowsTheStationReadsAreMatched()
    {
        var items = new ItemList("list.csv", ["code", "dept"], [["1", "A"], ["2", "A"], ["3", "B"]], []);
        const string Facts = "id,state,ingredients\n1,now,Almonds.\n1,old,Almond.\n2,now,Cashews.\n2,old,Cashew.\n3,old,Dates.\n";
        ProductSourceSpec spec = Spec(status: "state");
        spec.Facts!.CurrentStatus = "Now";
        Assert.Equal([new FactsPair("id", "code", 2, 3)], Tables(Facts).Pairs(spec, items));

        spec.Include["dept"] = "^A$";
        Assert.Equal([new FactsPair("id", "code", 2, 2)], Tables(Facts).Pairs(spec, items));

        // With the old rows too, "id" has no value of its own in each row.
        Assert.Empty(Tables(Facts).Pairs(Spec(), items));
    }

    [Fact]
    public void AProductWithSeveralRowsInUseIsNamed()
    {
        FactsTables tables = Tables("product,state,for\nalmonds,now,shop\nAlmonds,old,shop\ncashews,now,shop\ncashews,now,trade\n,now,shop\n,now,shop\n");
        Assert.Equal(["almonds", "cashews"], tables.InUseTwice(new FactsSpec { Table = "f", StatusColumn = null }));
        var facts = new FactsSpec { Table = "f", StatusColumn = "state", CurrentStatus = "NOW" };
        Assert.Equal(["cashews"], tables.InUseTwice(facts));
        facts.Include["for"] = "^shop$";
        Assert.Empty(tables.InUseTwice(facts));

        // A pattern that is no pattern is the configuration's to refuse, and not to fall over on.
        facts.Include["for"] = "(";
        Assert.Equal(["cashews"], tables.InUseTwice(facts));
        facts.KeyColumn = "item";
        Assert.Empty(tables.InUseTwice(facts));
    }

    /// <summary>A list with a "product" column that holds its names goes by the keys file once it is told to read no such column.</summary>
    [Fact]
    public void AListWithAProductColumnOfItsOwnCanGoByTheKeysFile()
    {
        using TempFolder temp = Fixture.Temp();
        File.WriteAllText(temp.File("facts.csv"), "product,status,ingredients\nalmonds,current,Almonds.\n");
        File.WriteAllText(temp.File("keys.csv"), "site,code,product\nnorth,1,almonds\n");
        var items = new ItemList("list.csv", ["code", "product"], [["1", "Roasted Almonds"]], []);
        LabelConfig config = Fixture.Load();
        ProductSourceSpec spec = Spec();
        spec.Facts = new FactsSpec { Table = temp.File("facts.csv"), Keys = temp.File("keys.csv"), Site = "north" };
        spec.Columns["ingredients"] = "facts.ingredients";
        Product Read() => Assert.Single(ProductLoader.Load(spec, ItemsLoad.Read(items), ProductSources.Facts(config, spec)).Products);

        Product byName = Read();
        Assert.Equal("the facts table has no current row for Roasted Almonds", byName.NoFacts);
        Assert.Empty(byName.Get("ingredients"));

        spec.Facts.ProductColumn = null;
        Product byKeys = Read();
        Assert.Null(byKeys.NoFacts);
        Assert.Equal("Almonds.", byKeys.Get("ingredients"));
    }

    /// <summary>A screen says which files it may look for: one on a computer that is off takes 21 seconds to be found missing.</summary>
    [Fact]
    public void AFileOnAnotherComputerNeedNotBeLookedFor()
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.Stations[0];
        const string Share = @"\\localhost\gumption-test-no-such-share\";
        (north.Products.Path, north.Products.ItemValues) = (Share + "list.csv", Share + "values.csv");
        (north.Products.Facts!.Table, north.Products.Facts.Keys) = (Share + "facts.csv", Share + "keys.csv");
        string[] Said(Func<string, bool>? isThere) => [.. ConfigLoader.ValidateStation(config, north, isThere).Where(i => i.Message.Contains(Share, StringComparison.Ordinal)).Select(i => i.Where.Split("products.")[1])];

        Assert.Equal(["path", "itemValues", "facts.table", "facts.keys"], Said(null));
        var asked = new List<string>();
        Assert.Empty(Said(path =>
        {
            asked.Add(path);
            return true;
        }));
        Assert.Equal(4, asked.Count);
    }

    /// <summary>A column of the facts read by a station with no facts gives nothing, whichever field it is for.</summary>
    [Fact]
    public void AColumnOfTheFactsIsWarnedOfWhereThereAreNoFacts()
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.Stations[0];
        Assert.DoesNotContain(ConfigLoader.ValidateStation(config, north), i => i.Message.Contains("the station has none", StringComparison.Ordinal));

        north.Products.Facts = null;
        string[] said = [.. ConfigLoader.ValidateStation(config, north).Where(i => i.Message.Contains("and the station has none", StringComparison.Ordinal)).Select(i => i.Where)];
        Assert.NotEmpty(said);
        Assert.Equal(north.Products.Columns.Count(c => c.Value.Contains("facts.", StringComparison.Ordinal)), said.Length);
        Assert.Contains(said, w => w.EndsWith("products.columns[ingredients]", StringComparison.Ordinal));
    }
}
