using Gumption.Configuration;
using Gumption.Printing;
using Xunit;

namespace Gumption.Tests;

/// <summary>Orders of labels left in a folder by another program (D42).</summary>
public sealed class OrderFolderTests
{
    private static OrderFolder Folder(TempFolder temp, OrderSpec? spec = null)
    {
        Directory.CreateDirectory(temp.File("orders"));
        return new OrderFolder(spec ?? new OrderSpec { Folder = "orders" }, temp.File("orders"), temp.File("machine/north.json"));
    }

    private static void Leave(TempFolder temp, string name, string text) => File.WriteAllText(Path.Combine(temp.File("orders"), name), text);

    [Fact]
    public void AnOrderIsReadAndARowAskingForNoneIsNotInIt()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        Leave(temp, "monday.csv", "Item,Name,Quantity,Lot code\n0012,Almonds,12,A17\n13,Pecans,,\n14,Cashews,0,\n15,Walnuts,3.000,\n");
        Order order = Assert.Single(folder.Load());
        Assert.Null(order.Problem);
        Assert.Equal([("0012", 12, ""), ("15", 3, "")], order.Lines.Select(l => (l.Item, l.Quantity, l.Design)));
        Assert.Equal("A17", order.Lines[0].Values["lot code"]);
    }

    [Theory]
    [InlineData("1,twelve", "\"twelve\" is not a number of labels")]
    [InlineData("1,-3", "\"-3\" is not a number of labels")]
    [InlineData("1,2.5", "\"2.5\" is not a number of labels")]
    [InlineData("1,\"2,5\"", "\"2,5\" is not a number of labels")]
    [InlineData("1,1000", "1000 is more than the 999 a station prints of one label")]
    [InlineData(",45", "a row with no item number, for 45")]
    public void ARowThatCannotBeReadSaysWhy(string row, string why)
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        Leave(temp, "a.csv", $"item,quantity\n{row}\n");
        Assert.Equal(why, Assert.Single(Assert.Single(folder.Load()).Lines).Problem);
    }

    /// <summary>None of a file that is cut short, or is some other list, is offered: part of an order looks like a whole one.</summary>
    [Theory]
    [InlineData("item,quantity\n1,2\n2", "Record 3 has 1 fields")]
    [InlineData("item,quantity\n1,\"2", "quote")]
    [InlineData("item;quantity\n1;2\n", "semicolons")]
    [InlineData("code,quantity\n1,2\n", "It has no column headed \"item\"")]
    [InlineData("item,quantity\n1,0\n", "It asks for no labels")]
    [InlineData("", "The file is empty")]
    public void AFileThatIsNotAWholeOrderSaysWhy(string text, string why)
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        Leave(temp, "a.csv", text);
        Order order = Assert.Single(folder.Load());
        Assert.Contains(why, order.Problem, StringComparison.Ordinal);
        Assert.Empty(order.Lines);
    }

    [Fact]
    public void AWholeStockListIsNotAnOrder()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        Leave(temp, "a.csv", "item,quantity\n" + string.Concat(Enumerable.Range(1, OrderFolder.MostLines + 1).Select(i => $"{i},5\n")));
        Assert.Contains("is it another list?", Assert.Single(folder.Load()).Problem, StringComparison.Ordinal);
    }

    /// <summary>A program that writes under another name and then renames is never read half way, and Excel's own file beside an open workbook is not an order.</summary>
    [Fact]
    public void OnlyOrdersAreListedOldestFirst()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        foreach (string name in new[] { "b.csv", "a.CSV", "c.csv.tmp", "~$d.xlsx", "notes.txt" })
        {
            Leave(temp, name, "item,quantity\n1,1\n");
        }

        Directory.CreateDirectory(Path.Combine(temp.File("orders"), "done.csv"));
        File.SetLastWriteTimeUtc(Path.Combine(temp.File("orders"), "b.csv"), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(["b.csv", "a.CSV"], folder.Names());
    }

    [Fact]
    public void AFileAnotherProgramIsWritingIsSaidAndReadLater()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        string path = Path.Combine(temp.File("orders"), "a.csv");
        using (var writing = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read))
        {
            writing.Write("item,quantity\n1,2\n"u8);
            writing.Flush();
            Assert.StartsWith("It cannot be read, and may be open in another program", Assert.Single(folder.Load()).Problem, StringComparison.Ordinal);
        }

        Assert.Null(Assert.Single(folder.Load()).Problem);
    }

    [Fact]
    public void AColumnsNameASeparatorAndAnEncodingAreTheSites()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp, new OrderSpec
        {
            Folder = "orders",
            Columns = new OrderColumns { Item = "SKU", Quantity = "Qty", Design = "Label" },
            Delimiter = "semicolon",
            Encoding = "windows-1252",
        });
        File.WriteAllBytes(Path.Combine(temp.File("orders"), "a.csv"), [.. "sku;qty;label;note\n7;2;Shelf;caf"u8, 0xE9, (byte)'\n']);
        OrderLine line = Assert.Single(Assert.Single(folder.Load()).Lines);
        Assert.Equal(("7", 2, "Shelf", "café"), (line.Item, line.Quantity, line.Design, line.Values["note"]));
    }

    /// <summary>A workbook is an order too. A cell in it that cannot be read stops all of it, where a blank only asks for none.</summary>
    [Fact]
    public void AWorkbookIsAnOrder()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        string[] header = ["Item", "Quantity"];
        new TestWorkbook().Sheet("Today", [.. header], [XCell.Number("100001"), XCell.Number("12")], [XCell.Number("100002"), XCell.None]).Save(temp.File("orders/a.xlsx"));
        Order order = Assert.Single(folder.Load());
        Assert.Null(order.Problem);
        Assert.Equal(("100001", 12), order.Lines.Select(l => (l.Item, l.Quantity)).Single());
        folder.MarkPrinted(order, order.Lines[0].Row);
        Assert.Empty(folder.Load());

        new TestWorkbook().Sheet("Today", [.. header], [XCell.Number("1"), XCell.Number("1.2E+2", "0.00E+00")]).Save(temp.File("orders/b.xlsx"));
        Assert.NotNull(Assert.Single(folder.Load()).Problem);
        Assert.Empty(Assert.Single(folder.Load()).Lines);
    }

    /// <summary>What has printed is remembered with Gumption closed, and the file goes once all of it has.</summary>
    [Fact]
    public void AnOrderLeavesOnceEveryRowHasPrinted()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        Leave(temp, "a.csv", "item,quantity\n1,2\n2,3\n");
        folder.MarkPrinted(folder.Read("a.csv")!, 0);

        folder = Folder(temp);
        Order half = Assert.Single(folder.Load());
        Assert.Equal("2", Assert.Single(half.Waiting).Item);
        folder.MarkPrinted(half, 1);
        Assert.Empty(folder.Load());
        Assert.True(File.Exists(Path.Combine(temp.File("orders"), OrderFolder.Done, "a.csv")));

        // The same order again another day is another order, and takes nothing's place.
        Leave(temp, "a.csv", "item,quantity\n1,2\n2,3\n");
        Order again = Assert.Single(folder.Load());
        Assert.Equal(2, again.Waiting.Count);
        folder.PutAway(again);
        Assert.Equal(["a (2).csv", "a.csv"], Directory.GetFiles(Path.Combine(temp.File("orders"), OrderFolder.Done)).Select(f => Path.GetFileName(f)!).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void AnOrderWrittenAgainWhileItsFirstPrintsStays()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        Leave(temp, "a.csv", "item,quantity\n1,2\n");
        Order first = folder.Read("a.csv")!;
        Leave(temp, "a.csv", "item,quantity\n1,2\n5,6\n");
        folder.MarkPrinted(first, 0);
        Assert.Equal(["1", "5"], Assert.Single(folder.Load()).Waiting.Select(l => l.Item));
    }

    /// <summary>Not knowing what has printed is not the same as nothing having printed.</summary>
    [Fact]
    public void WhatHasPrintedIsNeverGuessedAt()
    {
        using var temp = new TempFolder();
        OrderFolder folder = Folder(temp);
        Leave(temp, "a.csv", "item,quantity\n1,2\n");
        Directory.CreateDirectory(temp.File("machine"));
        File.WriteAllText(temp.File("machine/north.json"), "{ \"format\":");
        Assert.Throws<InvalidDataException>(folder.Load);
    }

    [Fact]
    public void TheConfigurationSaysWhatIsWrongWithTheFolder()
    {
        using var temp = new TempFolder();
        string site = temp.File("site"), stores = Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");
        foreach (string file in Directory.EnumerateFiles(stores, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(site, Path.GetRelativePath(stores, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }

        LabelConfig config = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc")).Config!;
        foreach (StationProfile station in config.Stations)
        {
            station.Orders = new OrderSpec { Folder = "orders", Delimiter = station.Id == "north" ? "dash" : "comma" };
        }

        ConfigIssue[] said = [.. ConfigLoader.Validate(config).Where(i => i.Where.Contains(".orders", StringComparison.Ordinal))];
        Assert.Contains(said, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".orders.delimiter", StringComparison.Ordinal));
        Assert.Contains(said, i => i.Message.Contains("is not there", StringComparison.Ordinal));
        Assert.Contains(said, i => i.Message.Contains("a folder of its own", StringComparison.Ordinal));
    }
}
