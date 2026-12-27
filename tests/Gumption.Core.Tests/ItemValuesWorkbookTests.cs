using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A station's item values on a sheet of an Excel workbook, and a doubt in them, which never
/// lets a product print without the correction it was given (D50).
/// </summary>
public sealed class ItemValuesWorkbookTests
{
    private const string Unknown = "the item values could not be read, so what they correct is not known: ";

    private static readonly string[] Rows =
    [
        "itemNumber,name,allergens,fixedWeight",
        "001042,Almond Bark,Contains: Milk. Almonds.,8",
        "2,,Contains: Wheat.,",
    ];

    [Fact]
    public void AWorkbookGivesTheValuesItsCsvGives()
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllLines(dir.File("values.csv"), Rows);
        ProductLoadResult csv = Load(dir, "values.csv");
        new TestWorkbook().Sheet("Values", Cells(Rows)).Save(dir.File("values.xlsx"));
        ProductLoadResult excel = Load(dir, "values.xlsx");

        Assert.Empty(excel.Problems);
        Assert.Equal(["Contains: Milk. Almonds.", "Contains: Wheat.", "None."], excel.Products.Select(p => p.Get("allergens")));
        Assert.Equal(csv.Products.Select(p => p.Fields.OrderBy(f => f.Key)), excel.Products.Select(p => p.Fields.OrderBy(f => f.Key)));
        Assert.All(excel.Products, p => Assert.Empty(p.Holds));
    }

    [Fact]
    public void WhichSheetHoldsTheItemValuesIsNeverGuessed()
    {
        using TempFolder dir = Fixture.Temp();
        new TestWorkbook().Sheet("Items", ["code"], ["2"]).Sheet("Values", Cells(Rows)).Save(dir.File("book.xlsx"));

        ProductLoadResult several = Load(dir, "book.xlsx");
        Assert.All(several.Products, p => Assert.Equal(Unknown + "book.xlsx: it has more than one sheet, \"Items\", \"Values\": set itemValuesSheet to the one to read", Assert.Single(p.Holds).Replace(dir.Path + Path.DirectorySeparatorChar, string.Empty, StringComparison.Ordinal)));

        ProductLoadResult named = Load(dir, "book.xlsx", "values");
        Assert.Equal("Contains: Wheat.", named.Products.Single(p => p.Code == "2").Get("allergens"));
        Assert.All(named.Products, p => Assert.Empty(p.Holds));
    }

    /// <summary>The list's own statement is not printed in place of one the file gives and nobody can read.</summary>
    [Fact]
    public void AStatementThatCannotBeReadHoldsItsProductAlone()
    {
        using TempFolder dir = Fixture.Temp();
        new TestWorkbook { Written = Error }.Sheet("Values", Cells(["itemNumber,allergens", "2,ERROR"])).Save(dir.File("values.xlsx"));
        ProductLoadResult result = Load(dir, "values.xlsx");

        Assert.Equal(["2"], result.Products.Where(p => p.Holds.Count > 0).Select(p => p.Code));
        Assert.Equal(["the item values' allergens for it cannot be read: correct it in values.xlsx"], result.Products.Single(p => p.Code == "2").Holds);
    }

    [Theory]
    [InlineData("allergens", "Contains: Wheat.", true)]
    [InlineData("name", "Fudge", false)]
    public void ARowForAnItemThatCannotBeReadHoldsAllWhenItGivesWhatTheLawRequires(string field, string value, bool held)
    {
        using TempFolder dir = Fixture.Temp();
        new TestWorkbook { Written = Error }.Sheet("Values", Cells([$"itemNumber,{field}", $"ERROR,{value}"])).Save(dir.File("values.xlsx"));
        ProductLoadResult result = Load(dir, "values.xlsx");

        Assert.Contains("values.xlsx: 1 item number cannot be read, so which products those rows correct is not known", result.Problems);
        Assert.All(result.Products, p => Assert.Equal(held ? [Unknown + "1 item number cannot be read"] : [], p.Holds));
    }

    [Theory]
    [InlineData("1042,Contains: Milk.", "001042")] // as Excel leaves it
    [InlineData("0002,Contains: Milk.", "2")]
    [InlineData("77,Contains: Milk.", "")] // another store's, or no longer sold
    [InlineData("2,Contains: Milk.", "")]
    public void AnItemNumberThatLostItsZerosHoldsTheProductItMayMean(string row, string held)
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllLines(dir.File("values.csv"), ["itemNumber,allergens", row]);
        ProductLoadResult result = Load(dir, "values.csv");

        Assert.Equal(held, string.Join(" ", result.Products.Where(p => p.Holds.Count > 0).Select(p => p.Code)));
        if (held.Length > 0)
        {
            Assert.StartsWith($"the item values have item {row.Split(',')[0]} and not {held}, ", Assert.Single(result.Products.Single(p => p.Code == held).Holds), StringComparison.Ordinal);
        }
    }

    // The cell whose text is ERROR as Excel writes one struck through, which nobody can tell is meant.
    private static string Error(string part, string xml) =>
        part == "xl/sharedStrings.xml" ? xml.Replace("<si><t xml:space=\"preserve\">ERROR</t></si>", "<si><r><rPr><strike/></rPr><t>ERROR</t></r></si>", StringComparison.Ordinal) : xml;

    private static XCell[][] Cells(string[] lines) => [.. lines.Select(l => l.Split(',').Select(v => (XCell)v).ToArray())];

    private static ProductLoadResult Load(TempFolder dir, string values, string? sheet = null)
    {
        File.WriteAllLines(dir.File("items.csv"), ["itemNumber,name,allergens", "001042,Bark,None.", "2,Bread,None.", "3,Candy,None."]);
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec { Path = "items.csv", ItemValues = values, ItemValuesSheet = sheet },
        };
        return ProductLoader.Load(new LabelConfig { BaseDirectory = dir.Path }, station);
    }
}
