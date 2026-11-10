using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The station's offline copy of its facts: kept on every read, printed from when the
/// source cannot be read, its age measured from the last confirmation, and every label
/// held once it is older than the site allows.
/// </summary>
public sealed class OfflineCopyTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 9, 8, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("north")]
    [InlineData("south")] // a fallback site, so mapping notes travel in the copy too
    public void ACopyReadBackGivesTheSameProductsAsTheSource(string stationId)
    {
        using Fixture.TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station(stationId);
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var clock = new Clock(T0);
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
        using Fixture.TempFolder dir = Fixture.Temp();
        string table = Path.Combine(Fixture.Folder, "facts", "products.csv");
        var spec = new FactsSpec { Table = table, Expect = new(StringComparer.OrdinalIgnoreCase) { ["label"] = "(?i)^(house)?$" } };
        var facts = new Switchable(new CsvFactsSource(spec, table, null));
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec(), new Clock(T0));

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
        using Fixture.TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station("north");
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var clock = new Clock(T0);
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
        using Fixture.TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station("north");
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var clock = new Clock(T0);
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec(), clock);
        IItemSource items = ProductSources.Items(config, station.Products);
        ProductLoader.Load(station.Products, items, offline);
        facts.Down = true;

        clock.Now = T0.AddHours(25);
        ProductLoadResult warned = ProductLoader.Load(station.Products, items, offline);
        Assert.Contains(warned.Problems, p => p.Contains("older than this site's 24 h warning", StringComparison.Ordinal));
        Assert.All(warned.Products, p => Assert.Empty(p.Holds));

        clock.Now = T0.AddDays(8);
        ProductLoadResult held = ProductLoader.Load(station.Products, items, offline);
        Assert.All(held.Products, p => Assert.Contains("more than the 7 days this site allows", Assert.Single(p.Holds), StringComparison.Ordinal));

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
        using Fixture.TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station("north");
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var clock = new Clock(T0);
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec { RefuseAfterDays = null }, clock);
        offline.Load();
        facts.Down = true;
        clock.Now = T0.AddDays(30);

        Assert.Null(offline.Load().Hold);
    }

    [Fact]
    public void WithNoCopyTheErrorSaysSo()
    {
        using Fixture.TempFolder dir = Fixture.Temp();
        var offline = new OfflineFactsSource(new Switchable(null!) { Down = true }, new FactsCopyStore(dir.Path), new OfflineSpec(), new Clock(T0));

        IOException ex = Assert.Throws<IOException>(offline.Load);
        Assert.Contains("the share is not there", ex.Message, StringComparison.Ordinal);
        Assert.Contains("no offline copy could be used", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAlteredCopyIsNotUsed()
    {
        using Fixture.TempFolder dir = Fixture.Temp();
        (LabelConfig config, StationProfile station) = Station("north");
        var facts = new Switchable(ProductSources.Facts(config, station.Products)!);
        var offline = new OfflineFactsSource(facts, new FactsCopyStore(dir.Path), new OfflineSpec(), new Clock(T0));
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
    [InlineData(0.0, 7.0, "warnAfterHours")]
    [InlineData(24.0, 0.0, "refuseAfterDays")]
    public void OfflineThresholdsMustBePositive(double warn, double refuse, string where)
    {
        LabelConfig config = Fixture.Load();
        config.FindStation("north")!.Products.Offline = new OfflineSpec { WarnAfterHours = warn, RefuseAfterDays = refuse };

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);

        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(where, StringComparison.Ordinal));
    }

    private static (LabelConfig Config, StationProfile Station) Station(string id)
    {
        LabelConfig config = Fixture.Load();
        return (config, config.FindStation(id)!);
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    /// <summary>A facts source that can be taken down, as a share or a service goes away.</summary>
    private sealed class Switchable(IFactsSource source) : IFactsSource
    {
        public bool Down { get; set; }

        public FactsLoad Load() => Down ? throw new IOException("the share is not there") : source.Load();
    }
}
