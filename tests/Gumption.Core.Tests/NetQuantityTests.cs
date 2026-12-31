using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The net quantity statement: its form is the design's, named in its token; its law is
/// Gumption's, 21 CFR 101.7(a), (j), (k), (m) and (n), read in the eCFR (current to
/// 2026-11-05) on 2026-11-09, and 101.7(d) on 2026-12-18.
/// </summary>
public sealed class NetQuantityTests
{
    private static NetQuantityForm Form(string options)
    {
        NetQuantityForm? form = NetQuantityForm.Parse(options, out string? error);
        Assert.Null(error);
        return form!;
    }

    private static string Compose(decimal ounces, string options)
    {
        NetQuantity.Result r = NetQuantity.FixedWeight(ounces, Form(options));
        Assert.Null(r.Problem);
        return r.Text!;
    }

    [Fact]
    public void AWeightTooLargeToWorkOutIsRefusedNotThrown()
    {
        // A fixedWeight comes from a list or the item values as it is written there. Its
        // grams are worked out from it, and past what a decimal holds that threw.
        NetQuantity.Result r = NetQuantity.FixedWeight(9_999_999_999_999_999_999_999_999_999m, Form("upper lb-oz grams"));

        Assert.Null(r.Text);
        Assert.Contains("too large to work out in pounds and grams", r.Problem, StringComparison.Ordinal);
    }

    [Theory]
    // 101.7(m)(1): "Net Wt. 24 oz (1 lb 8 oz)," "Net Wt. 24 oz (1 1/2 lb)," or "Net Wt. 24 oz (1.5 lb)".
    [InlineData(24, "upper lb-oz", "NET WT 24 OZ (1 LB 8 OZ)")]
    [InlineData(24, "upper lb-fraction", "NET WT 24 OZ (1 1/2 LB)")]
    [InlineData(24, "upper lb-decimal", "NET WT 24 OZ (1.5 LB)")]
    // 101.7(m)(2): three-fourths pound "shall be expressed as 'Net Wt. 12 oz'".
    [InlineData(12, "upper lb-oz", "NET WT 12 OZ")]
    [InlineData(12, "upper", "NET WT 12 OZ")] // under a pound, no pounds form is needed
    // 1 3/4 lb, in each of the three forms.
    [InlineData(28, "upper lb-oz", "NET WT 28 OZ (1 LB 12 OZ)")]
    [InlineData(28, "upper lb-fraction", "NET WT 28 OZ (1 3/4 LB)")]
    [InlineData(28, "upper lb-decimal", "NET WT 28 OZ (1.75 LB)")]
    // From exactly 1 lb, "1 pound ... or more".
    [InlineData(16, "upper lb-oz", "NET WT 16 OZ (1 LB)")]
    [InlineData(15.99, "upper", "NET WT 15.99 OZ")]
    // A remainder that is not a whole ounce. 101.7(d): fractions to thirty-seconds,
    // decimals to two places.
    [InlineData(17, "upper lb-fraction", "NET WT 17 OZ (1 1/16 LB)")]
    [InlineData(17.5, "upper lb-fraction", "NET WT 17.5 OZ (1 3/32 LB)")]
    [InlineData(17.5, "upper lb-oz", "NET WT 17.5 OZ (1 LB 1.5 OZ)")]
    [InlineData(20, "upper lb-decimal", "NET WT 20 OZ (1.25 LB)")]
    [InlineData(16.16, "upper lb-decimal", "NET WT 16.16 OZ (1.01 LB)")]
    [InlineData(4.65, "upper", "NET WT 4.65 OZ")]
    // 101.7(k): from 4 lb, in pounds only.
    [InlineData(64, "upper lb-oz", "NET WT 4 LB")]
    [InlineData(72, "upper lb-oz", "NET WT 4 LB 8 OZ")]
    [InlineData(72, "upper lb-fraction", "NET WT 4 1/2 LB")]
    [InlineData(72, "upper lb-decimal", "NET WT 4.5 LB")]
    // The letters, with 101.7(n)'s abbreviations.
    [InlineData(28, "mixed lb-oz", "Net Wt 28 oz (1 lb 12 oz)")]
    // 101.7(p): grams may follow, rounded down.
    [InlineData(7, "upper grams", "NET WT 7 OZ (198 g)")]                  // 198.45 g
    [InlineData(28, "upper lb-oz grams", "NET WT 28 OZ (1 LB 12 OZ) 793 g")] // 793.79 g
    [InlineData(72, "upper lb-oz grams", "NET WT 4 LB 8 OZ (2041 g)")]      // 2041.17 g
    // Order and commas do not matter.
    [InlineData(28, "grams, lb-oz, upper", "NET WT 28 OZ (1 LB 12 OZ) 793 g")]
    public void TheDesignsFormHeldTo101_7(double ounces, string options, string expected)
    {
        Assert.Equal(expected, Compose((decimal)ounces, options));
    }

    [Fact]
    public void NothingIsAssumedATokenThatDoesNotSayIsRefusedNamingTheOptions()
    {
        // No letters: every statement.
        NetQuantity.Result bare = NetQuantity.FixedWeight(7, Form(string.Empty));
        Assert.Null(bare.Text);
        Assert.Contains("upper or mixed", bare.Problem, StringComparison.Ordinal);

        // No pounds form: only from 1 lb.
        Assert.Equal("NET WT 15 OZ", NetQuantity.FixedWeight(15, Form("upper")).Text);
        NetQuantity.Result heavy = NetQuantity.FixedWeight(28, Form("upper"));
        Assert.Null(heavy.Text);
        Assert.Contains("does not say how", heavy.Problem, StringComparison.Ordinal);
        Assert.Contains("lb-oz (\"1 LB 12 OZ\")", heavy.Problem, StringComparison.Ordinal);
        Assert.Contains("lb-fraction (\"1 3/4 LB\")", heavy.Problem, StringComparison.Ordinal);
        Assert.Contains("lb-decimal (\"1.75 LB\")", heavy.Problem, StringComparison.Ordinal);

        // Grams are printed only when the token asks.
        Assert.DoesNotContain(" g", NetQuantity.FixedWeight(7, Form("upper")).Text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("upper lb-kg", "\"lb-kg\" is not an option")]
    [InlineData("upper mixed", "letters twice")]
    [InlineData("upper lb-oz lb-decimal", "pounds form twice")]
    public void ATokenGumptionCannotReadIsAnError(string options, string message)
    {
        Assert.Null(NetQuantityForm.Parse(options, out string? error));
        Assert.Contains(message, error, StringComparison.Ordinal);
    }

    [Theory]
    // 101.7(d): "a decimal fraction shall not be carried out to more than two places".
    // 17 oz is 1.0625 lb, 30 oz 1.875 lb; 16.16 oz is 1.01 lb, so it may be a decimal.
    [InlineData(17, "upper lb-decimal", "1.0625 lb, more decimal places than the 2", "lb-oz or lb-fraction")]
    [InlineData(30, "upper lb-decimal", "1.875 lb, more decimal places than the 2", "lb-oz or lb-fraction")]
    // 101.7(d): a common fraction "in terms of halves, quarters, eighths, sixteenths, or
    // thirty-seconds". 16.25 oz is 1 1/64 lb and 1.015625 lb, so only lb-oz states it.
    [InlineData(16.25, "upper lb-fraction", "not a fraction of a pound in halves", "needs lb-oz")]
    [InlineData(17.3, "upper lb-fraction", "not a fraction of a pound in halves", "needs lb-oz")]
    [InlineData(16.16, "upper lb-fraction", "not a fraction of a pound in halves", "lb-oz or lb-decimal")]
    public void APoundsFormThe101_7dDoesNotAllowForThisWeightIsRefusedNamingOnesItDoes(double ounces, string options, string why, string instead)
    {
        NetQuantity.Result r = NetQuantity.FixedWeight((decimal)ounces, Form(options));
        Assert.Null(r.Text);
        Assert.Contains(why, r.Problem, StringComparison.Ordinal);
        Assert.Contains("21 CFR 101.7(d)", r.Problem, StringComparison.Ordinal);
        Assert.EndsWith(instead, r.Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("upper")]
    [InlineData("upper lb-oz grams")]
    public void AWeightInMoreThanTwoDecimalPlacesIsRefusedNotRounded(string options)
    {
        // 4.656 oz would round up to 4.66, overstating the contents, or down to 4.65; which
        // is the labeler's, so the weight is refused as given.
        NetQuantity.Result r = NetQuantity.FixedWeight(4.656m, Form(options));
        Assert.Null(r.Text);
        Assert.Equal("a net weight of 4.656 oz is in more decimal places than the 2 that 21 CFR 101.7(d) allows: give its fixedWeight in 2 places at most", r.Problem);
        Assert.Equal(r.Problem, NetQuantity.FixedWeight(20.125m, Form(options)).Problem?.Replace("20.125", "4.656", StringComparison.Ordinal));

        // Trailing zeros are not places.
        Assert.Equal("NET WT 4.65 OZ", NetQuantity.FixedWeight(4.6500m, Form("upper")).Text);
    }

    [Fact]
    public void TheConfigurationChecksEachDesignsTokens()
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec standard = config.FindTemplate("standard")!;

        standard.WeightFormats["FW"] = "{netQuantity:upper lb-kg}";
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Where == "templates[standard].weightFormats[FW]");

        standard.WeightFormats["FW"] = "{netQuantity}";
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Warning && i.Where == "templates[standard].weightFormats[FW]");

        standard.WeightFormats["FW"] = "{netQuantity:upper lb-oz grams}";
        Assert.DoesNotContain(ConfigLoader.Validate(config), i => i.Where.StartsWith("templates[standard].weightFormats", StringComparison.Ordinal));
    }

    [Fact]
    public void TheFixtureDesignPrintsItsOwnForm()
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        Product almonds = ProductLoader.Load(config, north).Products.Single(p => p.Code == "100001");
        var context = new FieldContext(almonds, north, config.FindTemplate("standard")!, DateTime.Today);

        Assert.Equal("NET WT 7 OZ (198 g)", FieldFormatter.Expand("{weight}", context));
        Assert.Equal("Net Wt 7 oz", FieldFormatter.Expand("{netQuantity:mixed}", context));
    }

    [Fact]
    public void AnOuncesOnlyWeightLineIsRefusedFromOnePound()
    {
        // A design written before {netQuantity}: right under a pound, short from one.
        (LabelConfig config, StationProfile station, TemplateSpec design) = WithWeightFormat("NET WT {fixedWeight:0.##} OZ ({fixedWeightGrams} g)");
        var renderer = new LabelRenderer(config);

        LabelRender light = renderer.Render(station, design, Bag(12), DateTime.Today, rasterize: false);
        LabelRender heavy = renderer.Render(station, design, Bag(28), DateTime.Today, rasterize: false);

        Assert.True(light.Printable, string.Join("; ", light.Problems.Select(p => p.Detail)));
        Assert.False(heavy.Printable);
        ZoneOutcome refused = Assert.Single(heavy.Problems);
        Assert.Equal(ZoneStatus.Refused, refused.Status);
        Assert.Contains("must also be stated in pounds", refused.Detail, StringComparison.Ordinal);
        Assert.Contains("101.7(j)(1)", refused.Detail, StringComparison.Ordinal);

        // Under a pound, a weight in three places: the line's 0.## would print 4.66.
        LabelRender places = renderer.Render(station, design, Bag(4.656m), DateTime.Today, rasterize: false);
        Assert.False(places.Printable);
        Assert.Contains("101.7(d)", Assert.Single(places.Problems).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ATokenWithoutAPoundsFormRefusesOnlyFromOnePound()
    {
        (LabelConfig config, StationProfile station, TemplateSpec design) = WithWeightFormat("{netQuantity:upper grams}");
        var renderer = new LabelRenderer(config);

        Assert.True(renderer.Render(station, design, Bag(7), DateTime.Today, rasterize: false).Printable);
        LabelRender heavy = renderer.Render(station, design, Bag(28), DateTime.Today, rasterize: false);
        Assert.False(heavy.Printable);
        Assert.Contains("does not say how", Assert.Single(heavy.Problems).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheComposedStatementPrintsFromOnePound()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = config.FindTemplate("standard")!;

        LabelRender render = new LabelRenderer(config).Render(station, design, Bag(28), DateTime.Today, rasterize: false);

        Assert.True(render.Printable, string.Join("; ", render.Problems.Select(p => p.Detail)));
        Assert.Contains(render.Zones, z => z.Text == Kept("NET_WT 28_OZ (1_LB 12_OZ) 793_g"));
    }

    /// <summary>
    /// On the label, each amount is kept with its unit, and the term's words with each
    /// other, by a no-break space: written _ here. The statement as composed, and so as the
    /// preflight's messages quote it, keeps ordinary spaces.
    /// </summary>
    [Theory]
    [InlineData(15.99, "upper grams", "NET_WT 15.99_OZ (453_g)")]
    [InlineData(28, "upper lb-oz grams", "NET_WT 28_OZ (1_LB 12_OZ) 793_g")]
    [InlineData(24, "upper lb-fraction", "NET_WT 24_OZ (1_1/2_LB)")]
    [InlineData(24, "upper lb-decimal", "NET_WT 24_OZ (1.5_LB)")]
    [InlineData(72, "upper lb-oz", "NET_WT 4_LB 8_OZ")]
    [InlineData(28, "mixed lb-oz", "Net_Wt 28_oz (1_lb 12_oz)")]
    public void APrintedStatementKeepsEachAmountWithItsUnit(double ounces, string options, string expected)
    {
        string composed = Compose((decimal)ounces, options);
        Assert.DoesNotContain(NetQuantity.NoBreakSpace, composed);
        Assert.Equal(Kept(expected), NetQuantity.Printed(composed, Form(options)));
    }

    /// <summary>
    /// The assumption the no-break space rests on: WPF's line breaking, which measures a
    /// label's text and draws it, does not end a line at one. In a line just wide enough
    /// for "NET WT 15.99 OZ (453", the statement as composed breaks after "(453", and as
    /// printed before "(453 g)", so its widest line is "NET WT 15.99 OZ".
    /// </summary>
    [Fact]
    public void APrintedStatementWrapsBetweenItsPartsNotInsideOne()
    {
        string composed = Compose(15.99m, "upper grams");
        string printed = NetQuantity.Printed(composed, Form("upper grams"));
        Assert.Equal("NET WT 15.99 OZ (453 g)", composed);
        System.Windows.Media.Typeface face = WindowsFaces.Arial.Typeface;
        double line = Lay("NET WT 15.99 OZ (453", face, null).Width + 1;
        double single = Lay("NET WT 15.99 OZ", face, null).Width;

        System.Windows.Media.FormattedText asComposed = Lay(composed, face, line);
        System.Windows.Media.FormattedText asPrinted = Lay(printed, face, line);

        Assert.Equal(asComposed.Height, asPrinted.Height, 3);       // two lines each
        Assert.True(asComposed.Height > Lay(composed, face, null).Height * 1.5, "the statement as composed does not wrap in this line");
        // Widest lines, within a DIU: a line's kerning at its end differs from the text alone.
        Assert.InRange(asComposed.Width, line - 2, line);           // "NET WT 15.99 OZ (453"
        Assert.InRange(asPrinted.Width, single - 1, single + 1);    // "NET WT 15.99 OZ"
    }

    private static string Kept(string written) => written.Replace('_', NetQuantity.NoBreakSpace);

    private static System.Windows.Media.FormattedText Lay(string text, System.Windows.Media.Typeface face, double? width)
    {
        var formatted = new System.Windows.Media.FormattedText(
            text,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Windows.FlowDirection.LeftToRight,
            face,
            20,
            System.Windows.Media.Brushes.Black,
            1.0);
        if (width is { } w)
        {
            formatted.MaxTextWidth = w;
        }

        return formatted;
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

        Assert.Contains(Preflight.NoNetQuantity, row.Findings);
        Assert.DoesNotContain(Preflight.NoNetQuantity, Preflight.Run(config, station, [Bag(7)], config.FindTemplate("standard")).Single().Findings);
    }

    [Fact]
    public void ADesignThatPrintsNoWeightForAProductWithOneIsReported()
    {
        (LabelConfig config, StationProfile station, TemplateSpec design) = WithWeightFormat(null);

        PreflightRow row = Preflight.Run(config, station, [Bag(7)], design).Single();

        Assert.Contains(Preflight.DesignPrintsNoNetQuantity, row.Findings);
    }

    [Theory]
    [InlineData(null, null, true)]
    [InlineData("0.125in", null, false)]
    [InlineData(null, "0.125in", false)]
    public void ANetQuantityWithNothingToSayHowTallItIsIsListed(string? perProduct, string? zoneMinimum, bool listed)
    {
        // 101.7(i): the net quantity's minimum grows with the principal display panel's
        // area, and 1/16" is enough only up to 5 sq in. Where neither the design nor the
        // product says a height or a package's front, that is said, not assumed small.
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = config.FindTemplate("standard")!;
        ZoneSpec weight = design.Zones.Single(z => z.Id == "weight");
        weight.MinLetterHeightField = "netQuantityMinHeight";
        weight.MinLetterHeight = zoneMinimum is null ? null : Length.Parse(zoneMinimum);
        var fields = new Dictionary<string, string>(Bag(7).Fields, StringComparer.OrdinalIgnoreCase);
        if (perProduct is not null)
        {
            fields["netQuantityMinHeight"] = perProduct;
        }

        PreflightRow row = Preflight.Run(config, station, [Product.FromFields("900001", fields)], design).Single();

        string? finding = row.Findings.SingleOrDefault(f => f.StartsWith("weight: the size of the package's front is not given", StringComparison.Ordinal));
        Assert.Equal(listed, finding is not null);
        if (listed)
        {
            Assert.Equal(PreflightStatus.Review, row.Status);
            Assert.Contains("held only to the 1/16\" floor", finding, StringComparison.Ordinal);
            Assert.Contains("(21 CFR 101.7(i))", finding, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AnotherElementsMinimumLeftToAProductWithoutOneIsListed()
    {
        // The package's front is the net quantity's, so an element that states none asks for
        // the field it names, and not for a front, which would do nothing for it.
        LabelConfig config = Fixture.Load();
        TemplateSpec design = config.FindTemplate("standard")!;
        design.PackageFront = PackageFront.TryParse("2in x 2in", out PackageFront? front, out _) ? front : null;
        design.Zones.Single(z => z.Id == "ingredients").MinLetterHeightField = "ingredientsMinHeight";

        string finding = Assert.Single(Preflight.Run(config, config.FindStation("north")!, [Bag(7)], design).Single().Findings);

        Assert.StartsWith("ingredients: no minimum letter height for this product (ingredientsMinHeight is empty)", finding, StringComparison.Ordinal);
        Assert.EndsWith("give the product its ingredientsMinHeight, or the element a minLetterHeight", finding, StringComparison.Ordinal);
    }

    [Fact]
    public void AFrontIsNotAskedOfALineThatDoesNotPrint()
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec design = config.FindTemplate("standard")!;
        Product unweighed = Product.FromFields("900002", new Dictionary<string, string> { ["name"] = "Unweighed", ["price"] = "1.00", ["uom"] = "FW" });

        PreflightRow row = Preflight.Run(config, config.FindStation("north")!, [unweighed], design).Single();

        Assert.Contains(Preflight.NoNetQuantity, row.Findings);
        Assert.DoesNotContain(row.Findings, f => f.Contains("package's front", StringComparison.Ordinal));
    }

    [Fact]
    public void TheStarterAsksForTheFrontOfTheSitesPackages()
    {
        // The starter cannot know a site's packages, so its design leaves their front for the
        // site to measure, and its preflight says so for every weighed product.
        (LabelConfig config, StationProfile station) = Repo.LoadStarter();
        IReadOnlyList<Product> products = ProductLoader.Load(config, station).Products;
        Assert.NotEmpty(products);

        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, station, products);

        Assert.All(rows.Where(r => NetQuantity.TryOunces(r.Product, out _)), r =>
            Assert.Contains(r.Findings, f => f.StartsWith("weight: the size of the package's front is not given", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("4in x 6in", 1.0 / 8)]
    [InlineData("6in x 9in", 3.0 / 16)]
    [InlineData("20in x 20in", 1.0 / 4)]
    public void TheStartersWeightLineFitsTheFrontsA4x6LabelGoesOn(string front, double inches)
    {
        // A 4 x 6 label covers 24 sq in, so the panel it is on has more than 5, and its net
        // quantity is at least 1/8"; 3/16" on a panel over 25 sq in, and 1/4" over 100
        // (21 CFR 101.7(i)). Each of the sample's weights prints at each, and so does
        // 15.99 oz, the longest the design's form states, since it names no pounds.
        (LabelConfig config, StationProfile station) = Repo.LoadStarter();
        TemplateSpec design = config.FindTemplate("product-4x6")!;
        List<Product> weighed = [.. ProductLoader.Load(config, station).Products.Where(p => NetQuantity.TryOunces(p, out _))];
        Assert.NotEmpty(weighed);
        weighed.Add(Bag(15.99m));
        Assert.True(PackageFront.TryParse(front, out PackageFront? size, out string? error), error);
        design.PackageFront = size;
        Assert.Equal(inches, LetterMinimum.InchesOn(size!));

        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, station, weighed, design);

        Assert.Equal(weighed.Count, rows.Count);
        Assert.All(rows, r =>
        {
            Assert.DoesNotContain(r.Findings, f => f.StartsWith("weight:", StringComparison.Ordinal));
            Assert.NotEqual(PreflightStatus.Blocked, r.Status);
        });
    }

    [Fact]
    public void TheStartersWeightLineIsInTheBottom30PercentOfItsLabelWithRoomAround()
    {
        // On a panel over 5 sq in, the declaration goes "within the bottom 30 percent of the
        // area of the label panel", separated from what is printed above or below it by at
        // least the height of its lettering, and to either side by twice the width of an N
        // (21 CFR 101.7(f)). Where the label goes on the package is the labeler's; the
        // starter is laid out so that a label used as the panel keeps to it. The line runs
        // the label's width, so nothing is beside it, and nothing is within a quarter inch
        // above it: at 1/4", the most its test above holds it to, a capital is under 1/3",
        // and the line is centred in its box, which leaves the rest.
        (LabelConfig config, _) = Repo.LoadStarter();
        TemplateSpec design = config.FindTemplate("product-4x6")!;
        ZoneSpec weight = design.Zones.Single(z => z.Id == "weight");
        double label = design.Stock.Height.Inches;
        double top = weight.Y.Inches;

        Assert.True(top >= label * 0.7, $"the weight line starts {top:0.00}\" down a {label:0.00}\" label, above its bottom 30%");
        Assert.True(weight.Y.Inches + weight.Height.Inches <= label, "the weight line runs off the label");
        Assert.All(design.Zones.Where(z => z != weight), z =>
            Assert.True(z.Y.Inches + z.Height.Inches <= top - 0.25,
                $"\"{z.Id}\" ends {z.Y.Inches + z.Height.Inches:0.00}\" down, within a quarter inch of the weight line at {top:0.00}\" or beside it"));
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

    /// <summary>The fixture's standard design with another weight line, or none.</summary>
    private static (LabelConfig, StationProfile, TemplateSpec) WithWeightFormat(string? format)
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = DesignStore.Clone(config.FindTemplate("standard")!);
        design.WeightFormats.Clear();
        if (format is not null)
        {
            design.WeightFormats["FW"] = format;
        }

        return (config, station, design);
    }
}
