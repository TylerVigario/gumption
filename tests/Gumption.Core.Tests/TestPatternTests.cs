using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

public sealed class TestPatternTests
{
    private static StockSpec Stock(double w, double h) => new()
    {
        Id = $"stock-{w}x{h}",
        Width = Length.FromInches(w),
        Height = Length.FromInches(h),
    };

    [Theory]
    [InlineData(3.0, 5.312, 5)]
    [InlineData(4.0, 6.0, 5)]
    [InlineData(2.0, 1.0, 0)]
    [InlineData(2.25, 1.25, 1)]
    public void TheSideRulerIsNumberedInInchesFromTheTopAndClearOfEverythingElse(double w, double h, int numbers)
    {
        // The side ruler is what shows a print that started on the wrong die-cut part
        // of a label, so it must be there on any stock, and nothing may print over it.
        TemplateSpec pattern = TestPattern.For(Stock(w, h), 305);

        string[] numbered = pattern.Zones.Where(z => z.Id.StartsWith("side-number-", StringComparison.Ordinal))
            .Select(z => z.Text!).ToArray();
        Assert.Equal(Enumerable.Range(1, numbers).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture)), numbered);

        ZoneSpec[] side = pattern.Zones.Where(z => z.Id.StartsWith("side-", StringComparison.Ordinal)).ToArray();
        ZoneSpec[] rest = pattern.Zones.Where(z => !z.Id.StartsWith("side-", StringComparison.Ordinal) && z.Id != "outline").ToArray();
        foreach (ZoneSpec s in side)
        {
            Assert.True(s.X.Inches + s.Width.Inches <= w + 1e-9 && s.Y.Inches + s.Height.Inches <= h + 1e-9, $"{s.Id} is off the stock");
            foreach (ZoneSpec r in rest.Where(r => Overlaps(s, r)))
            {
                Assert.Fail($"{s.Id} overlaps {r.Id}");
            }
        }

        static bool Overlaps(ZoneSpec a, ZoneSpec b) =>
            a.X.Inches < b.X.Inches + b.Width.Inches && b.X.Inches < a.X.Inches + a.Width.Inches &&
            a.Y.Inches < b.Y.Inches + b.Height.Inches && b.Y.Inches < a.Y.Inches + a.Height.Inches;
    }

    [Theory]
    [InlineData(3.0, 5.312, 305)]
    [InlineData(4.0, 6.0, 203)]
    [InlineData(2.0, 1.0, 300)]
    public void ThePatternPrintsWithItsRegulatedLineAtTheFloor(double w, double h, int dpi)
    {
        // Set in Gumption's own Noto Sans (D16), it prints on any computer, Office or not.
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        station.Printer.Dpi = dpi;
        Product product = ProductLoader.Load(config, station).Products[0];

        LabelRender r = new LabelRenderer(config).Render(station, TestPattern.For(Stock(w, h), dpi), product, DateTime.Today);

        Assert.True(r.Printable, string.Join("; ", r.Problems.Select(p => $"{p.ZoneId}: {p.Detail}")));
        foreach (ZoneOutcome z in r.Zones.Where(z => z.Regulated))
        {
            Assert.Equal(ZoneStatus.Drawn, z.Status);
            Assert.Equal(z.Floor!.Value.Value, z.Size!.Value.Value, 6);
        }
    }

    [Theory]
    [InlineData(1.25, 0.4)] // a price tag
    [InlineData(0.4, 1.25)] // the same, fed the other way
    [InlineData(0.75, 0.5)]
    [InlineData(4.0, 0.45)]
    [InlineData(0.6, 3.0)] // narrow and tall
    [InlineData(1.0, 4.0)]
    [InlineData(2.0, 4.0)]
    [InlineData(1.0, 1.0)]
    [InlineData(0.25, 0.25)]
    [InlineData(2.95, 5.0)] // the narrowest given the long regulated line
    [InlineData(1.95, 4.0)] // and the short one
    public void ThePatternPrintsOnAStockOfAnySize(double w, double h)
    {
        // Aligning the printer is what the pattern is for, so it prints on any stock the
        // configuration accepts, with what fits there. Below half an inch either way, its
        // square had a negative size and the render threw.
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        Product product = ProductLoader.Load(config, station).Products[0];
        TemplateSpec pattern = TestPattern.For(Stock(w, h), station.Printer.Dpi);

        LabelRender r = new LabelRenderer(config).Render(station, pattern, product, DateTime.Today);

        Assert.True(r.Printable, string.Join("; ", r.Problems.Select(p => $"{p.ZoneId}: {p.Detail}")));
        Assert.Contains(pattern.Zones, z => z.Id == "outline");
        Assert.All(pattern.Zones, z => Assert.True(z.Width.Inches > 0 && z.Height.Inches > 0, $"{z.Id} is {z.Width.Inches} x {z.Height.Inches} in"));
        Assert.All(pattern.Zones, z => Assert.True(z.X.Inches >= 0 && z.Y.Inches >= 0 && z.X.Inches + z.Width.Inches <= w + 1e-9 && z.Y.Inches + z.Height.Inches <= h + 1e-9, $"{z.Id} is off the stock"));
    }
}
