using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// Item values read from a list kept for something else, as it is: which column gives what,
/// and nothing from any other (D70).
/// </summary>
public sealed class ItemValuesColumnsTests
{
    private const string Unknown = "the item values could not be read, so what they correct is not known: ";

    /// <summary>A shop's own list: its own column names, and a price that has gone stale beside the register's.</summary>
    private static readonly string[] Kept =
    [
        "code,register name,label name,price,ounces,by hand",
        "1,ALMONDS RST 7O,Roasted Almonds,1.11,7,",
        "2,CASHEW HNY 8OZ,,2.22,8,Honey Cashews",
        "4,SOLD NO MORE,Old Mix,4.44,4,",
    ];

    private static readonly Dictionary<string, string> Columns = new()
    {
        ["itemNumber"] = "code",
        ["name"] = "label name|by hand",
        ["fixedWeight"] = "ounces",
    };

    [Fact]
    public void AListIsReadAsItIsAndGivesOnlyWhatWasChosen()
    {
        using TempFolder dir = Fixture.Temp();
        ProductLoadResult result = Load(dir, Kept, Columns);

        Assert.Empty(result.Problems);
        Assert.Equal(
            [("1", "Roasted Almonds", "7", "7.99"), ("2", "Honey Cashews", "8", "8.99"), ("3", "APRICOTS 6OZ", "", "5.49")],
            result.Products.Select(p => (p.Code, p.Name, p.Get("fixedWeight"), p.Get("price"))));
        Assert.All(result.Products, p => Assert.Empty(p.Holds));
        Assert.All(result.Products, p => Assert.False(p.Fields.ContainsKey("register name")));
    }

    /// <summary>With no columns chosen, a file made for the purpose is read as it always was: each column the field of its own name.</summary>
    [Fact]
    public void WithNoneChosenEveryColumnGivesTheFieldOfItsName()
    {
        using TempFolder dir = Fixture.Temp();
        ProductLoadResult result = Load(dir, ["itemNumber,name,price", "1,Roasted Almonds,1.11"], []);
        Assert.Equal(("Roasted Almonds", "1.11"), (result.Products[0].Name, result.Products[0].Get("price")));

        ProductLoadResult own = Load(dir, Kept, []);
        Assert.All(own.Products, p => Assert.Equal([Unknown + "there is no itemNumber column"], p.Holds));
    }

    [Theory]
    [InlineData("", "which column holds the item number is not chosen")]
    [InlineData("sku", "there is no column \"sku\", which holds the item number")]
    [InlineData("sku|plu", "there is no column \"sku\" or \"plu\", which holds the item number")]
    public void WithoutTheItemNumbersColumnEveryProductIsHeld(string column, string why)
    {
        using TempFolder dir = Fixture.Temp();
        ProductLoadResult result = Load(dir, Kept, new(Columns) { ["itemNumber"] = column });
        Assert.All(result.Products, p => Assert.Equal([Unknown + why], p.Holds));
        Assert.Contains($"values.csv: {why}, so the item values give nothing", result.Problems);
    }

    /// <summary>A column renamed in the list gives nothing any more: that holds every product where the law requires what it gave.</summary>
    [Theory]
    [InlineData("fixedWeight", true)]
    [InlineData("name", false)]
    public void AChosenColumnThatIsGoneIsSaid(string field, bool held)
    {
        using TempFolder dir = Fixture.Temp();
        ProductLoadResult result = Load(dir, Kept, new(Columns) { [field] = "renamed" });
        string gone = $"there is no column \"renamed\", which gives {field}";
        Assert.Contains($"values.csv: {gone}", result.Problems);
        Assert.All(result.Products, p => Assert.Equal(held ? [Unknown + gone] : [], p.Holds));
    }

    [Theory]
    [InlineData("values.csv", "code", "ounces", null)]
    [InlineData("values.csv", "", "ounces", "does not say which column holds the \"itemNumber\"; every product is held until it does")]
    [InlineData("values.csv", "code", "", "names no column but the item number's, so the item values give nothing")]
    [InlineData(null, "code", "ounces", "names columns of the item values, and \"itemValues\" names no file, so it is not used")]
    public void ColumnsThatGiveNothingAreAWarning(string? file, string number, string weight, string? warning)
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllLines(dir.File("values.csv"), Kept);
        (LabelConfig config, StationProfile station) = Repo.LoadStarter();
        station.Products.ItemValues = file is null ? null : dir.File(file);
        station.Products.ItemValuesColumns = new() { ["itemNumber"] = number, ["fixedWeight"] = weight };

        ConfigIssue[] said = [.. ConfigLoader.Validate(config).Where(i => i.Where.EndsWith("itemValuesColumns", StringComparison.Ordinal))];
        Assert.Equal(warning is null ? [] : [(IssueSeverity.Warning, warning)], said.Select(i => (i.Severity, i.Message)));
    }

    /// <summary>The column with the item numbers is known by the numbers in it, whatever it is called.</summary>
    [Theory]
    [InlineData("code=2", "code,ounces", "1,7", "2,8", "4,4")]                                                      // items no longer sold beside those that are
    [InlineData("code=3;old=2", "old,code,name", "1,1,A", "2,2,B", "9,3,C")]                                        // two that do: the one with more first
    [InlineData("code=3", "supplier,code", "1,1", ",2", ",3")]                                                     // a supplier's number that is one of the shop's by chance
    [InlineData("", "site,code", "A,1", "B,1", "A,2", "B,2")]                                                      // a row for each site: which is the item's cannot be told
    [InlineData("SKU=1", "SKU,name", "3,Just one corrected")]                                                      // a file of a few corrections
    [InlineData("code=3", "count,code", "1,1", "2,2", "2,3", "1,4", "1,5", "2,6")]                                  // counts that are some items' numbers too
    [InlineData("code=2", "code,note", "1,", "2,", ",3", ",none", ",none", ",none")]                                // rows with no number are not held against it
    [InlineData("", "supplier,name", "1,A", "5502,B", "5503,C")]                                                   // the only match is by chance
    [InlineData("", "supplier,name", "5501,A", "5502,B")]
    [InlineData("", "code,name")]
    public void TheColumnWithTheItemNumbersIsFoundByThem(string found, params string[] lines)
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllLines(dir.File("values.csv"), lines);
        ItemValueTable table = ItemValueTable.Load(dir.File("values.csv"), null, "values.csv");
        Assert.Equal(found, string.Join(";", table.ColumnsHolding(["1", "2", "3"]).Select(c => $"{c.Column}={c.Held}")));
        Assert.Empty(table.ColumnsHolding([]));
    }

    [Fact]
    public void AFileThatCannotBeReadHasNoColumnsToOffer() =>
        Assert.Empty(ItemValueTable.Load(Path.Combine(Path.GetTempPath(), "no-such-values.csv"), null, "values.csv").ColumnsHolding(["1"]));

    [Fact]
    public void AStationsFileHasTheColumnsOnlyWhenSomeAreChosen()
    {
        (_, StationProfile station) = Repo.LoadStarter();
        Assert.DoesNotContain("itemValuesColumns", StationStore.Serialize(station), StringComparison.Ordinal);
        station.Products.ItemValuesColumns["itemNumber"] = "code";
        Assert.Contains("\"itemValuesColumns\": {", StationStore.Serialize(station), StringComparison.Ordinal);
    }

    private static ProductLoadResult Load(TempFolder dir, string[] values, Dictionary<string, string> columns)
    {
        File.WriteAllLines(dir.File("items.csv"), ["itemNumber,name,price", "1,ALMONDS RST 7O,7.99", "2,CASHEW HNY 8OZ,8.99", "3,APRICOTS 6OZ,5.49"]);
        File.WriteAllLines(dir.File("values.csv"), values);
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec { Path = "items.csv", ItemValues = "values.csv", ItemValuesColumns = columns },
        };
        return ProductLoader.Load(new LabelConfig { BaseDirectory = dir.Path }, station);
    }
}
