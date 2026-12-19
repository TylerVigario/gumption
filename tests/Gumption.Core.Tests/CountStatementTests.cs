using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A net quantity stated by count (D19): with a weight, or alone where the labeler judges
/// the count enough, product by product. 21 CFR 101.7(a), (c), (j)(3) and (n), read in the
/// 2025 CFR on 2026-12-17.
/// </summary>
public sealed class CountStatementTests
{
    private static NetQuantityForm Form(string options)
    {
        NetQuantityForm? form = NetQuantityForm.Parse(options, out string? error);
        Assert.Null(error);
        return form!;
    }

    private static Product Pack(string? ounces, string? count, string? countAlone = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["name"] = "Test Chews",
            ["price"] = "4.99",
            ["uom"] = "FW",
            ["ingredients"] = "Sugar.",
            ["allergens"] = "None.",
        };
        if (ounces is not null)
        {
            fields["fixedWeight"] = ounces;
        }

        if (count is not null)
        {
            fields["count"] = count;
        }

        if (countAlone is not null)
        {
            fields["countAlone"] = countAlone;
        }

        return Product.FromFields("900010", fields);
    }

    private static NetQuantity.Result Statement(string? ounces, string? count, string options, string? countAlone = null) =>
        NetQuantity.Statement(Pack(ounces, count, countAlone), Form(options));

    [Theory]
    // 101.7(a): "a combination of numerical count and weight". 101.7 sets no order.
    [InlineData("3", "6", "upper pieces count-first", "6 PIECES, NET WT 3 OZ")]
    [InlineData("3", "6", "upper pieces count-last", "NET WT 3 OZ, 6 PIECES")]
    [InlineData("3", "6", "upper count count-first grams", "6 COUNT, NET WT 3 OZ (85 g)")]
    [InlineData("3", "6", "mixed pieces count-first", "6 pieces, Net Wt 3 oz")]
    [InlineData("3", "1", "upper pieces count-first", "1 PIECE, NET WT 3 OZ")]
    [InlineData("24", "4", "upper lb-oz pieces count-last", "NET WT 24 OZ (1 LB 8 OZ), 4 PIECES")]
    // A design that names no word for a count prints the weight, a whole statement alone.
    [InlineData("3", "6", "upper", "NET WT 3 OZ")]
    // 101.7(c) and (j)(3): a count alone where it is enough, "net contents" optional.
    [InlineData(null, "6", "upper pieces net-contents", "NET CONTENTS 6 PIECES")]
    [InlineData(null, "6", "upper pieces no-net", "6 PIECES")]
    [InlineData(null, "12", "mixed count net-contents", "Net Contents 12 count")]
    [InlineData(null, "1", "upper pieces no-net", "1 PIECE")]
    public void ACountIsStatedInTheDesignsForm(string? ounces, string count, string options, string expected)
    {
        NetQuantity.Result r = Statement(ounces, count, options, countAlone: "yes");

        Assert.Null(r.Problem);
        Assert.Equal(expected, r.Text);
    }

    /// <summary>
    /// As printed, a count keeps its word, and "net contents" its words, by a no-break
    /// space, written _ here (<see cref="NetQuantity.Printed"/>).
    /// </summary>
    [Theory]
    [InlineData("3", "6", "upper pieces count-last", "NET_WT 3_OZ, 6_PIECES")]
    [InlineData(null, "6", "upper pieces net-contents", "NET_CONTENTS 6_PIECES")]
    [InlineData(null, "12", "mixed count net-contents", "Net_Contents 12_count")]
    public void APrintedCountKeepsItsWord(string? ounces, string count, string options, string expected)
    {
        NetQuantity.Result r = Statement(ounces, count, options, countAlone: "yes");

        Assert.Equal(expected.Replace('_', NetQuantity.NoBreakSpace), NetQuantity.Printed(r.Text!, Form(options)));
    }

    [Fact]
    public void ACountBesideAWeightNeedsItsPlace()
    {
        NetQuantity.Result r = Statement("3", "6", "upper pieces");

        Assert.Null(r.Text);
        Assert.Contains("21 CFR 101.7 sets no order", r.Problem, StringComparison.Ordinal);
        Assert.Contains("count-first (\"6 PIECES, NET WT 3 OZ\")", r.Problem, StringComparison.Ordinal);
        Assert.Contains("count-last (\"NET WT 3 OZ, 6 PIECES\")", r.Problem, StringComparison.Ordinal);
    }

    /// <summary>
    /// A count alone states the quantity only where it gives adequate information (101.7(c)),
    /// and a solid food's statement is in weight (101.7(a)). Whether a product's count is
    /// enough is the labeler's to judge, product by product: nothing is assumed.
    /// </summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no")]
    [InlineData("No")]
    public void ACountWithNoWeightIsRefusedUntilItsCountAloneIsJudgedEnough(string? countAlone)
    {
        NetQuantity.Result r = Statement(null, "6", "upper pieces no-net", countAlone);

        Assert.Null(r.Text);
        Assert.Contains("a count of 6 and no weight", r.Problem, StringComparison.Ordinal);
        Assert.Contains("(21 CFR 101.7(c))", r.Problem, StringComparison.Ordinal);
        Assert.Contains("(101.7(a))", r.Problem, StringComparison.Ordinal);
        Assert.Contains("Give its fixedWeight, or, if its count alone is enough, give it countAlone yes in the item values", r.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ACountAloneNeedsItsWordAndWhetherNetContentsGoesFirst()
    {
        Assert.Equal("countAlone is \"maybe\": yes or no", Statement(null, "6", "upper pieces no-net", "maybe").Problem);

        string? noWord = Statement(null, "6", "upper", "yes").Problem;
        Assert.Contains("does not say its word", noWord, StringComparison.Ordinal);
        Assert.Contains("count (\"6 COUNT\") or pieces (\"6 PIECES\")", noWord, StringComparison.Ordinal);
        Assert.Contains("101.7(n)", noWord, StringComparison.Ordinal);

        string? noNet = Statement(null, "6", "upper pieces", "yes").Problem;
        Assert.Contains("21 CFR 101.7(j)(3) leaves optional", noNet, StringComparison.Ordinal);
        Assert.Contains("net-contents (\"NET CONTENTS 6 PIECES\") or no-net (\"6 PIECES\")", noNet, StringComparison.Ordinal);

        Assert.Contains("upper or mixed", Statement(null, "6", "pieces no-net", "yes").Problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("2.5")]
    [InlineData("0")]
    [InlineData("-3")]
    [InlineData("six")]
    public void ACountThatIsNotAWholeNumberOfPiecesIsRefused(string count)
    {
        NetQuantity.Result r = Statement("3", count, "upper pieces count-first");

        Assert.Null(r.Text);
        Assert.Equal($"a count of \"{count}\" is not a whole number of pieces, 1 or more", r.Problem);
    }

    [Theory]
    [InlineData("upper ct", "\"ct\" is not an option: 21 CFR 101.7(n) lists the abbreviations that may be used, \"and none other\"")]
    [InlineData("upper pcs", "\"pcs\" is not an option: 21 CFR 101.7(n)")]
    [InlineData("upper pieces count", "count's word twice")]
    [InlineData("upper count-first count-last", "count's place twice")]
    [InlineData("upper net-contents no-net", "net contents twice")]
    public void ACountsOptionsAreReadAndAnAbbreviationIsRefusedWithTheReason(string options, string message)
    {
        Assert.Null(NetQuantityForm.Parse(options, out string? error));
        Assert.Contains(message, error, StringComparison.Ordinal);
    }

    [Fact]
    public void ALabelPrintsACountOrIsRefusedSayingWhy()
    {
        (LabelConfig config, StationProfile station, TemplateSpec design) = WithWeightFormat("{netQuantity:upper pieces count-first no-net}");
        var renderer = new LabelRenderer(config);

        LabelRender both = renderer.Render(station, design, Pack("3", "6"), DateTime.Today, rasterize: false);
        Assert.True(both.Printable, string.Join("; ", both.Problems.Select(p => p.Detail)));
        // As printed: each amount with its unit, and the term's words together (NetQuantityTests).
        Assert.Contains(both.Zones, z => z.Text == "6\u00A0PIECES, NET\u00A0WT 3\u00A0OZ");

        LabelRender alone = renderer.Render(station, design, Pack(null, "6", "yes"), DateTime.Today, rasterize: false);
        Assert.True(alone.Printable, string.Join("; ", alone.Problems.Select(p => p.Detail)));
        Assert.Contains(alone.Zones, z => z.Text == "6\u00A0PIECES");

        LabelRender unjudged = renderer.Render(station, design, Pack(null, "6"), DateTime.Today, rasterize: false);
        Assert.False(unjudged.Printable);
        ZoneOutcome refused = Assert.Single(unjudged.Problems);
        Assert.Equal(ZoneStatus.Refused, refused.Status);
        Assert.Contains("101.7(c)", refused.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePreflightSaysWhereNoStatementPrintsForACount()
    {
        // A count prints only through {netQuantity}: a weight line of {fixedWeight} has
        // nothing to say for a product stated by its count alone.
        (LabelConfig config, StationProfile station, TemplateSpec ounces) = WithWeightFormat("NET WT {fixedWeight:0.##} OZ");
        PreflightRow row = Preflight.Run(config, station, [Pack(null, "6", "yes")], ounces).Single();
        Assert.Contains(Preflight.DesignPrintsNoNetQuantity, row.Findings);
        Assert.DoesNotContain(Preflight.NoNetQuantity, row.Findings);

        (_, _, TemplateSpec composed) = WithWeightFormat("{netQuantity:upper pieces no-net}");
        PreflightRow printed = Preflight.Run(config, station, [Pack(null, "6", "yes")], composed).Single();
        Assert.DoesNotContain(Preflight.DesignPrintsNoNetQuantity, printed.Findings);
        Assert.DoesNotContain(Preflight.NoNetQuantity, printed.Findings);

        // A line shown only when the product has a weight hides a count alone, and says so.
        (_, _, TemplateSpec weighedOnly) = WithWeightFormat("{netQuantity:upper pieces no-net}", onlyWithAWeight: true);
        PreflightRow hidden = Preflight.Run(config, station, [Pack(null, "6", "yes")], weighedOnly).Single();
        Assert.Contains(Preflight.DesignPrintsNoNetQuantity, hidden.Findings);
    }

    [Fact]
    public void AStationIsAskedForACountColumnOnlyWhereADesignPrintsCounts()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        Assert.DoesNotContain("count", DesignFields.ProductFields(config, station));

        config.FindTemplate("standard")!.WeightFormats["FW"] = "{netQuantity:upper pieces count-first}";
        Assert.Contains("count", DesignFields.ProductFields(config, station));
    }

    /// <summary>
    /// The fixture's standard design with another weight line, shown for every product, or,
    /// as the fixture has it, only when the product has a <c>{fixedWeight}</c>.
    /// </summary>
    private static (LabelConfig, StationProfile, TemplateSpec) WithWeightFormat(string format, bool onlyWithAWeight = false)
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = DesignStore.Clone(config.FindTemplate("standard")!);
        design.WeightFormats.Clear();
        design.WeightFormats["FW"] = format;
        ZoneSpec weight = design.Zones.Single(z => z.Id == "weight");
        Assert.Equal("{fixedWeight}", weight.When);
        if (!onlyWithAWeight)
        {
            weight.When = null;
        }

        return (config, station, design);
    }
}
