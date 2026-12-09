using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Gumption.Typography;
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
        // Its regulated line is Franklin Gothic, which comes with Office, not Windows.
        Assert.SkipUnless(FaceSpec.Raw("Franklin Gothic Cond Demi", "fradmcn.ttf").ResolvesAsExpected,
            "Franklin Gothic Demi Cond (fradmcn.ttf) is not installed");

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
}
