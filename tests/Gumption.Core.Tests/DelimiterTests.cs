using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A list file's values are separated by commas, or by tabs, semicolons or pipes, as its
/// station's <c>products.delimiter</c> names: many registers export tab-separated text,
/// and a spreadsheet saved where the comma is the decimal mark writes semicolons. The
/// separator is never guessed from the file: one read with the wrong one is a fault that
/// says which it looks separated by, and does not replace the station's copy.
/// </summary>
public sealed class DelimiterTests
{
    /// <summary>The same list in each separator, a quoted field holding the separator and a comma.</summary>
    private static string List(char separator) =>
        string.Join(separator, "code", "name", "price") + "\n" +
        string.Join(separator, "100001", $"\"Almonds{separator} roasted, salted\"", "7.99") + "\n" +
        string.Join(separator, "100002", "Honey Cashews", "8.99") + "\n";

    [Theory]
    [InlineData("comma", ',')]
    [InlineData("tab", '\t')]
    [InlineData("semicolon", ';')]
    [InlineData("pipe", '|')]
    public void EachSeparatorReadsTheSameList(string name, char separator)
    {
        ListDelimiter delimiter = ListDelimiters.Find(name)!;
        Assert.Equal(separator, delimiter.Character);

        CsvTable table = CsvTable.Parse(List(separator), "items", delimiter);

        Assert.Empty(table.Problems);
        Assert.Equal(["code", "name", "price"], table.Header);
        Assert.Equal(2, table.Rows.Count);
        Assert.Equal($"Almonds{separator} roasted, salted", table.Get(table.Rows[0], "name"));
        Assert.Equal("8.99", table.Get(table.Rows[1], "price"));
    }

    [Theory]
    [InlineData('\t', null, "items: its header reads as one column holding tabs: the file looks separated by tabs, and is read as separated by commas")]
    [InlineData(';', null, "items: its header reads as one column holding semicolons: the file looks separated by semicolons, and is read as separated by commas")]
    [InlineData('|', null, "items: its header reads as one column holding pipes: the file looks separated by pipes, and is read as separated by commas")]
    [InlineData(',', "tab", "items: its header reads as one column holding commas: the file looks separated by commas, and is read as separated by tabs")]
    public void AFileReadWithTheWrongSeparatorSaysWhichItLooksSeparatedBy(char written, string? read, string problem)
    {
        CsvTable table = CsvTable.Parse(List(written), "items", ListDelimiters.Find(read));

        Assert.Single(table.Header);
        Assert.Equal(problem, table.Problems[0]);
    }

    [Fact]
    public void AListOfOneColumnIsNotTakenForAnotherSeparator()
    {
        CsvTable table = CsvTable.Parse("code\n100001\n100002\n", "items");

        Assert.Empty(table.Problems);
        Assert.Equal(2, table.Rows.Count);
    }

    [Theory]
    [InlineData("comma", true)]
    [InlineData(" Tab ", true)]
    [InlineData("SEMICOLON", true)]
    [InlineData("pipe", true)]
    [InlineData(",", false)]
    [InlineData("colon", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void ASeparatorIsNamedAsGumptionNamesIt(string? name, bool known) =>
        Assert.Equal(known, ListDelimiters.Find(name) is not null);

    [Fact]
    public void EachSeparatorIsShownByItsLabelAndListedByItsName()
    {
        Assert.Equal(["Commas", "Tabs", "Semicolons", "Pipes ( | )"], ListDelimiters.All.Select(d => d.ToString()));
        Assert.Equal("\"comma\", \"tab\", \"semicolon\" or \"pipe\"", ListDelimiters.Names);
        Assert.Equal(ListDelimiters.Default, ListDelimiters.All[0].Name);
        Assert.Equal(ListDelimiters.Default, new ProductSourceSpec().Delimiter);
    }

    [Fact]
    public void AnUnknownSeparatorIsAnErrorWhereItIsSet()
    {
        LabelConfig config = Fixture.Load();
        config.FindStation("north")!.Products.Delimiter = "colon";

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);

        ConfigIssue issue = Assert.Single(issues, i => i.Where == "stations[north].products.delimiter");
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Equal("\"colon\" is not a separator Gumption reads; use \"comma\", \"tab\", \"semicolon\" or \"pipe\"", issue.Message);
    }

    [Fact]
    public void AStationReadsItsListWithItsSeparator()
    {
        using TempFolder temp = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        IReadOnlyList<Product> asCommas = ProductLoader.Load(config, north).Products;

        // The fixture's list written tab-separated, a field holding a comma still quoted.
        CsvTable fixture = CsvTable.Load(config.ResolvePath(north.Products.Path));
        string tabbed = temp.File("north.txt");
        IEnumerable<string>[] rows = [fixture.Header, .. fixture.Rows];
        File.WriteAllLines(tabbed, rows.Select(row =>
            string.Join('\t', row.Select(f => f.Contains(',', StringComparison.Ordinal) ? $"\"{f}\"" : f))));
        Assert.Equal(
            "Apricots, sulfur dioxide (to preserve color).",
            CsvTable.Load(tabbed, null, ListDelimiters.Find("tab")).Rows.Select(r => r[^1]).Single(i => i.Length > 0));
        north.Products.Path = tabbed;

        ProductLoadResult readAsCommas = ProductLoader.Load(config, north);
        Assert.Contains(readAsCommas.Problems, p => p.Contains("its header reads as one column holding tabs", StringComparison.Ordinal));

        north.Products.Delimiter = "tab";
        ProductLoadResult asTabs = ProductLoader.Load(config, north);
        Assert.DoesNotContain(asTabs.Problems, p => p.Contains("separated by", StringComparison.Ordinal));
        Assert.Equal(asCommas.Count, asTabs.Products.Count);
        for (int i = 0; i < asCommas.Count; i++)
        {
            Assert.Equal(asCommas[i].Fields.OrderBy(kv => kv.Key), asTabs.Products[i].Fields.OrderBy(kv => kv.Key));
        }
    }

    [Fact]
    public void AStationsFileNamesItsSeparatorOnlyWhenItIsNotCommas()
    {
        var station = new StationProfile
        {
            Id = "east",
            Name = "East Store",
            Template = "standard",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec { Path = "items/east.txt" },
        };
        Assert.DoesNotContain("delimiter", StationStore.Serialize(station), StringComparison.Ordinal);

        station.Products.Delimiter = "tab";
        string written = StationStore.Serialize(station);
        Assert.Contains("\"delimiter\": \"tab\"", written, StringComparison.Ordinal);
        Assert.Equal("tab", System.Text.Json.JsonSerializer.Deserialize<StationProfile>(written, ConfigLoader.JsonOptions)!.Products.Delimiter);
    }
}
