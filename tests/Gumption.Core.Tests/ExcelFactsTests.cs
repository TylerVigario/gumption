using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A facts table and its keys on the sheets of an Excel workbook (D39): the same facts the
/// same rows give as CSV, and a cell that cannot be read never lets another version of a
/// product's facts, or another product's, print in its place.
/// </summary>
public sealed class ExcelFactsTests
{
    private static readonly XCell[] FactsHeader = ["product", "version", "status", "ingredients", "allergens"];

    private static readonly XCell[] KeysHeader = ["site", "code", "product"];

    [Fact]
    public void AWorkbookGivesTheFactsItsCsvGives()
    {
        using TempFolder dir = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        int compared = 0;
        foreach (StationProfile station in config.Stations.Where(s => s.Products.Facts is not null))
        {
            FactsSpec facts = station.Products.Facts!;
            ProductLoadResult csv = ProductLoader.Load(config, station);
            var workbook = new TestWorkbook().Sheet("Facts", Cells(CsvTable.Load(config.ResolvePath(facts.Table))));
            if (facts.Keys is { } keys)
            {
                workbook.Sheet("Keys", Cells(CsvTable.Load(config.ResolvePath(keys))));
                facts.KeysSheet = "keys";
            }

            facts.Table = workbook.Save(dir.File($"{station.Id}.xlsx"));
            facts.Keys = facts.Keys is null ? null : facts.Table;
            facts.Sheet = "Facts";
            ProductLoadResult excel = ProductLoader.Load(config, station);

            Assert.Equal(csv.Problems.Count, excel.Problems.Count);
            Assert.Equal(csv.Products.Count, excel.Products.Count);
            for (int i = 0; i < csv.Products.Count; i++)
            {
                Assert.Equal(csv.Products[i].Fields.OrderBy(kv => kv.Key), excel.Products[i].Fields.OrderBy(kv => kv.Key));
                Assert.Equal(csv.Products[i].Holds, excel.Products[i].Holds);
                compared++;
            }
        }

        Assert.True(compared > 0);
    }

    /// <summary>Drivers that guess a column's type cut a long statement at 255 characters.</summary>
    [Fact]
    public void ALongStatementAndItsLineBreaksAreReadWhole()
    {
        using TempFolder dir = Fixture.Temp();
        string statement = "Almonds,\n" + string.Join(", ", Enumerable.Range(1, 4_800).Select(i => $"e{i}"));
        Assert.True(statement.Length is > 32_000 and < 32_767); // the most a cell of Excel's holds
        FactsCopy copy = Read(dir, [FactsHeader, ["almonds", "1", "current", "Short."], ["mix", "1", "current", statement]]);

        Assert.Empty(copy.Problems);
        Assert.Equal(statement, copy.Products["mix"].Columns["ingredients"]);
    }

    [Fact]
    public void WhichSheetHoldsTheFactsIsNeverGuessed()
    {
        using TempFolder dir = Fixture.Temp();
        string path = new TestWorkbook().Sheet("Facts", FactsHeader).Sheet("Keys", KeysHeader).Save(dir.File("b.xlsx"));
        FactsCopy copy = new FactsTableSource(new FactsSpec { Table = path, Keys = path, Site = "south" }, path, path).Read();

        Assert.Equal(
            [$"{path}: it has more than one sheet, \"Facts\", \"Keys\": set facts.sheet to the one to read", $"{path}: it has more than one sheet, \"Facts\", \"Keys\": set facts.keysSheet to the one to read"],
            copy.Faults);
        Assert.Equal($"{path} [Facts]", new FactsTableSource(new FactsSpec { Table = path, Sheet = "Facts" }, path, null).Source);
    }

    /// <summary>Version 1 is no longer the one on the shelf if the row that cannot be read is the current one.</summary>
    [Fact]
    public void ARowWhoseStatusCannotBeReadNeverLetsAnOlderOnePrint()
    {
        using TempFolder dir = Fixture.Temp();
        FactsCopy copy = Read(dir,
        [
            FactsHeader,
            ["almonds", "1", "current", "Almonds."],
            ["almonds", "2", XCell.Error("#N/A"), "Almonds, peanut oil."],
            ["brittle", "1", "current", "Sugar."],
        ]);

        Assert.Equal(["brittle"], copy.Products.Keys);
        Assert.Empty(copy.Faults!);
        Assert.Contains(copy.Problems, p => p.EndsWith("a row for almonds has a status that cannot be read, so which of its rows to use is not known, and almonds has no facts until it can", StringComparison.Ordinal));
    }

    [Fact]
    public void ARowAnIncludeFilterCannotReadGivesItsProductNothingUnlessAnotherLeavesItOut()
    {
        using TempFolder dir = Fixture.Temp();
        var include = new Dictionary<string, string> { ["version"] = "^1$" };
        FactsCopy copy = Read(dir,
        [
            FactsHeader,
            ["almonds", XCell.Error("#REF!"), "current", "Almonds."],
            ["brittle", XCell.Error("#REF!"), "superseded", "Old."],
            ["brittle", "1", "current", "Sugar."],
        ], include);

        Assert.Equal("Sugar.", Assert.Single(copy.Products).Value.Columns["ingredients"]);
        Assert.Contains(copy.Problems, p => p.Contains("a row for almonds has a version that cannot be read", StringComparison.Ordinal));
        Assert.DoesNotContain(copy.Problems, p => p.Contains("a row for brittle", StringComparison.Ordinal));
    }

    /// <summary>A formula to a workbook that moved makes a whole column of errors: not a whole table, so the station keeps its copy.</summary>
    [Fact]
    public void AColumnTheReadNeedsInWhichNothingReadsIsAFault()
    {
        using TempFolder dir = Fixture.Temp();
        FactsCopy copy = Read(dir, [FactsHeader, ["almonds", "1", XCell.Error("#REF!"), "Almonds."], ["brittle", "1", XCell.Error("#REF!"), "Sugar."]]);

        Assert.Contains(copy.Faults!, f => f.EndsWith("nothing in column \"status\" can be read, which says which rows are current", StringComparison.Ordinal));
    }

    [Fact]
    public void AKeyThatCannotBeReadGivesItsCodeNoFacts()
    {
        using TempFolder dir = Fixture.Temp();
        string path = new TestWorkbook()
            .Sheet("Facts", FactsHeader, ["almonds", "1", "current", "Almonds."], [XCell.Error("#N/A"), "1", "current", "Whose?"])
            .Sheet("Keys", KeysHeader, ["south", "1", "almonds"], ["south", "2", XCell.Error("#N/A")], ["south", XCell.Error("#N/A"), "almonds"])
            .Save(dir.File("b.xlsx"));
        FactsCopy copy = new FactsTableSource(new FactsSpec { Table = path, Sheet = "Facts", Keys = path, KeysSheet = "Keys", Site = "south" }, path, path).Read();

        Assert.Equal("almonds", copy.Find("1", null).Product);
        Assert.Null(copy.Find("2", null).Product);
        Assert.Equal(["the keys file's product for south's code 2 cannot be read, so it has no facts"], copy.Find("2", null).Notes);
        Assert.Contains($"{path} [Facts]: 1 row with a product that cannot be read is not used", copy.Problems);
        Assert.Contains($"{path} [Keys]: the row for almonds has a code that cannot be read, and is not used", copy.Problems);
        Assert.Equal(["almonds"], copy.Products.Keys);
    }

    /// <summary>Somebody crosses an ingredient out and leaves it to be seen: the label would print it.</summary>
    [Fact]
    public void TextStruckThroughIsNotReadAsWhatPrints()
    {
        using TempFolder dir = Fixture.Temp();
        string path = new TestWorkbook
        {
            Written = (_, xml) => xml
                .Replace("<si><t xml:space=\"preserve\">PART</t></si>", "<si><r><t>Almonds, </t></r><r><rPr><strike/></rPr><t>milk</t></r><r><rPr><b/></rPr><t>.</t></r></si>", StringComparison.Ordinal)
                .Replace("<si><t xml:space=\"preserve\">OFF</t></si>", "<si><r><rPr><strike val=\"0\"/></rPr><t>Almonds.</t></r><r><rPr><strike/></rPr><t xml:space=\"preserve\"> </t></r></si>", StringComparison.Ordinal),
        }.Sheet("Facts",
            FactsHeader,
            ["part", "1", "current", "PART"],
            ["off", "1", "current", "OFF"],
            ["whole", "1", "current", new XCell("s", "Sugar.") { Struck = true }, "Sugar."]).Save(dir.File("b.xlsx"));
        FactsCopy copy = new FactsTableSource(new FactsSpec { Table = path }, path, null).Read();

        Assert.Equal("\uFFFD", copy.Products["part"].Columns["ingredients"]);
        Assert.Equal("Almonds. ".Trim(), copy.Products["off"].Columns["ingredients"]);
        Assert.Equal("\uFFFD", copy.Products["whole"].Columns["ingredients"]);
        Assert.Equal("Sugar.", copy.Products["whole"].Columns["allergens"]);
        Assert.Contains(copy.Problems, p => p.Contains("has 2 cells that cannot be read, the first at D2: text struck through, which may not be meant to print", StringComparison.Ordinal));
        Assert.Empty(copy.Faults!);
    }

    /// <summary>A workbook LibreOffice saved, with one word of one statement struck through, and the whole of another.</summary>
    [Fact]
    public void AnotherProgramsStrikethroughIsSeen()
    {
        string path = Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "workbooks", "libreoffice-struck.xlsx");
        FactsCopy copy = new FactsTableSource(new FactsSpec { Table = path }, path, null).Read();

        Assert.Equal(["Almonds, salt.", "\uFFFD", "\uFFFD"], new[] { "almonds", "part", "whole" }.Select(p => copy.Products[p].Columns["ingredients"]));
    }

    [Fact]
    public void ASheetNamedForAFileOfTextIsSaid()
    {
        LabelConfig config = Fixture.Load();
        FactsSpec facts = config.Stations.First(s => s.Products.Facts is not null).Products.Facts!;
        facts.Sheet = "Facts";

        Assert.Contains(ConfigLoader.Validate(config), i => i.ToString()!.Contains("names the sheet \"Facts\", and \"table\" is not an Excel workbook", StringComparison.Ordinal));
    }

    private static FactsCopy Read(TempFolder dir, XCell[][] rows, Dictionary<string, string>? include = null)
    {
        string path = new TestWorkbook().Sheet("Facts", rows).Save(dir.File("facts.xlsx"));
        return new FactsTableSource(new FactsSpec { Table = path, Include = include ?? [] }, path, null).Read();
    }

    private static XCell[][] Cells(CsvTable table) =>
        [[.. table.Header.Select(h => (XCell)h)], .. table.Rows.Select(row => row.Select(value => value.Length == 0 ? XCell.None : (XCell)value).ToArray())];
}
