using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The station's offline copy of its item list, as of its facts: kept on every read that is
/// a whole list, printed from when the list cannot be read or is not whole, and every
/// label held once it is older than the site allows. A list lacking a column the station is
/// set up to read is not whole, and is reported rather than read as blanks.
/// </summary>
public sealed class OfflineItemsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);

    private const string Header = "code,name,price,uom,net_wt,template,ingredients";

    [Fact]
    public void TheListIsKeptAndPrintedFromWhenItCannotBeRead()
    {
        using TempFolder dir = Fixture.Temp();
        (Switchable source, string list, ProductSourceSpec spec) = Source(dir);
        var clock = new TestClock(T0);
        var offline = new OfflineItemSource(source, spec, Store(dir), clock);

        ProductLoadResult live = ProductLoader.Load(spec, offline.Load(), null);
        source.Down = true;
        clock.Now = T0.AddHours(2);
        ItemsLoad copied = offline.Load();
        ProductLoadResult fromCopy = ProductLoader.Load(spec, copied, null);

        Assert.Equal(T0, copied.CopyConfirmed);
        Assert.Null(copied.Hold);
        Assert.Equal($"items: {list} could not be read (the share is not there); printing from this station's copy, last confirmed current 2 h ago", copied.Problems[0]);
        Assert.Equal(live.Products.Count, fromCopy.Products.Count);
        for (int i = 0; i < live.Products.Count; i++)
        {
            Assert.Equal(live.Products[i].Fields.OrderBy(kv => kv.Key), fromCopy.Products[i].Fields.OrderBy(kv => kv.Key));
            Assert.Equal(live.Products[i].Sources.OrderBy(kv => kv.Key), fromCopy.Products[i].Sources.OrderBy(kv => kv.Key));
            Assert.Empty(fromCopy.Products[i].Holds);
        }

        Assert.Equal(live.Problems, fromCopy.Problems.Skip(1));
    }

    [Fact]
    public void AnOldCopyOfTheItemsWarnsAndThenHoldsEveryLabel()
    {
        using TempFolder dir = Fixture.Temp();
        (Switchable source, _, ProductSourceSpec spec) = Source(dir);
        var clock = new TestClock(T0);
        var offline = new OfflineItemSource(source, spec, Store(dir), clock);
        offline.Load();
        source.Down = true;

        clock.Now = T0.AddHours(23);
        Assert.DoesNotContain(offline.Load().Problems, p => p.Contains("warning", StringComparison.Ordinal));
        clock.Now = T0.AddHours(25);
        Assert.Contains("items: the copy is older than this setup's 24 h warning", offline.Load().Problems);

        clock.Now = T0.AddDays(8);
        ItemsLoad held = offline.Load();
        Assert.Equal("the copy of the item list was last confirmed current 8 days ago, more than the 7 days this setup allows; reconnect the item list before printing", held.Hold);
        Assert.All(ProductLoader.Load(spec, held, null).Products, p => Assert.Equal(held.Hold, Assert.Single(p.Holds)));

        spec.Offline = new OfflineSpec { RefuseAfterDays = null };
        Assert.Null(new OfflineItemSource(source, spec, Store(dir), clock).Load().Hold);
    }

    /// <summary>
    /// A list caught half-written, or exported with a column renamed, does not replace a
    /// whole copy: the station prints from the copy, says why, and says what is wrong.
    /// </summary>
    [Theory]
    [InlineData("", "the file is empty")]
    [InlineData(Header + "\n100001,Roasted Almonds,7.49,FW,7,A,\"Almonds, sea", "the file ends inside a quoted field")]
    [InlineData(Header + "\n100001,Roasted Almonds,7.49,FW,7,A,\n100002,Honey Cashews,8.99\n", "record 3 has 3 fields, the header has 7")]
    [InlineData("code,name,price,uom,net_wt,template,name\n100001,Roasted Almonds,7.49,FW,7,A,X\n", "column \"name\" appears more than once")]
    [InlineData("sku,name,price,uom,net_wt,template,ingredients\n100001,Roasted Almonds,7.49,FW,7,A,\n", "there is no column \"code\", which holds each row's item number")]
    [InlineData("code,name,Price1,uom,net_wt,template,ingredients\n100001,Roasted Almonds,7.49,FW,7,A,\n", "there is no column \"price\", which this station reads for price")]
    public void AListThatIsNotWholeDoesNotReplaceAWholeCopy(string broken, string fault)
    {
        using TempFolder dir = Fixture.Temp();
        (Switchable source, string list, ProductSourceSpec spec) = Source(dir);
        var clock = new TestClock(T0);
        ItemsCopyStore store = Store(dir);
        var offline = new OfflineItemSource(source, spec, store, clock);
        Assert.Null(offline.Load().CopyConfirmed);

        File.WriteAllText(list, broken);
        clock.Now = T0.AddHours(2);
        ItemsLoad load = offline.Load();

        Assert.Equal(T0, load.CopyConfirmed); // the copy's, which a read not taken does not confirm
        Assert.Contains(fault, Assert.Single(load.NotTaken!), StringComparison.Ordinal);
        Assert.Equal($"items: {list} was read but not taken, since it is not a whole list; printing from this station's copy, last confirmed current 2 h ago", load.Problems[0]);
        Assert.Contains(fault, load.Problems[1], StringComparison.Ordinal);
        Assert.Equal("7.99", ProductLoader.Load(spec, load, null).Products.Single(p => p.Code == "100001").Price);
        Assert.Single(Directory.GetFiles(store.Folder, "items-*.json"));
        Assert.Equal(T0, store.LoadCurrent().State.Confirmed);
    }

    /// <summary>
    /// An export that changes its separator, read with the station's, is not a whole list:
    /// the station prints from its copy, and says which separator the file looks to have.
    /// </summary>
    [Fact]
    public void AListReadWithTheWrongSeparatorDoesNotReplaceAWholeCopy()
    {
        using TempFolder dir = Fixture.Temp();
        (Switchable source, string list, ProductSourceSpec spec) = Source(dir);
        var clock = new TestClock(T0);
        var offline = new OfflineItemSource(source, spec, Store(dir), clock);
        offline.Load();

        File.WriteAllText(list, File.ReadAllText(list).Replace(',', '\t'));
        clock.Now = T0.AddHours(2);
        ItemsLoad load = offline.Load();

        Assert.Equal(T0, load.CopyConfirmed);
        Assert.Contains(load.NotTaken!, f => f.Contains("its header reads as one column holding tabs: the file looks separated by tabs, and is read as separated by commas", StringComparison.Ordinal));
        Assert.Equal("7.99", ProductLoader.Load(spec, load, null).Products.Single(p => p.Code == "100001").Price);
    }

    /// <summary>With no whole copy to fall back on, the newest read is all there is, and it is taken, faults and all.</summary>
    [Fact]
    public void WithNoWholeCopyTheNewestListIsTaken()
    {
        using TempFolder dir = Fixture.Temp();
        (Switchable source, string list, ProductSourceSpec spec) = Source(dir);
        string whole = File.ReadAllText(list);
        var offline = new OfflineItemSource(source, spec, Store(dir), new TestClock(T0));

        File.WriteAllText(list, whole.Replace("code,name,price,", "code,name,Price1,", StringComparison.Ordinal));
        ItemsLoad first = offline.Load();
        Assert.Null(first.CopyConfirmed);
        Assert.Null(first.NotTaken);
        ProductLoadResult products = ProductLoader.Load(spec, first, null);
        Assert.Contains($"{list}: there is no column \"price\", which this station reads for price", products.Problems);
        Assert.Equal(string.Empty, products.Products[0].Price);

        File.WriteAllText(list, whole);
        Assert.Null(offline.Load().NotTaken);
        File.WriteAllText(list, string.Empty);
        Assert.NotNull(offline.Load().NotTaken);
    }

    /// <summary>Only the copy before the current one is kept: a list whose prices change every day would otherwise fill the disk.</summary>
    [Fact]
    public void OnlyTheCopyBeforeTheCurrentOneIsKept()
    {
        using TempFolder dir = Fixture.Temp();
        (Switchable source, string list, ProductSourceSpec spec) = Source(dir);
        string whole = File.ReadAllText(list);
        var clock = new TestClock(T0);
        ItemsCopyStore store = Store(dir);
        var offline = new OfflineItemSource(source, spec, store, clock);

        offline.Load();
        string first = Path.GetFileName(Assert.Single(Directory.GetFiles(store.Folder, "items-*.json")));
        foreach (string price in (string[])["8.49", "8.99"])
        {
            clock.Now += TimeSpan.FromDays(1);
            File.WriteAllText(list, whole.Replace("Roasted Almonds,7.99", $"Roasted Almonds,{price}", StringComparison.Ordinal));
            offline.Load();
        }

        string[] kept = [.. Directory.GetFiles(store.Folder, "items-*.json").Select(f => Path.GetFileName(f)).Order()];
        Assert.Equal(2, kept.Length);
        Assert.DoesNotContain(first, kept);
        Assert.Contains(store.LoadCurrent().State.Copy, kept);
        Assert.Equal("8.99", ProductLoader.Load(spec, ItemsLoad.Read(store.LoadCurrent().Copy), null).Products[0].Price);

        // The same content again confirms the copy and deletes nothing.
        clock.Now += TimeSpan.FromHours(1);
        offline.Load();
        Assert.Equal(kept, Directory.GetFiles(store.Folder, "items-*.json").Select(f => Path.GetFileName(f)).Order());
        Assert.Equal(T0.AddDays(2), store.LoadCurrent().State.FirstRead);
        Assert.Equal(clock.Now, store.LoadCurrent().State.Confirmed);
    }

    /// <summary>A copy is of the list it was read from: a station pointed at another list that cannot be read does not print the first one's items.</summary>
    [Fact]
    public void ACopyOfAnotherListIsNotUsed()
    {
        using TempFolder dir = Fixture.Temp();
        (Switchable source, string list, ProductSourceSpec spec) = Source(dir);
        ItemsCopyStore store = Store(dir);
        new OfflineItemSource(source, spec, store, new TestClock(T0)).Load();

        string other = Path.Combine(dir.Path, "source", "other.csv");
        var elsewhere = new OfflineItemSource(new CsvItemSource(other), spec, store, new TestClock(T0));

        IOException ex = Assert.Throws<IOException>(elsewhere.Load);
        Assert.EndsWith($"; and this station's offline copy is of {list}, not of {other}", ex.Message, StringComparison.Ordinal);

        // Once the other list can be read, it is taken, and becomes the copy.
        File.WriteAllText(other, $"{Header}\n200001,Walnuts,6.99,FW,8,A,\n");
        Assert.Equal("Walnuts", ProductLoader.Load(spec, elsewhere.Load(), null).Products.Single().Name);
        Assert.Equal(other, store.LoadCurrent().Copy.Source);
    }

    /// <summary>
    /// A mapped column the list lacks used to read as a blank on every label. It is reported,
    /// unless another column the field may come from is there, or the field may come from the
    /// facts.
    /// </summary>
    [Fact]
    public void AMappedColumnTheListLacksIsReportedNotReadAsBlank()
    {
        var list = new ItemList("list.csv", ["code", "name", "Price1"], [["1", "Walnuts", "6.99"]], []);
        var spec = new ProductSourceSpec
        {
            Path = "list.csv",
            Columns = new(StringComparer.OrdinalIgnoreCase)
            {
                ["itemNumber"] = "code",
                ["price"] = "price|Price1",
                ["uom"] = "unit",
                ["ingredients"] = "facts.ingredients|ingredient_text",
                ["fixedWeight"] = "net|weight",
            },
            Include = new(StringComparer.OrdinalIgnoreCase) { ["status"] = "^1" },
        };

        Assert.Equal(
            [
                "list.csv: there is no column \"unit\", which this station reads for uom",
                "list.csv: there is no column \"net\" or \"weight\", which this station reads for fixedWeight",
                "list.csv: there is no column \"status\", which the include filter names; no rows match it",
            ],
            ProductLoader.ColumnFaults(list, spec));
        Assert.Empty(ProductLoader.ColumnFaults(new ItemList("empty.csv", [], [], []), spec)); // its own fault says it is empty
    }

    [Fact]
    public void TheCopyReadsBackAsTheList()
    {
        var list = new ItemList("list.csv", ["code", "name"], [["1", "Walnuts, \"halves\""], ["2"]], ["list.csv: record 3 has 1 fields, the header has 2"])
        {
            Faults = ["list.csv: record 3 has 1 fields, the header has 2"],
        };

        ItemList back = ItemList.FromJson(list.ToJson());

        Assert.Equal(list.Source, back.Source);
        Assert.Equal(list.Header, back.Header);
        Assert.Equal(list.Rows, back.Rows);
        Assert.Equal(list.Problems, back.Problems);
        Assert.Equal(list.Faults, back.Faults);
        Assert.Equal(list.ToJson(), back.ToJson());

        byte[] later = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(list.ToJson()).Replace("gumption.items-copy/1", "gumption.items-copy/2", StringComparison.Ordinal));
        Assert.Contains("this version of Gumption reads \"gumption.items-copy/1\"", Assert.Throws<InvalidDataException>(() => ItemList.FromJson(later)).Message, StringComparison.Ordinal);
    }

    /// <summary>The fixture's north item list, copied so a test can break it, with the north station's columns.</summary>
    private static (Switchable Source, string List, ProductSourceSpec Spec) Source(TempFolder dir)
    {
        string folder = Path.Combine(dir.Path, "source");
        Directory.CreateDirectory(folder);
        string list = Path.Combine(folder, "north.csv");
        File.Copy(Path.Combine(Fixture.Folder, "items", "north.csv"), list);
        ProductSourceSpec spec = Fixture.Load().FindStation("north")!.Products;
        return (new Switchable(new CsvItemSource(list)), list, spec);
    }

    private static ItemsCopyStore Store(TempFolder dir) => new(Path.Combine(dir.Path, "copy"));

    /// <summary>An item source that can be taken down, as a share goes away.</summary>
    private sealed class Switchable(IItemSource source) : IItemSource
    {
        public bool Down { get; set; }

        public string Source => source.Source;

        public ItemList Load() => Down ? throw new IOException("the share is not there") : source.Load();
    }
}
