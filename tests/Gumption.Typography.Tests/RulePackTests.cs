using Gumption.Typography;
using Gumption.Typography.Rules;
using Xunit;

namespace Gumption.Typography.Tests;

/// <summary>
/// Every value in the <c>us-fda</c> pack, pinned to its citation as read in the eCFR
/// (Title 21 current to 2026-11-05) on 2026-11-09, and 101.7(d)'s two on 2026-12-18. A
/// change to the pack has to change a line here, with the reading that justifies it.
/// </summary>
public sealed class RulePackTests
{
    private static readonly RulePack Pack = RulePack.UsFda;

    [Fact]
    public void ThePackSaysWhatItIsAndWhatItWasReadAgainst()
    {
        Assert.Equal("us-fda 2", Pack.ToString());
        Assert.Contains("current to 2026-11-05", Pack.Law, StringComparison.Ordinal);
        Assert.Equal("2026-11-09", Pack.Read);
    }

    [Fact]
    public void TheTypeSizeFloorIs101_2c()
    {
        Assert.Equal(1.0 / 16.0, Pack.TypeSize.MinimumLetterHeightInches.Value);
        Assert.Equal("21 CFR 101.2(c)", Pack.TypeSize.MinimumLetterHeightInches.Cite);
        Assert.Equal(4.5, ComplianceRule.MinimumLetterHeight.Value, 12); // 1/16" in points
    }

    [Fact]
    public void WhatIsMeasuredAndTheAspectCapAre101_7h()
    {
        Assert.Equal("lowercase-o-else-capitals", Pack.TypeSize.MeasuredOn.Value);
        Assert.StartsWith("21 CFR 101.7(h)(2)", Pack.TypeSize.MeasuredOn.Cite, StringComparison.Ordinal);
        Assert.Equal(3, Pack.TypeSize.MaximumHeightToWidthRatio.Value);
        Assert.StartsWith("21 CFR 101.7(h)(1)", Pack.TypeSize.MaximumHeightToWidthRatio.Cite, StringComparison.Ordinal);
        Assert.Equal(3.0, ComplianceRule.MaximumHeightToWidthRatio);
    }

    [Theory]
    [InlineData(1.0, 1.0 / 16)]
    [InlineData(5.0, 1.0 / 16)]    // "5 square inches or less"
    [InlineData(5.01, 1.0 / 8)]    // "more than 5 but not more than 25"
    [InlineData(25.0, 1.0 / 8)]
    [InlineData(25.01, 3.0 / 16)]
    [InlineData(100.0, 3.0 / 16)]
    [InlineData(100.01, 1.0 / 4)]  // "more than 100"
    [InlineData(400.0, 1.0 / 4)]
    [InlineData(400.01, 1.0 / 2)]  // "except not less than 1/2 inch in height if the area is more than 400"
    public void TheNetQuantityHeightGrowsWithThePanel_101_7i(double squareInches, double inches)
    {
        Assert.Equal(inches, Pack.NetQuantity.MinimumHeightInches(squareInches, blownEmbossedOrMolded: false), 12);
        Assert.Equal(inches + (1.0 / 16), Pack.NetQuantity.MinimumHeightInches(squareInches, blownEmbossedOrMolded: true), 12);
        Assert.Equal("21 CFR 101.7(i)(1)-(4)", Pack.NetQuantity.MinimumHeightByPanelArea.Cite);
    }

    [Fact]
    public void TheNetQuantityWordingValuesAre101_7jkn()
    {
        Assert.Equal(16, Pack.NetQuantity.PoundsInParenthesesFromOunces.Value);
        Assert.Equal("21 CFR 101.7(j)(1)", Pack.NetQuantity.PoundsInParenthesesFromOunces.Cite);
        Assert.Equal(64, Pack.NetQuantity.PoundsOnlyFromOunces.Value);
        Assert.Equal("21 CFR 101.7(k)", Pack.NetQuantity.PoundsOnlyFromOunces.Cite);
        Assert.Equal(2, Pack.NetQuantity.RandomPackageDecimalPlaces.Value);
        Assert.Equal(2, Pack.NetQuantity.DecimalPlaces.Value); // read on 2026-12-18
        Assert.Equal("21 CFR 101.7(d)", Pack.NetQuantity.DecimalPlaces.Cite);
        Assert.Equal([2, 4, 8, 16, 32], Pack.NetQuantity.FractionDenominators.Value);
        Assert.Equal("21 CFR 101.7(d)", Pack.NetQuantity.FractionDenominators.Cite);
        Assert.Equal("net weight", Pack.NetQuantity.WeightTerm.Value);
        Assert.Equal("21 CFR 101.7(j)(3)", Pack.NetQuantity.WeightTerm.Cite);
        Assert.Equal("net contents", Pack.NetQuantity.CountTerm.Value);
        Assert.Equal("21 CFR 101.7(j)(3)", Pack.NetQuantity.CountTerm.Cite);
        Assert.Equal(new Dictionary<string, string> { ["weight"] = "wt", ["ounce"] = "oz", ["pound"] = "lb" }, Pack.NetQuantity.Abbreviations.Value);
        Assert.Equal("21 CFR 101.7(n)", Pack.NetQuantity.Abbreviations.Cite);
    }

    /// <summary>Read against the eCFR's 101.9, current to 2026-12-21, on 2026-12-23.</summary>
    [Fact]
    public void ThePanelsTypeSizesAre101_9d()
    {
        NutritionFactsRules panel = Pack.NutritionFacts;
        Assert.Equal("2026-12-23", panel.Read);
        StandardDisplayRules s = panel.Standard;
        Assert.Equal("no-smaller-than-all-other-print-except-the-calories-amount", s.HeadingSize.Value);
        Assert.Equal("21 CFR 101.9(d)(2)", s.HeadingSize.Cite);
        Assert.Equal("full-width-unless-impractical", s.HeadingWidth.Value);
        Assert.Equal((10, "21 CFR 101.9(d)(3)(i)"), (s.ServingsPerContainerPoints.Value, s.ServingsPerContainerPoints.Cite));
        Assert.Equal((10, "21 CFR 101.9(d)(3)(ii)"), (s.ServingSizePoints.Value, s.ServingSizePoints.Cite));
        Assert.Equal((8, "21 CFR 101.9(d)(3)(ii)"), (s.ServingSizeIfItDoesNotFitPoints.Value, s.ServingSizeIfItDoesNotFitPoints.Cite));
        Assert.Equal(6, s.AmountPerServingPoints.Value);
        Assert.Equal(16, s.CaloriesPoints.Value);
        Assert.Equal(22, s.CaloriesAmountPoints.Value);
        Assert.Equal(6, s.DailyValueHeadingPoints.Value);
        Assert.Equal(8, s.NutrientPoints.Value);
        Assert.Equal(6, s.FootnotePoints.Value);
        Assert.Equal(6, s.CaloriesPerGramPoints.Value);
        foreach (Cited<double> size in new[] { s.AmountPerServingPoints, s.CaloriesPoints, s.CaloriesAmountPoints, s.DailyValueHeadingPoints, s.NutrientPoints, s.FootnotePoints, s.CaloriesPerGramPoints })
        {
            Assert.StartsWith("21 CFR 101.9(d)(1)(iii)", size.Cite, StringComparison.Ordinal);
        }

        Assert.Equal((1, "21 CFR 101.9(d)(1)(ii)(C)"), (s.LeadingPoints.Value, s.LeadingPoints.Cite));
        Assert.Equal((4, "21 CFR 101.9(d)(1)(ii)(C)"), (s.NutrientLeadingPoints.Value, s.NutrientLeadingPoints.Cite));
        Assert.Equal(
            ["heading", "servingSize", "amountPerServing", "calories", "caloriesAmount", "dailyValueHeading", "unindentedNutrientNames", "nutrientDailyValues"],
            s.Bold.Value);
        Assert.Equal("No other information shall be highlighted", s.Bold.Text);
    }

    /// <summary>Read from the CFR's 2025-04-01 edition of Appendix B, as GPO publishes it, on 2026-12-23.</summary>
    [Fact]
    public void ThePanelsRulesAreAppendixBs()
    {
        PanelGraphicsRules b = Pack.NutritionFacts.AppendixB;
        Assert.Contains("strongly recommends and does not require", b.Cite, StringComparison.Ordinal);
        Assert.Equal((0.25, "Appendix B, C.2"), (b.HairlinePoints.Value, b.HairlinePoints.Cite));
        Assert.Equal((7, "Appendix B, C.1"), (b.ThickBarPoints.Value, b.ThickBarPoints.Cite));
        Assert.Equal((3, "Appendix B, C.1"), (b.ThinBarPoints.Value, b.ThinBarPoints.Cite));
        Assert.Equal((2, "Appendix B, C.2"), (b.RuleClearancePoints.Value, b.RuleClearancePoints.Cite));
        Assert.Equal((1, "Appendix B, C.2"), (b.FootnoteRuleClearancePoints.Value, b.FootnoteRuleClearancePoints.Cite));
        Assert.Equal((0.5, "Appendix B, D.1"), (b.BoxPoints.Value, b.BoxPoints.Cite));
        Assert.Equal((3, "Appendix B, D.1"), (b.BoxClearancePoints.Value, b.BoxClearancePoints.Cite));

        // Not annotated in Appendix B: read from its figure, and said so.
        Assert.Equal((3, "Appendix B's figure"), (b.FootnoteBarPoints.Value, b.FootnoteBarPoints.Cite));
        Assert.Equal((1, "Appendix B's figure"), (b.IndentEms.Value, b.IndentEms.Cite));
        Assert.StartsWith("not annotated", b.FootnoteBarPoints.Text, StringComparison.Ordinal);
        Assert.StartsWith("not annotated", b.IndentEms.Text, StringComparison.Ordinal);
    }
}
