using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A product weighed as it is packed (D30): its statement under 21 CFR 101.7(j)(2), and its
/// price, from the weight staff type.
/// </summary>
public sealed class WeighedPackageTests
{
    private static Dictionary<string, string> Entered(string weight) => new() { [WeighedPackage.Question.Label] = weight };

    private static Product Cheese(string? price = "5.99", string? pricePer = "lb", string weighed = "yes", string? count = null, string? fixedWeight = null)
    {
        var fields = new Dictionary<string, string> { ["name"] = "Test Cheddar", ["uom"] = "FW", ["weighed"] = weighed, ["ingredients"] = "Milk.", ["allergens"] = "Contains: Milk." };
        foreach ((string field, string? value) in new[] { ("price", price), ("pricePer", pricePer), ("count", count), ("fixedWeight", fixedWeight) })
        {
            if (value is not null)
            {
                fields[field] = value;
            }
        }

        return Product.FromFields("900020", fields);
    }

    private static NetQuantityForm Form(string options)
    {
        NetQuantityForm? form = NetQuantityForm.Parse(options, out string? error);
        Assert.Null(error);
        return form!;
    }

    private static NetQuantity.Result Statement(string weight, string options, Product? product = null) =>
        NetQuantity.Statement(product ?? Cheese(), Form(options), Entered(weight));

    [Theory]
    // 101.7(j)(2): pounds and decimals to two places, in lieu of ounces at 1 lb or under too.
    [InlineData("1.53", "upper lb-decimal no-man-wt", "NET WT 1.53 LB")]
    [InlineData("0.53", "upper lb-decimal no-man-wt", "NET WT 0.53 LB")]
    [InlineData(" .75 ", "mixed lb-decimal no-man-wt", "Net Wt 0.75 lb")]
    [InlineData("8.00", "upper lb-decimal no-man-wt", "NET WT 8.00 LB")]
    [InlineData("1.53", "upper lb-decimal man-wt", "NET WT 1.53 LB MAN WT")]
    [InlineData("1.53", "mixed lb-decimal grams man-wt", "Net Wt 1.53 lb (693 g) Manual Wt")] // 693.996 g, rounded down
    // "It may": written as a fixed weight is, it is allowed as well.
    [InlineData("1.53", "upper lb-oz no-man-wt", "NET WT 24.48 OZ (1 LB 8.48 OZ)")]
    [InlineData("0.50", "upper lb-oz no-man-wt", "NET WT 8 OZ")]
    public void ThePackagesWeightIsStated(string weight, string options, string expected)
    {
        NetQuantity.Result result = Statement(weight, options);
        Assert.Equal((expected, null), (result.Text, result.Problem));
    }

    [Fact]
    public void ACountGoesBesideIt() =>
        Assert.Equal("2 PIECES, NET WT 0.53 LB", Statement("0.53", "upper lb-decimal no-man-wt pieces count-first", Cheese(count: "2")).Text);

    [Fact]
    public void ItsFixedWeightIsNotUsed()
    {
        Assert.Equal("NET WT 0.53 LB", Statement("0.53", "upper lb-decimal no-man-wt", Cheese(fixedWeight: "8")).Text);
        Assert.Equal("NET WT 8 OZ", Statement("0.53", "upper", Cheese(weighed: "no", fixedWeight: "8")).Text);
    }

    [Theory]
    [InlineData("lb-decimal no-man-wt", "upper or mixed")]
    [InlineData("upper no-man-wt", "lb-decimal")]
    [InlineData("upper lb-decimal", "man-wt")]
    public void WhatTheDesignLeavesUnsaidIsRefusedWithNoOneAsked(string options, string names)
    {
        NetQuantity.Result result = NetQuantity.Statement(Cheese(), Form(options));
        Assert.Null(result.Text);
        Assert.Contains(names, result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void TheMarkIsSaidOnce()
    {
        Assert.Null(NetQuantityForm.Parse("upper man-wt no-man-wt", out string? error));
        Assert.Contains("twice", error, StringComparison.Ordinal);
    }

    /// <summary>The slips a typed weight invites: the point left out or misplaced, and more places than the label may state.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("153")]
    [InlineData("15.3")]
    [InlineData("1.535")]
    [InlineData("1,53")]
    [InlineData("-1.53")]
    [InlineData("0.00")]
    [InlineData("1000.00")]
    [InlineData("1.5 lb")]
    public void AWeightNotAsTheScaleShowsItIsRefused(string typed)
    {
        Assert.False(WeighedPackage.TryRead(typed, out _));
        Assert.StartsWith("Net weight (lb)", Statement(typed, "upper lb-decimal no-man-wt").Problem, StringComparison.Ordinal);
    }

    private static FieldContext Context(Product product, string? weight)
    {
        LabelConfig config = Fixture.Load();
        return new FieldContext(product, config.FindStation("north")!, config.FindTemplate("standard")!, DateTime.Today) { Answers = weight is null ? null : Entered(weight) };
    }

    [Theory]
    [InlineData("5.99", "1.53", "9.16")] // 9.1647
    [InlineData("5.99", "0.53", "3.17")] // 3.1747
    [InlineData("4.50", "1.17", "5.26")] // 5.265, a half cent: to the even one
    [InlineData("4.50", "1.19", "5.36")] // 5.355, likewise
    [InlineData("12", "2.00", "24.00")]
    public void ThePriceIsForTheWeight(string price, string weight, string expected)
    {
        Assert.Equal(expected, FieldFormatter.Expand("{totalPrice}", Context(Cheese(price), weight)));
        Assert.Equal($"TOTAL ${expected}", FieldFormatter.Expand("TOTAL ${totalPrice:0.00}", Context(Cheese(price), weight)));
    }

    [Fact]
    public void OnlyAProductPricedByThePoundHasATotal()
    {
        Assert.Empty(FieldFormatter.Expand("TOTAL ${totalPrice}", Context(Cheese(pricePer: "each"), "1.53")));
        Assert.Empty(FieldFormatter.Expand("TOTAL ${totalPrice}", Context(Cheese(weighed: "no"), "1.53")));
        Assert.Equal("0.00", FieldFormatter.Expand("{totalPrice}", Context(Cheese(), null)));
    }

    [Theory]
    [InlineData("5.99", null, "yes", "1.53", "pricePer")]
    [InlineData("5.99", "pound", "yes", "1.53", "lb or each")]
    [InlineData("5.99", "lb", "sometimes", "1.53", "yes or no")]
    [InlineData("market", "lb", "yes", "1.53", "not a price per pound")]
    [InlineData("0", "lb", "yes", "1.53", "not a price per pound")]
    [InlineData("70000000000000000000000000000", "lb", "yes", "1.53", "not a price per pound")]
    [InlineData("5.99", "lb", "yes", "", "not entered")]
    public void ATotalThatCannotBeWorkedOutIsRefused(string price, string? pricePer, string weighed, string weight, string says)
    {
        FieldContext context = Context(Cheese(price, pricePer, weighed), weight);
        Assert.Contains(says, Assert.Throws<FieldFormatException>(() => FieldFormatter.Expand("{totalPrice}", context)).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePreflightSaysWhatADesignLacksForOne()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = config.FindTemplate("standard")!;
        design.WeightFormats["FW"] = "{netQuantity:upper lb-decimal}";

        // A line for products with a fixed weight hides itself for one without, and that is said.
        ZoneSpec line = design.Zones.Single(z => z.Id == "weight");
        Assert.Equal("{fixedWeight}", line.When);
        Assert.Contains(Preflight.DesignPrintsNoNetQuantity, Preflight.Run(config, station, [Cheese()], design).Single().Findings);

        line.When = null;
        PreflightRow unsaid = Preflight.Run(config, station, [Cheese()], design).Single();
        Assert.Equal(PreflightStatus.Blocked, unsaid.Status);
        Assert.Contains(unsaid.Findings, f => f.Contains("no-man-wt", StringComparison.Ordinal));

        design.WeightFormats["FW"] = "{netQuantity:upper lb-decimal no-man-wt}";
        PreflightRow row = Preflight.Run(config, station, [Cheese()], design).Single();
        Assert.NotEqual(PreflightStatus.Blocked, row.Status);
        Assert.DoesNotContain(Preflight.NoNetQuantity, row.Findings);
        Assert.Contains(row.Findings, f => f.Contains("prints no {totalPrice};", StringComparison.Ordinal));
        Assert.DoesNotContain(Preflight.Run(config, station, [Cheese(pricePer: "each")], design).Single().Findings, f => f.Contains("{totalPrice}", StringComparison.Ordinal));

        design.WeightFormats["FW"] = "NET WT {fixedWeight:0.##} OZ";
        row = Preflight.Run(config, station, [Cheese(fixedWeight: "8")], design).Single();
        Assert.Equal(PreflightStatus.Blocked, row.Status);
        Assert.Contains(row.Findings, f => f.Contains("not this package's weight", StringComparison.Ordinal));
    }

    [Fact]
    public void ADesignWithATotalIsNoShelfTagAndReadsItsFields()
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec design = config.FindTemplate("standard")!;
        ZoneSpec zone = design.Zones.First(z => z.Type == ZoneType.Text);
        design.Zones.Clear();
        design.Zones.Add(zone);
        zone.Text = "{price}";
        Assert.True(ShelfTag.Is(design));

        zone.Text = "{price} {totalPrice}";
        Assert.False(ShelfTag.Is(design));
        IReadOnlyList<string> fields = DesignFields.ProductFields(config, config.FindStation("north")!);
        Assert.Contains("weighed", fields);
        Assert.Contains("pricePer", fields);
        Assert.DoesNotContain("totalPrice", fields);
    }
}
