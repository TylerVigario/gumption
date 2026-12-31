using System.IO.Compression;
using System.Text;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A station's item list read from an Excel workbook (D32): the same list the same rows give
/// as CSV, its sheet named or the only one, and nothing guessed. What makes the workbook not
/// a whole list does not replace the station's copy; one cell that cannot be read is its
/// product's concern.
/// </summary>
public sealed class ExcelListTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);

    private static readonly XCell[] Header = ["code", "name", "price"];

    private static readonly XCell[] Almonds = [XCell.Number("100001"), "Roasted Almonds", XCell.Number("7.99", "\"$\"#,##0.00")];

    /// <summary>The fixture's north list as a workbook gives the products its CSV gives, by the columns the station maps.</summary>
    [Fact]
    public void AWorkbookGivesTheProductsItsCsvGives()
    {
        using TempFolder dir = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        ProductLoadResult csv = ProductLoader.Load(config, north);

        CsvTable list = CsvTable.Load(config.ResolvePath(north.Products.Path));
        XCell[][] rows = [[.. list.Header.Select(h => (XCell)h)], .. list.Rows.Select(row => row.Select((value, i) => list.Header[i] switch
        {
            "code" => XCell.Number(value),
            "price" when value.Length > 0 => XCell.Number(value, "\"$\"#,##0.00"),
            _ when value.Length == 0 => XCell.None,
            _ => value,
        }).ToArray())];
        north.Products.ReadFile(new TestWorkbook().Sheet("Items", rows).Save(dir.File("north.xlsx")));
        ProductLoadResult excel = ProductLoader.Load(config, north);

        Assert.Equal(csv.Products.Count, excel.Products.Count);
        for (int i = 0; i < csv.Products.Count; i++)
        {
            Assert.Equal(csv.Products[i].Fields.OrderBy(kv => kv.Key), excel.Products[i].Fields.OrderBy(kv => kv.Key));
        }

        Assert.Equal(csv.Problems.Count, excel.Problems.Count);
    }

    /// <summary>
    /// A workbook LibreOffice saved: a blank row above the header and among the products, an
    /// item number shown with its zeros, a formula with its result, and a second sheet left empty.
    /// </summary>
    [Fact]
    public void AWorkbookAnotherProgramSavedReadsAsItShows()
    {
        ItemList list = Load(Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "workbooks", "libreoffice.xlsx"));

        Assert.Empty(list.Problems);
        Assert.Equal(["Code", "Item name", "Price", "Ounces", "Priced on", "Bagged", "Half price"], list.Header);
        Assert.Equal(3, list.Rows.Count);
        Assert.Equal(["001042", "Roasted Almonds", "7.99", "7.0", "2026-12-15", "TRUE", "4.00"], list.Rows[0]);
        Assert.Equal(["001043", "Honey Cashews", "1234.50", "8.5", "2026-12-16", "FALSE", "617.25"], list.Rows[1]);
        Assert.Equal(["0A-7", "Dried Apricots & \"Pears\"", "5.49", "6.0", "2026-12-17", "TRUE", "2.75"], list.Rows[2]);
    }

    [Fact]
    public void WhatIsBesideAndBelowTheListIsNotPartOfIt()
    {
        using TempFolder dir = Fixture.Temp();
        ItemList list = Load(new TestWorkbook().Sheet("Items",
            [],
            Header,
            [.. Almonds, "a note with no heading over it"],
            [],
            [XCell.None, XCell.None, XCell.None, "another"],
            [XCell.Number("100002"), "Honey  Cashews ", XCell.None]).Save(dir.File("items.xlsx")));

        Assert.Empty(list.Problems);
        Assert.Equal(["code", "name", "price"], list.Header);
        Assert.Equal([["100001", "Roasted Almonds", "7.99"], ["100002", "Honey  Cashews ", ""]], list.Rows);
    }

    /// <summary>The first sheet, or the one last looked at, changes as people work in the file, so which holds the products is asked.</summary>
    [Fact]
    public void WhichSheetHoldsTheProductsIsAskedAndNeverGuessed()
    {
        using TempFolder dir = Fixture.Temp();
        string path = new TestWorkbook()
            .Sheet("Notes", ["to do"])
            .Sheet("Items", Header, Almonds)
            .Sheet("Sheet3")
            .Sheet("Old prices", "hidden", [Header, [XCell.Number("100001"), "Roasted Almonds", XCell.Number("6.5")]])
            .Save(dir.File("items.xlsx"));

        Assert.Equal(["Notes", "Items"], ExcelWorkbook.Open(path).Sheets);
        ItemList none = Load(path);
        Assert.Equal([$"{path}: it has more than one sheet, \"Notes\", \"Items\": choose the one that holds the products"], none.Faults);
        Assert.Empty(none.Rows);

        Assert.Equal("7.99", Assert.Single(Load(path, "items").Rows)[2]);
        Assert.Equal("6.5", Assert.Single(Load(path, "Old prices").Rows)[2]);
        Assert.Equal([$"{path} [Prices]: it has no sheet called \"Prices\", only \"Notes\", \"Items\", \"Sheet3\""], Load(path, "Prices").Faults);
        Assert.Equal([$"{path} [Sheet3]: its sheet \"Sheet3\" is empty"], Load(path, "Sheet3").Faults);

        // With one sheet that has anything on it, there is nothing to ask.
        Assert.Single(Load(new TestWorkbook().Sheet("Sheet1").Sheet("Items", Header, Almonds).Save(dir.File("one.xlsx"))).Rows);
    }

    /// <summary>
    /// An error, a formula saved with no result and a number that cannot be told are never
    /// read as empty: the station says which cells, the label that needs one is refused, and
    /// the other products' prices are read.
    /// </summary>
    [Fact]
    public void ACellThatCannotBeReadRefusesItsLabelAndNoOther()
    {
        using TempFolder dir = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        north.Products.Facts = null;
        XCell[] header = ["code", "name", "price", "uom", "net_wt", "template", "ingredients", "margin"];
        XCell[] Row(string code, XCell price, XCell margin) => [XCell.Number(code), $"Roasted Almonds {code[^1]}", price, "FW", XCell.Number("7"), "A", "Almonds.", margin];
        string path = new TestWorkbook().Sheet("Items",
            header,
            Row("100001", XCell.Number("7.99"), XCell.Error("#DIV/0!")),
            Row("100002", XCell.Error("#SPILL!"), XCell.Error("#DIV/0!")),
            Row("100003", XCell.Worked("B1*2", null), XCell.Number("1")),
            Row("100004", XCell.Number("1.2E+2", "0.00E+00"), XCell.Number("1"))).Save(dir.File("items.xlsx"));
        north.Products.ReadFile(path);

        ProductLoadResult read = ProductLoader.Load(config, north);

        Assert.Equal(
            [
                $"{path}: column \"price\" has 1 cell that cannot be read, at C3: an error, #SPILL!. A label that needs one is refused",
                $"{path}: column \"price\" has 1 cell that cannot be read, at C4: a formula with no result saved in the file: open the workbook in Excel and save it. A label that needs one is refused",
                $"{path}: column \"price\" has 1 cell that cannot be read, at C5: a number in the Scientific format, which Excel gives a code such as 12E4: format the cells as Text and enter them again, or as Number if they are numbers. A label that needs one is refused",
                $"{path}: column \"margin\" has 2 cells that cannot be read, the first at H2: an error, #DIV/0!. A label that needs one is refused",
            ],
            read.Problems);
        Assert.Empty(new ExcelItemSource(path).Load().Faults);
        Assert.Empty(ProductLoader.ColumnFaults(new ExcelItemSource(path).Load(), north.Products));

        var renderer = new LabelRenderer(config);
        TemplateSpec design = config.FindTemplate("standard")!;
        Assert.True(renderer.Render(north, design, read.Products[0], DateTime.Today).Printable);
        Assert.All(read.Products.Skip(1), p =>
        {
            LabelRender label = renderer.Render(north, design, p, DateTime.Today);
            Assert.False(label.Printable);
            Assert.Contains(label.Zones, z => z.Detail?.StartsWith("holds �, where its data could not be read", StringComparison.Ordinal) == true);
        });
    }

    /// <summary>Of a column the station reads, a workbook that lost it all, as when the file its formulas name has moved, is not a whole list.</summary>
    [Fact]
    public void AColumnOfErrorsDoesNotReplaceAWholeCopy()
    {
        using TempFolder dir = Fixture.Temp();
        var spec = new ProductSourceSpec { Kind = ProductSourceKind.Excel, Path = dir.File("items.xlsx"), Columns = { ["itemNumber"] = "code", ["price"] = "price" } };
        new TestWorkbook().Sheet("Items", Header, Almonds, [XCell.Number("100002"), "Honey Cashews", XCell.Number("8.99")]).Save(spec.Path);
        var clock = new TestClock(T0);
        var offline = new OfflineItemSource(ProductSources.Items(new LabelConfig(), spec), spec, new ItemsCopyStore(dir.File("copy")), clock);
        Assert.Null(offline.Load().CopyConfirmed);

        new TestWorkbook().Sheet("Items", Header, [XCell.Number("100001"), "Roasted Almonds", XCell.Error("#REF!")], [XCell.Number("100002"), "Honey Cashews", XCell.Error("#REF!")]).Save(spec.Path);
        clock.Now = T0.AddHours(2);
        ItemsLoad load = offline.Load();

        Assert.Equal(T0, load.CopyConfirmed);
        Assert.Equal([$"{spec.Path}: nothing in column \"price\" can be read, which this station reads for price"], load.NotTaken);
        Assert.Equal(["7.99", "8.99"], ProductLoader.Load(spec, load, null).Products.Select(p => p.Price));
    }

    [Fact]
    public void ARowWhoseItemNumberCannotBeReadIsSkippedAndSaid()
    {
        using TempFolder dir = Fixture.Temp();
        var spec = new ProductSourceSpec { Columns = { ["itemNumber"] = "code" } };
        string path = new TestWorkbook().Sheet("Items", Header, Almonds, [XCell.Number("120000", "0.00E+00"), "Honey Cashews", XCell.Number("8.99")]).Save(dir.File("items.xlsx"));

        ProductLoadResult read = ProductLoader.Load(spec, new ExcelItemSource(path), null);

        Assert.Equal("100001", Assert.Single(read.Products).Code);
        Assert.Contains(read.Problems, p => p.Contains("a row's item number cannot be read, and the row was skipped", StringComparison.Ordinal));
    }

    /// <summary>
    /// A workbook changed by one byte, cut short, or saved in another way says what to do.
    /// .NET unpacks the first without a word: a price of 7.99 reads as 8.99.
    /// </summary>
    [Fact]
    public void AFileThatIsNotAWholeWorkbookSaysSo()
    {
        using TempFolder dir = Fixture.Temp();
        TestWorkbook book = new TestWorkbook().Sheet("Items", Header, Almonds);
        byte[] whole = book.ToBytes(CompressionLevel.NoCompression);
        int at = Encoding.ASCII.GetString(whole).IndexOf("<v>7.99", StringComparison.Ordinal) + 3;
        byte[] changed = [.. whole];
        changed[at] = (byte)'8';

        Assert.Contains("it is damaged, or was read as it was being saved", Fault("changed.xlsx", changed), StringComparison.Ordinal);
        Assert.Contains("it is not whole, or was read as it was being saved", Fault("cut.xlsx", whole[..^40]), StringComparison.Ordinal);
        Assert.Contains("it has a password to open it, or is an older Excel workbook: save it as Excel Workbook (.xlsx) with no password", Fault("old.xlsx", [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1, 0, 0]), StringComparison.Ordinal);
        Assert.Contains("it is not an Excel workbook, though its name says so", Fault("list.xlsx", "code,name\n1,Almonds\n"u8.ToArray()), StringComparison.Ordinal);
        Assert.Contains("it is not an Excel workbook, though its name says so", Fault("empty.xlsx", []), StringComparison.Ordinal);

        // Nothing in a workbook may name a file outside it, or unpack to more than it is.
        var hostile = new TestWorkbook { Written = (name, xml) => name.EndsWith("sheet1.xml", StringComparison.Ordinal) ? xml.Replace("<worksheet", "<!DOCTYPE worksheet [<!ENTITY a SYSTEM \"file:///C:/Windows/win.ini\">]><worksheet", StringComparison.Ordinal) : xml };
        Assert.Contains("it is damaged: open it in Excel and save it again", Fault("dtd.xlsx", hostile.Sheet("Items", Header, Almonds).ToBytes()), StringComparison.Ordinal);

        string Fault(string name, byte[] bytes)
        {
            File.WriteAllBytes(dir.File(name), bytes);
            ItemList list = Load(dir.File(name));
            Assert.Empty(list.Header);
            string fault = Assert.Single(list.Faults);
            Assert.StartsWith(dir.File(name) + ": ", fault, StringComparison.Ordinal);
            Assert.Equal($"Not read: {fault}.", ItemListTest.Describe(list, new ProductSourceSpec()));
            return fault;
        }
    }

    /// <summary>
    /// A workbook somebody has open is read: Excel holds it for writing. Nothing of it is held
    /// after, since Excel saves by deleting the old file.
    /// </summary>
    [Fact]
    public void AWorkbookOpenInExcelIsRead()
    {
        using TempFolder dir = Fixture.Temp();
        string path = new TestWorkbook().Sheet("Items", Header, Almonds).Save(dir.File("items.xlsx"));
        using (new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.Read))
        {
            Assert.Throws<IOException>(() => File.ReadAllBytes(path));
            Assert.Single(Load(path).Rows);
        }

        ExcelWorkbook open = ExcelWorkbook.Open(path);
        File.Delete(path);
        Assert.Equal(["Items"], open.Sheets);
    }

    /// <summary>A workbook given another name, as an older one or OpenDocument's has, is not read as text.</summary>
    [Fact]
    public void AnotherSpreadsheetIsNotReadAsText()
    {
        using TempFolder dir = Fixture.Temp();
        string path = new TestWorkbook().Sheet("Items", Header, Almonds).Save(dir.File("items.ods"));

        ItemList list = ProductSources.Items(new LabelConfig(), new ProductSourceSpec { Path = path }).Load();

        Assert.Equal([$"{path}: this is not a file of text, but a spreadsheet or another program's own file: save it as CSV, or a product list or a facts table as an Excel workbook (.xlsx)"], list.Faults);
    }

    /// <summary>What other programs write: no cell addresses, text in the cell itself, text in runs of several fonts, and the strict form's own names.</summary>
    [Fact]
    public void WhatOtherProgramsWriteIsRead()
    {
        using TempFolder dir = Fixture.Temp();
        const string Rows =
            "<row><c t=\"inlineStr\"><is><t>code</t></is></c><c t=\"inlineStr\"><is><r><t>na</t></r><r><rPr><b/></rPr><t>me</t></r><rPh sb=\"0\" eb=\"1\"><t>aid</t></rPh></is></c><c t=\"inlineStr\"><is><t>on</t></is></c></row>" +
            "<row><c><v>100001</v></c><c t=\"str\"><f>A1</f><v>Trail_x0020_Mix_x000D_&#10;_x005F_x0041_</v></c><c t=\"d\"><v>2026-12-25T00:00:00</v></c></row>";
        var strict = new TestWorkbook
        {
            Written = (name, xml) => (name.EndsWith("sheet1.xml", StringComparison.Ordinal) ? xml.Replace("<sheetData>", "<sheetData>" + Rows, StringComparison.Ordinal) : xml)
                .Replace("http://schemas.openxmlformats.org/spreadsheetml/2006/main", "http://purl.oclc.org/ooxml/spreadsheetml/main", StringComparison.Ordinal)
                .Replace("http://schemas.openxmlformats.org/officeDocument/2006/relationships", "http://purl.oclc.org/ooxml/officeDocument/relationships", StringComparison.Ordinal),
        };

        ItemList list = Load(strict.Sheet("Items").Save(dir.File("items.xlsx")));

        Assert.Empty(list.Problems);
        Assert.Equal(["code", "name", "on"], list.Header);
        Assert.Equal(["100001", "Trail Mix\r\n_x0041_", "2026-12-25"], Assert.Single(list.Rows));
    }

    [Fact]
    public void AColumnNamedTwiceIsAFaultAsInACsv()
    {
        using TempFolder dir = Fixture.Temp();
        string path = new TestWorkbook().Sheet("Items", ["code", "price", "Price"], Almonds).Save(dir.File("items.xlsx"));

        Assert.Equal([$"{path}: column \"price\" appears more than once; the first is used"], Load(path).Faults);
    }

    /// <summary>
    /// The configuration says a workbook is one, with <c>"kind": "excel"</c>, which an earlier
    /// Gumption refuses, so a station following a shared site keeps the setup it has; one
    /// named as a CSV is refused here too, saying what to write.
    /// </summary>
    [Theory]
    [InlineData("\"kind\": \"excel\", \"path\": \"items/north.xlsx\", \"sheet\": \"Items\",", null)]
    [InlineData("\"path\": \"items/north.xlsx\",", "\"items/north.xlsx\" is an Excel workbook: set \"kind\" to \"excel\"")]
    [InlineData("\"kind\": \"excel\", \"path\": \"items/north.csv\",", "\"items/north.csv\" is not an Excel workbook (.xlsx or .xlsm): for a file of text, set \"kind\" to \"csv\"")]
    public void AStationSaysItsListIsAWorkbook(string written, string? refused)
    {
        using TempFolder dir = Fixture.Temp();
        foreach (string file in Directory.EnumerateFiles(Fixture.Folder, "*", SearchOption.AllDirectories))
        {
            string copy = Path.Combine(dir.Path, Path.GetRelativePath(Fixture.Folder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy);
        }

        new TestWorkbook().Sheet("Notes", ["to do"]).Sheet("Items", Header, Almonds).Save(dir.File(Path.Combine("items", "north.xlsx")));
        string config = dir.File("gumption.jsonc");
        File.WriteAllText(config, File.ReadAllText(config).Replace("\"path\": \"items/north.csv\",", written, StringComparison.Ordinal));

        LoadResult result = ConfigLoader.Load(config);

        Assert.Equal(refused, result.Issues.FirstOrDefault(i => i.Severity == IssueSeverity.Error)?.Message);
        if (refused is null)
        {
            IItemSource source = ProductSources.Items(result.Config!, result.Config!.FindStation("north")!.Products);
            Assert.EndsWith("north.xlsx [Items]", source.Source, StringComparison.Ordinal); // another sheet's copy is not this list's
            Assert.Single(source.Load().Rows);
        }
    }

    /// <summary>A file chosen is read as what its name says, and a sheet belongs to the file it was chosen in.</summary>
    [Fact]
    public void AFileIsReadAsWhatItsNameSays()
    {
        var spec = new ProductSourceSpec();
        spec.ReadFile("items.XLSX");
        spec.Sheet = "Items";
        Assert.Equal(ProductSourceKind.Excel, spec.Kind);

        spec.ReadFile("ITEMS.xlsx");
        Assert.Equal("Items", spec.Sheet);

        spec.ReadFile("macros.xlsm");
        Assert.Equal((ProductSourceKind.Excel, null), (spec.Kind, spec.Sheet));

        spec.ReadFile("items.csv");
        Assert.Equal(ProductSourceKind.Csv, spec.Kind);
    }

    private static ItemList Load(string path, string? sheet = null) => new ExcelItemSource(path, sheet).Load();
}
