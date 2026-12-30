using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The station's offline copy of its facts: kept on every read that is a whole table,
/// printed from when the source cannot be read or is not whole, its age measured from the
/// last confirmation, and every label held once it is older than the site allows.
/// </summary>
public sealed class OfflineCopyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 9, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("north")]
    [InlineData("south")] // a fallback site, so mapping notes travel in the copy too
    public void ACopyReadBackGivesTheSameProductsAsTheSource(string stationId)
    {
        using TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station(stationId);
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var clock = new TestClock(T0);
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec(), clock);
        IItemSource items = ProductSources.Items(config, station.Products);

        ProductLoadResult live = ProductLoader.Load(station.Products, items, offline);
        facts.Down = true;
        clock.Now = T0.AddHours(2);
        ProductLoadResult copied = ProductLoader.Load(station.Products, items, offline);

        Assert.Null(live.FactsCopyConfirmed);
        Assert.Equal(T0, copied.FactsCopyConfirmed);
        Assert.Equal(live.Products.Count, copied.Products.Count);
        for (int i = 0; i < live.Products.Count; i++)
        {
            Assert.Equal(live.Products[i].Fields.OrderBy(kv => kv.Key), copied.Products[i].Fields.OrderBy(kv => kv.Key));
            Assert.Equal(live.Products[i].Sources.OrderBy(kv => kv.Key), copied.Products[i].Sources.OrderBy(kv => kv.Key));
            Assert.Equal(live.Products[i].Notes, copied.Products[i].Notes);
            Assert.Empty(copied.Products[i].Holds);
        }

        Assert.StartsWith("facts: ", copied.Problems[0], StringComparison.Ordinal);
        Assert.Contains("confirmed current 2 h ago", copied.Problems[0], StringComparison.Ordinal);
        Assert.Equal(live.Problems, copied.Problems.Skip(1));
    }

    [Fact]
    public void WhatTheStationWouldReportAboutAProductTravelsWithTheCopy()
    {
        // An expected value that does not match is worked out when the copy is made.
        using TempFolder dir = Fixture.Temp();
        string table = Path.Combine(Fixture.Folder, "facts", "products.csv");
        var spec = new FactsSpec { Table = table, Expect = new(StringComparer.OrdinalIgnoreCase) { ["label"] = "(?i)^(house)?$" } };
        var facts = new Switchable(new FactsTableSource(spec, table, null));
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec(), new TestClock(T0));

        FactsMatch live = offline.Load().Copy.Find("1", "pistachios");
        facts.Down = true;
        FactsMatch copied = offline.Load().Copy.Find("1", "pistachios");

        Assert.Contains(live.Notes, n => n.Contains("label for pistachios is \"resale\"", StringComparison.Ordinal));
        Assert.Equal(live.Notes, copied.Notes);
        Assert.Equal(live.Columns.OrderBy(kv => kv.Key), copied.Columns.OrderBy(kv => kv.Key));
    }

    [Fact]
    public void TheAgeIsMeasuredFromTheLastConfirmationNotFromWhenTheFactsChanged()
    {
        using TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station("north");
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var clock = new TestClock(T0);
        var store = new FactsCopyStore(dir.Path);
        var offline = new OfflineFactsSource(facts, store, new OfflineSpec(), clock);

        offline.Load();
        clock.Now = T0.AddDays(3);
        offline.Load(); // the same facts, read again: old but current
        facts.Down = true;
        clock.Now = T0.AddDays(3).AddHours(2);
        FactsLoad load = offline.Load();

        Assert.Equal(T0.AddDays(3), load.CopyConfirmed);
        Assert.Null(load.Hold);
        Assert.DoesNotContain(load.Problems, p => p.Contains("warning", StringComparison.Ordinal));
        Assert.Single(Directory.GetFiles(dir.Path, "facts-*.json")); // one content, one file
        Assert.Equal(T0, store.LoadCurrent().State.FirstRead);
    }

    [Fact]
    public void AnOldCopyWarnsAndThenHoldsEveryLabel()
    {
        using TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station("north");
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var clock = new TestClock(T0);
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec(), clock);
        IItemSource items = ProductSources.Items(config, station.Products);
        ProductLoader.Load(station.Products, items, offline);
        facts.Down = true;

        clock.Now = T0.AddHours(25);
        ProductLoadResult warned = ProductLoader.Load(station.Products, items, offline);
        Assert.Contains(warned.Problems, p => p.Contains("older than this setup's 24 h warning", StringComparison.Ordinal));
        Assert.All(warned.Products, p => Assert.Empty(p.Holds));

        clock.Now = T0.AddDays(8);
        ProductLoadResult held = ProductLoader.Load(station.Products, items, offline);
        Assert.All(held.Products, p => Assert.Contains("more than the 7 days this setup allows", Assert.Single(p.Holds), StringComparison.Ordinal));

        // Held means not printable, whatever the design, and the preflight says why.
        Product almonds = held.Products.Single(p => p.Code == "100001");
        TemplateSpec template = TemplateSelection.For(config, station, almonds);
        Assert.False(new LabelRenderer(config).Render(station, template, almonds, T0.UtcDateTime, rasterize: false).Printable);
        PreflightRow row = Preflight.Run(config, station, [almonds]).Single();
        Assert.Equal(PreflightStatus.Blocked, row.Status);
        Assert.StartsWith("the facts copy was last confirmed current 8 days ago", row.Findings[0], StringComparison.Ordinal);
    }

    [Fact]
    public void ASiteCanTurnTheHoldOff()
    {
        using TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station("north");
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var clock = new TestClock(T0);
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec { RefuseAfterDays = null }, clock);
        offline.Load();
        facts.Down = true;
        clock.Now = T0.AddDays(30);

        Assert.Null(offline.Load().Hold);
    }

    [Fact]
    public void WithNoCopyTheErrorSaysSo()
    {
        using TempFolder dir = Fixture.Temp();
        var offline = new OfflineFactsSource(new Switchable(null!) { Down = true }, new FactsCopyStore(dir.Path), new OfflineSpec(), new TestClock(T0));

        IOException ex = Assert.Throws<IOException>(offline.Load);
        Assert.Contains("the share is not there", ex.Message, StringComparison.Ordinal);
        Assert.Contains("no offline copy could be used", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAlteredCopyIsNotUsed()
    {
        using TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station("north");
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec(), new TestClock(T0));
        offline.Load();
        string copy = Directory.GetFiles(dir.Path, "facts-*.json").Single();
        File.WriteAllText(copy, File.ReadAllText(copy).Replace("Almonds, sea salt.", "Almonds.", StringComparison.Ordinal));
        facts.Down = true;

        IOException ex = Assert.Throws<IOException>(offline.Load);
        Assert.Contains("does not match its recorded hash", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnreachableFactsTableIsAWarningNotAnError()
    {
        // At a station the table may sit on a share that is down; the offline copy covers that.
        string text = File.ReadAllText(Fixture.ConfigPath)
            .Replace("\"facts/products.csv\"", "\"facts/not-here.csv\"", StringComparison.Ordinal);

        LoadResult result = ConfigLoader.Parse(text, Fixture.Folder);

        Assert.True(result.Ok, string.Join(Environment.NewLine, result.Issues));
        Assert.Contains(result.Issues, i => i.Severity == IssueSeverity.Warning && i.Message.Contains("offline copy", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(10.0, 0.0, 7.0, "warnAfterHours")]
    [InlineData(10.0, 24.0, 0.0, "refuseAfterDays")]
    [InlineData(0.0, 24.0, 7.0, "checkMinutes")]
    [InlineData(1441.0, 24.0, 7.0, "checkMinutes")]
    [InlineData(double.NaN, 24.0, 7.0, "checkMinutes")]
    public void OfflineThresholdsMustBePositive(double check, double warn, double refuse, string where)
    {
        LabelConfig config = Fixture.Load();
        config.FindStation("north")!.Products.Offline = new OfflineSpec { CheckMinutes = check, WarnAfterHours = warn, RefuseAfterDays = refuse };

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(where, StringComparison.Ordinal));
    }

    /// <summary>
    /// A table caught half-written, or saved half-edited, does not replace a whole copy:
    /// the station prints from the copy, says why, and lists what is wrong with the table.
    /// </summary>
    [Theory]
    [InlineData("", "the file is empty")]
    [InlineData("product,version,status,label,name,ingredients\nalmonds,1,current,house,Roasted Almonds,\"Almonds, sea", "the file ends inside a quoted field")]
    [InlineData("product,version,status,label,name,ingredients\nalmonds,1,current,house\n", "record 2 has 4 fields, the header has 6")]
    [InlineData("product,status,name,name\nalmonds,current,A,B\n", "column \"name\" appears more than once")]
    [InlineData("id,status,name\nalmonds,current,Roasted Almonds\n", "there is no column \"product\", which names each row's product")]
    [InlineData("product,name\nalmonds,Roasted Almonds\n", "there is no column \"status\", which says which rows are current")]
    public void AReadThatIsNotAWholeTableDoesNotReplaceAWholeCopy(string broken, string fault)
    {
        using TempFolder dir = Fixture.Temp();
        (FactsTableSource source, string table, _) = Source(dir);
        var clock = new TestClock(T0);
        var store = new FactsCopyStore(Path.Combine(dir.Path, "copy"));
        var offline = new OfflineFactsSource(source, store, new OfflineSpec(), clock);
        Assert.Empty(offline.Load().Copy.Faults!);

        File.WriteAllText(table, broken);
        clock.Now = T0.AddHours(2);
        FactsLoad load = offline.Load();

        Assert.Equal(T0, load.CopyConfirmed); // the copy's, which a read not taken does not confirm
        Assert.Contains(fault, Assert.Single(load.NotTaken!), StringComparison.Ordinal);
        Assert.Equal($"facts: {table} was read but not taken, since it is not a whole table; printing from this station's copy, last confirmed current 2 h ago", load.Problems[0]);
        Assert.Contains(fault, load.Problems[1], StringComparison.Ordinal);
        Assert.Equal("Almonds, sea salt.", load.Copy.Find("100001", null).Columns["ingredients"]);
        Assert.Single(Directory.GetFiles(store.Folder, "facts-*.json"));
        Assert.Equal(T0, store.LoadCurrent().State.Confirmed);
    }

    [Fact]
    public void AReadNotTakenAgesTheCopyUntilTheLimitHoldsEveryLabel()
    {
        using TempFolder dir = Fixture.Temp();
        (FactsTableSource source, string table, _) = Source(dir);
        var clock = new TestClock(T0);
        var offline = new OfflineFactsSource(source, new FactsCopyStore(Path.Combine(dir.Path, "copy")), new OfflineSpec(), clock);
        offline.Load();
        File.WriteAllText(table, string.Empty);

        clock.Now = T0.AddHours(25);
        Assert.Contains(offline.Load().Problems, p => p.Contains("older than this setup's 24 h warning", StringComparison.Ordinal));
        clock.Now = T0.AddDays(8);
        Assert.Contains("more than the 7 days this setup allows", offline.Load().Hold, StringComparison.Ordinal);
    }

    /// <summary>With no whole copy to fall back on, the newest read is all there is, and it is taken, faults and all.</summary>
    [Fact]
    public void WithNoWholeCopyTheNewestReadIsTaken()
    {
        using TempFolder dir = Fixture.Temp();
        (FactsTableSource source, string table, _) = Source(dir);
        string whole = File.ReadAllText(table).TrimEnd() + "\n";
        var offline = new OfflineFactsSource(source, new FactsCopyStore(Path.Combine(dir.Path, "copy")), new OfflineSpec(), new TestClock(T0));

        File.WriteAllText(table, whole + "walnuts,1,current\n");
        FactsLoad first = offline.Load();
        Assert.Null(first.CopyConfirmed);
        Assert.Null(first.NotTaken);
        Assert.Contains(first.Problems, p => p.EndsWith("has 3 fields, the header has 10", StringComparison.Ordinal));

        File.WriteAllText(table, whole + "walnuts,1\n");
        FactsLoad second = offline.Load();
        Assert.Null(second.NotTaken);
        Assert.Contains(second.Problems, p => p.EndsWith("has 2 fields, the header has 10", StringComparison.Ordinal));

        File.WriteAllText(table, whole);
        Assert.Empty(offline.Load().Copy.Faults!);
        File.WriteAllText(table, whole + "walnuts,1\n");
        Assert.NotNull(offline.Load().NotTaken);
    }

    /// <summary>A copy kept before Gumption checked says nothing of its faults, so it is not known to be whole, and a read replaces it as before.</summary>
    [Fact]
    public void ACopyKeptBeforeTheChecksDoesNotHoldBackARead()
    {
        using TempFolder dir = Fixture.Temp();
        (FactsTableSource source, string table, _) = Source(dir);
        var store = new FactsCopyStore(Path.Combine(dir.Path, "copy"));
        FactsCopy read = source.Read();
        store.Save(new FactsCopy { Source = read.Source, ItemKeyColumn = read.ItemKeyColumn, Products = read.Products, Map = read.Map, Problems = read.Problems }, T0);
        Assert.DoesNotContain("\"faults\"", File.ReadAllText(Directory.GetFiles(store.Folder, "facts-*.json").Single()), StringComparison.Ordinal);
        Assert.Null(store.LoadCurrent().Copy.Faults);

        File.WriteAllText(table, string.Empty);
        FactsLoad load = new OfflineFactsSource(source, store, new OfflineSpec(), new TestClock(T0.AddHours(1))).Load();

        Assert.Null(load.NotTaken);
        Assert.Null(load.CopyConfirmed);
        Assert.Equal([$"{table}: the file is empty"], load.Copy.Faults);
    }

    /// <summary>A column the read needs, missing, used to read as no rows and say nothing.</summary>
    [Fact]
    public void AMissingColumnIsAFaultNotAnEmptyTable()
    {
        using TempFolder dir = Fixture.Temp();
        (FactsTableSource _, string table, string keys) = Source(dir);
        var spec = new FactsSpec { Table = table, Keys = keys, Site = "north", Include = new(StringComparer.OrdinalIgnoreCase) { ["grade"] = "^A$" } };
        File.WriteAllText(keys, "site,code,item\nnorth,100001,almonds\n");

        FactsCopy copy = new FactsTableSource(spec, table, keys).Read();

        Assert.Equal(
            [$"{table}: there is no column \"grade\", which the include filter names", $"{keys}: there is no column \"product\", which every keys file has"],
            copy.Faults);
        Assert.Equal(copy.Faults, copy.Problems);
    }

    [Fact]
    public void TextNotInTheTablesEncodingIsAFault()
    {
        using TempFolder dir = Fixture.Temp();
        (FactsTableSource source, string table, _) = Source(dir);
        File.WriteAllBytes(table, [.. File.ReadAllBytes(table), .. "almonds,3,draft,house,Caf"u8, 0xE9, .. ",,,,,\n"u8]);

        FactsCopy copy = source.Read();

        Assert.Contains("bytes that are not utf-8 text", Assert.Single(copy.Faults!), StringComparison.Ordinal);
    }

    /// <summary>
    /// What concerns one product -- several current rows, a code mapped twice -- is reported
    /// against it, and is no reason to keep every other product's correction from the counter.
    /// </summary>
    [Fact]
    public void WhatConcernsOneProductIsNotAFault()
    {
        using TempFolder dir = Fixture.Temp();
        (FactsTableSource source, string table, string keys) = Source(dir);
        var offline = new OfflineFactsSource(source, new FactsCopyStore(Path.Combine(dir.Path, "copy")), new OfflineSpec(), new TestClock(T0));
        offline.Load();
        File.AppendAllText(keys, "north,100001,cashews\n");
        File.WriteAllText(table, File.ReadAllText(table).TrimEnd() + "\nalmonds,2,current,house,Salted Almonds,\"Almonds, salt.\",Contains: Tree Nuts (Almonds).,,made-up test data,\n");

        FactsLoad load = offline.Load();

        Assert.Null(load.NotTaken);
        Assert.Empty(load.Copy.Faults!);
        Assert.Contains(load.Problems, p => p.EndsWith("north code 100001 is mapped more than once; the first is used", StringComparison.Ordinal));
        Assert.Contains("the facts table has 2 current rows for almonds; the first is used", load.Copy.Find("100001", null).Notes);
    }

    /// <summary>A copy is of the table it was read from: a station pointed at another table that cannot be read does not print the first one's facts.</summary>
    [Fact]
    public void ACopyOfAnotherFactsTableIsNotUsed()
    {
        using TempFolder dir = Fixture.Temp();
        (FactsTableSource source, string table, string keys) = Source(dir);
        var store = new FactsCopyStore(Path.Combine(dir.Path, "copy"));
        new OfflineFactsSource(source, store, new OfflineSpec(), new TestClock(T0)).Load();

        string other = Path.Combine(dir.Path, "source", "other.csv");
        var elsewhere = new OfflineFactsSource(new FactsTableSource(new FactsSpec { Table = other, Keys = keys, Site = "north" }, other, keys), store, new OfflineSpec(), new TestClock(T0));

        IOException ex = Assert.Throws<IOException>(elsewhere.Load);
        Assert.EndsWith($"; and this station's offline copy is of {table}, not of {other}", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>The fixture's facts table and keys file, copied so a test can break them, read for the north store.</summary>
    private static (FactsTableSource Source, string Table, string Keys) Source(TempFolder dir)
    {
        string folder = Path.Combine(dir.Path, "source");
        Directory.CreateDirectory(folder);
        string table = Path.Combine(folder, "products.csv");
        string keys = Path.Combine(folder, "keys.csv");
        File.Copy(Path.Combine(Fixture.Folder, "facts", "products.csv"), table);
        File.Copy(Path.Combine(Fixture.Folder, "facts", "keys.csv"), keys);
        return (new FactsTableSource(new FactsSpec { Table = table, Keys = keys, Site = "north" }, table, keys), table, keys);
    }

    private static (LabelConfig Config, StationProfile Station) Station(string id)
    {
        LabelConfig config = Fixture.Load();
        return (config, config.FindStation(id)!);
    }

    /// <summary>A facts source that can be taken down, as a share or a service goes away.</summary>
    private sealed class Switchable(IFactsSource source) : IFactsSource
    {
        public bool Down { get; set; }

        public string Source => source?.Source ?? "nowhere";

        public FactsLoad Load() => Down ? throw new IOException("the share is not there") : source.Load();
    }
}
