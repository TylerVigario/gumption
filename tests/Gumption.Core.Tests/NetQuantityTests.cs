using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The net quantity statement, 21 CFR 101.7(j), (k), (m) and (n), read in the eCFR
/// (current to 2026-11-05) on 2026-11-09.
/// </summary>
public sealed class NetQuantityTests
{
    private static NetQuantitySettings Settings(PoundsStyle pounds = PoundsStyle.Ounces, bool metric = false, NetQuantityLetters letters = NetQuantityLetters.Upper) =>
        new() { Pounds = pounds, Metric = metric, Letters = letters };

    private static string Compose(decimal ounces, NetQuantitySettings settings)
    {
        NetQuantity.Result r = NetQuantity.FixedWeight(ounces, settings);
        Assert.Null(r.Problem);
        return r.Text!;
    }

    [Theory]
    // 101.7(m)(1): "Net Wt. 24 oz (1 lb 8 oz)," "Net Wt. 24 oz (1 1/2 lb)," or "Net Wt. 24 oz (1.5 lb)".
    [InlineData(24, PoundsStyle.Ounces, "NET WT 24 OZ (1 LB 8 OZ)")]
    [InlineData(24, PoundsStyle.Fraction, "NET WT 24 OZ (1 1/2 LB)")]
    [InlineData(24, PoundsStyle.Decimal, "NET WT 24 OZ (1.5 LB)")]
    // 101.7(m)(2): three-fourths pound "shall be expressed as 'Net Wt. 12 oz'".
    [InlineData(12, PoundsStyle.Ounces, "NET WT 12 OZ")]
    [InlineData(12, PoundsStyle.Decimal, "NET WT 12 OZ")]
    // 1 3/4 lb, in each of the three forms.
    [InlineData(28, PoundsStyle.Ounces, "NET WT 28 OZ (1 LB 12 OZ)")]
    [InlineData(28, PoundsStyle.Fraction, "NET WT 28 OZ (1 3/4 LB)")]
    [InlineData(28, PoundsStyle.Decimal, "NET WT 28 OZ (1.75 LB)")]
    // From exactly 1 lb, "1 pound ... or more".
    [InlineData(16, PoundsStyle.Ounces, "NET WT 16 OZ (1 LB)")]
    [InlineData(15.99, PoundsStyle.Ounces, "NET WT 15.99 OZ")]
    // A remainder that is not a whole ounce, and a decimal never rounded.
    [InlineData(17, PoundsStyle.Decimal, "NET WT 17 OZ (1.0625 LB)")]
    [InlineData(17, PoundsStyle.Fraction, "NET WT 17 OZ (1 1/16 LB)")]
    [InlineData(17.5, PoundsStyle.Ounces, "NET WT 17.5 OZ (1 LB 1.5 OZ)")]
    // 101.7(k): from 4 lb, in pounds only.
    [InlineData(64, PoundsStyle.Ounces, "NET WT 4 LB")]
    [InlineData(72, PoundsStyle.Ounces, "NET WT 4 LB 8 OZ")]
    [InlineData(72, PoundsStyle.Fraction, "NET WT 4 1/2 LB")]
    [InlineData(72, PoundsStyle.Decimal, "NET WT 4.5 LB")]
    public void TheStatementFollows101_7(double ounces, PoundsStyle style, string expected)
    {
        Assert.Equal(expected, Compose((decimal)ounces, Settings(style)));
    }

    [Theory]
    [InlineData(7, "NET WT 7 OZ (198 g)")]                  // 198.45 g, rounded down
    [InlineData(28, "NET WT 28 OZ (1 LB 12 OZ) 793 g")]     // 793.79 g
    [InlineData(72, "NET WT 4 LB 8 OZ (2041 g)")]           // 2041.17 g
    public void GramsFollowRoundedDown_101_7p(double ounces, string expected)
    {
        Assert.Equal(expected, Compose((decimal)ounces, Settings(metric: true)));
    }

    [Fact]
    public void MixedLettersUseTheAbbreviationsOf101_7n()
    {
        Assert.Equal("Net Wt 28 oz (1 lb 12 oz)", Compose(28, Settings(letters: NetQuantityLetters.Mixed)));
    }

    [Fact]
    public void AWeightThatIsNoCommonFractionOfAPoundSaysSo()
    {
        NetQuantity.Result r = NetQuantity.FixedWeight(17.3m, Settings(PoundsStyle.Fraction));
        Assert.Null(r.Text);
        Assert.Contains("not a common fraction", r.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void GumptionMakesNoneOfTheSitesChoices()
    {
        // Where the law leaves a choice, no default: a statement that needs one the
        // configuration has not made is refused, naming the options.
        var none = new NetQuantitySettings();
        Assert.Null(none.Pounds);
        Assert.Null(none.Metric);
        Assert.Null(none.Letters);

        NetQuantity.Result unworded = NetQuantity.FixedWeight(7, none);
        Assert.Null(unworded.Text);
        Assert.Contains("netQuantity.metric", unworded.Problem, StringComparison.Ordinal);
        Assert.Contains("netQuantity.letters", unworded.Problem, StringComparison.Ordinal);

        // Pounds are only needed from 1 lb.
        var noPounds = new NetQuantitySettings { Metric = false, Letters = NetQuantityLetters.Upper };
        Assert.Equal("NET WT 15 OZ", NetQuantity.FixedWeight(15, noPounds).Text);
        NetQuantity.Result heavy = NetQuantity.FixedWeight(28, noPounds);
        Assert.Null(heavy.Text);
        Assert.Contains("has not chosen how", heavy.Problem, StringComparison.Ordinal);
        Assert.Contains("1 LB 12 OZ", heavy.Problem, StringComparison.Ordinal);
        Assert.Contains("1 3/4 LB", heavy.Problem, StringComparison.Ordinal);
        Assert.Contains("1.75 LB", heavy.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnchosenPoundsFormRefusesTheLabelAndTheConfigurationSaysSo()
    {
        LabelConfig config = Fixture.Load();
        config.NetQuantity = new NetQuantitySettings { Metric = true, Letters = NetQuantityLetters.Upper };
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = config.FindTemplate("standard")!;
        var renderer = new LabelRenderer(config);

        Assert.True(renderer.Render(station, design, Bag(7), DateTime.Today, rasterize: false).Printable);
        LabelRender heavy = renderer.Render(station, design, Bag(28), DateTime.Today, rasterize: false);
        Assert.False(heavy.Printable);
        Assert.Contains("has not chosen how", Assert.Single(heavy.Problems).Detail, StringComparison.Ordinal);
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Warning && i.Where == "netQuantity.pounds");
    }

    [Fact]
    public void TheStarterAndFixtureDesignsPrintTheComposedStatement()
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        Product almonds = ProductLoader.Load(config, north).Products.Single(p => p.Code == "100001");
        var context = new FieldContext(almonds, north, config.FindTemplate("standard")!, DateTime.Today, config.NetQuantity);

        Assert.Equal("NET WT 7 OZ (198 g)", FieldFormatter.Expand("{weight}", context));
        Assert.Equal("NET WT 7 OZ (198 g)", FieldFormatter.Expand("{netQuantity}", context));
    }

    [Fact]
    public void AnOuncesOnlyWeightLineIsRefusedFromOnePound()
    {
        // A design written before {netQuantity}: right under a pound, short from one.
        (LabelConfig config, StationProfile station, TemplateSpec design) = OldStyleDesign();
        var renderer = new LabelRenderer(config);

        LabelRender light = renderer.Render(station, design, Bag(12), DateTime.Today, rasterize: false);
        LabelRender heavy = renderer.Render(station, design, Bag(28), DateTime.Today, rasterize: false);

        Assert.True(light.Printable, string.Join("; ", light.Problems.Select(p => p.Detail)));
        Assert.False(heavy.Printable);
        ZoneOutcome refused = Assert.Single(heavy.Problems);
        Assert.Equal(ZoneStatus.Refused, refused.Status);
        Assert.Contains("must also be stated in pounds", refused.Detail, StringComparison.Ordinal);
        Assert.Contains("101.7(j)(1)", refused.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheComposedStatementPrintsFromOnePound()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = config.FindTemplate("standard")!;

        LabelRender render = new LabelRenderer(config).Render(station, design, Bag(28), DateTime.Today, rasterize: false);

        Assert.True(render.Printable, string.Join("; ", render.Problems.Select(p => p.Detail)));
        Assert.Contains(render.Zones, z => z.Text == "NET WT 28 OZ (1 LB 12 OZ) 793 g");
    }

    [Fact]
    public void AProductWithNoWeightIsReportedForReview()
    {
        // 101.7(a): the principal display panel "shall bear a declaration of the net
        // quantity of contents". A weight line with nothing to say hides itself, so the
        // preflight has to say it.
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        Product unweighed = Product.FromFields("900002", new Dictionary<string, string> { ["name"] = "Unweighed", ["price"] = "1.00", ["uom"] = "FW" });

        PreflightRow row = Preflight.Run(config, station, [unweighed, Bag(7)], config.FindTemplate("standard")).First();

        Assert.Contains(Preflight.NoNetWeight, row.Findings);
        Assert.DoesNotContain(Preflight.NoNetWeight, Preflight.Run(config, station, [Bag(7)], config.FindTemplate("standard")).Single().Findings);
    }

    private static Product Bag(decimal ounces) => Product.FromFields("900001", new Dictionary<string, string>
    {
        ["name"] = "Test Bag",
        ["price"] = "9.99",
        ["uom"] = "FW",
        ["fixedWeight"] = ounces.ToString(System.Globalization.CultureInfo.InvariantCulture),
        ["ingredients"] = "Almonds.",
        ["allergens"] = "Contains: Tree Nuts (Almonds).",
    });

    private static (LabelConfig, StationProfile, TemplateSpec) OldStyleDesign()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec standard = config.FindTemplate("standard")!;
        TemplateSpec old = DesignStore.Clone(standard);
        old.WeightFormats["FW"] = "NET WT {fixedWeight:0.##} OZ ({fixedWeightGrams} g)";
        return (config, station, old);
    }
}
