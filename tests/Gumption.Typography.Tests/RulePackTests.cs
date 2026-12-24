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

    /// <summary>
    /// Read against the eCFR's 101.9, current to 2026-12-21, on 2026-12-23; its (e), the dual
    /// columns, (d)(13), the aggregate display, (d)(8), the side-by-side display, (d)(12)'s sample
    /// with voluntary provisions, and (j)(5), for infants and young children, on 2026-12-24.
    /// </summary>
    [Fact]
    public void ThePanelsTypeSizesAre101_9d()
    {
        NutritionFactsRules panel = Pack.NutritionFacts;
        Assert.Equal("2026-12-23; (e), the dual columns, (d)(13), the aggregate display, (d)(8) with the side-by-side sample of (d)(12), its sample with voluntary provisions, and (j)(5), 2026-12-24", panel.Read);
        Assert.Equal("no-smaller-than-all-other-print-except-the-calories-amount", panel.HeadingSize.Value);
        Assert.Equal("21 CFR 101.9(d)(2)", panel.HeadingSize.Cite);
        Assert.Equal((8, "21 CFR 101.9(d)(3)(ii)"), (panel.ServingSizeIfItDoesNotFitPoints.Value, panel.ServingSizeIfItDoesNotFitPoints.Cite));
        Assert.Equal(6, panel.AmountPerServingPoints.Value);
        Assert.Equal(6, panel.DailyValueHeadingPoints.Value);
        Assert.Equal(6, panel.ColumnHeadingPoints.Value);
        Assert.Equal(8, panel.NutrientPoints.Value);
        Assert.Equal(6, panel.FootnotePoints.Value);
        Assert.Equal(6, panel.CaloriesPerGramPoints.Value);
        foreach (Cited<double> size in new[] { panel.AmountPerServingPoints, panel.DailyValueHeadingPoints, panel.ColumnHeadingPoints, panel.NutrientPoints, panel.FootnotePoints, panel.CaloriesPerGramPoints })
        {
            Assert.StartsWith("21 CFR 101.9(d)(1)(iii)", size.Cite, StringComparison.Ordinal);
        }

        // The dual columns' headings stand where (d)(4) puts "Amount per serving", which (d)(4) does not ask of them.
        Assert.Contains("for (d)(4), whose \"Amount per serving\" the column headings of (e)(1) stand in for", panel.ColumnHeadingPoints.Cite, StringComparison.Ordinal);
        Assert.Contains("not required for the dual column formats", panel.ColumnHeadingPoints.Text, StringComparison.Ordinal);

        // (d)(13)(ii) places each food's identity and sets it no size: the 1/16" floor is all.
        Assert.Equal(0, panel.FoodIdentityPoints.Value);
        Assert.StartsWith("21 CFR 101.9(d)(13)(ii), which sets it no size", panel.FoodIdentityPoints.Cite, StringComparison.Ordinal);
        Assert.Contains("immediately to the right of the \"Nutrition Facts\" heading", panel.FoodIdentityPoints.Text, StringComparison.Ordinal);

        Assert.Equal((8, "21 CFR 101.9(c)(6)(i) and (c)(6)(iii)"), (panel.NotSignificantSourcePoints.Value, panel.NotSignificantSourcePoints.Cite));
        Assert.EndsWith("in the same type size", panel.NotSignificantSourcePoints.Text, StringComparison.Ordinal);
        Assert.Equal((1, "21 CFR 101.9(d)(1)(ii)(C)"), (panel.LeadingPoints.Value, panel.LeadingPoints.Cite));
        Assert.Equal((4, "21 CFR 101.9(d)(1)(ii)(C)"), (panel.NutrientLeadingPoints.Value, panel.NutrientLeadingPoints.Cite));
        Assert.Equal(
            ["heading", "servingSize", "amountPerServing", "columnHeadings", "calories", "caloriesBasis", "caloriesAmount", "dailyValueHeading", "unindentedNutrientNames", "nutrientDailyValues"],
            panel.Bold.Value);
        Assert.Equal("No other information shall be highlighted", panel.Bold.Text);

        // The linear sample prints "Amount per serving" and the daily values regular; the text says bold.
        Assert.Contains("(d)(1)(iv) says they shall be bold, and they are", panel.Bold.Cite, StringComparison.Ordinal);
        Assert.Contains("for the column headings of (e)(1), (d)(4)", panel.Bold.Cite, StringComparison.Ordinal);
        Assert.Contains("(d)(3)(ii) says the serving size shall be bold, and it is", panel.Bold.Cite, StringComparison.Ordinal);
    }

    /// <summary>
    /// Each display's own sizes: (d)(1)(iii) and (d)(3) set the tabular displays' calories and
    /// serving size apart, and the small packages' servings and calories figure too, tabular
    /// and linear alike. The dual columns of (e)(5) and (e)(6)(i) are "consistent with" (d)'s,
    /// and (d)(1)(iii) excepts neither; it and (d)(3)(ii) name the tabular dual columns,
    /// (e)(6)(ii), with the tabular display.
    /// </summary>
    [Theory]
    [InlineData("US_FDA_NFP_2020_STANDARD", "21 CFR 101.9(d)(12)", "full-width-unless-impractical", 10, 10, 16, 22)]
    [InlineData("US_FDA_NFP_2020_STANDARD_SIDE_BY_SIDE", "21 CFR 101.9(d)(12)", "full-width-unless-impractical", 10, 10, 16, 22)]
    [InlineData("US_FDA_NFP_2020_STANDARD_VOLUNTARY_ELEMENTS", "21 CFR 101.9(d)(12)", "full-width-unless-impractical", 10, 10, 16, 22)]
    [InlineData("US_FDA_NFP_2020_STANDARD_INFANTS_TO_12_MONTHS", "21 CFR 101.9(j)(5)(ii)", "full-width-unless-impractical", 10, 10, 16, 22)]
    [InlineData("US_FDA_NFP_2020_STANDARD_CHILDREN_1_3_YEARS", "21 CFR 101.9(j)(5)(iii)", "full-width-unless-impractical", 10, 10, 16, 22)]
    [InlineData("US_FDA_NFP_2020_SIMPLIFIED", "21 CFR 101.9(f)(5)", "full-width-unless-impractical", 10, 10, 16, 22)]
    [InlineData("US_FDA_NFP_2020_TABULAR", "21 CFR 101.9(d)(11)(iii)", "any", 10, 9, 10, 22)]
    [InlineData("US_FDA_NFP_2020_TABULAR_SMALL_PACKAGES", "21 CFR 101.9(j)(13)(ii)(A)(1)", "any", 9, 9, 10, 14)]
    [InlineData("US_FDA_NFP_2020_LINEAR_SMALL_PACKAGES", "21 CFR 101.9(j)(13)(ii)(A)(2)", "any", 9, 9, 10, 14)]
    [InlineData("US_FDA_NFP_2020_DUAL_COLUMN", "21 CFR 101.9(e)(6)(i)", "full-width-unless-impractical", 10, 10, 16, 22)]
    [InlineData("US_FDA_NFP_2020_DUAL_COLUMN_TWO_FORMS", "21 CFR 101.9(e)(5)", "full-width-unless-impractical", 10, 10, 16, 22)]
    [InlineData("US_FDA_NFP_2020_TABULAR_DUAL_COLUMN", "21 CFR 101.9(e)(6)(ii)", "any", 10, 9, 10, 22)]
    [InlineData("US_FDA_NFP_2020_AGGREGATE", "21 CFR 101.9(d)(13)(ii)", "any", 10, 10, 16, 22)]
    public void EachDisplaysSizesAreItsOwn(string code, string cite, string headingWidth, double servings, double servingSize, double calories, double caloriesAmount)
    {
        DisplayRules d = Pack.NutritionFacts.Displays[code];
        Assert.StartsWith(cite, d.Cite, StringComparison.Ordinal);
        Assert.Equal((headingWidth, "21 CFR 101.9(d)(2)"), (d.HeadingWidth.Value, d.HeadingWidth.Cite));
        Assert.Equal((servings, "21 CFR 101.9(d)(3)(i)"), (d.ServingsPerContainerPoints.Value, d.ServingsPerContainerPoints.Cite));
        Assert.Equal((servingSize, "21 CFR 101.9(d)(3)(ii)"), (d.ServingSizePoints.Value, d.ServingSizePoints.Cite));
        Assert.Equal((calories, "21 CFR 101.9(d)(1)(iii), for (d)(5)"), (d.CaloriesPoints.Value, d.CaloriesPoints.Cite));
        Assert.Equal((caloriesAmount, "21 CFR 101.9(d)(1)(iii), for (d)(5)"), (d.CaloriesAmountPoints.Value, d.CaloriesAmountPoints.Cite));
    }

    [Fact]
    public void ThePackDrawsTheseDisplaysAndNoOthers() =>
        Assert.Equal(
            ["US_FDA_NFP_2020_AGGREGATE", "US_FDA_NFP_2020_DUAL_COLUMN", "US_FDA_NFP_2020_DUAL_COLUMN_TWO_FORMS", "US_FDA_NFP_2020_LINEAR_SMALL_PACKAGES", "US_FDA_NFP_2020_SIMPLIFIED", "US_FDA_NFP_2020_STANDARD", "US_FDA_NFP_2020_STANDARD_CHILDREN_1_3_YEARS", "US_FDA_NFP_2020_STANDARD_INFANTS_TO_12_MONTHS", "US_FDA_NFP_2020_STANDARD_SIDE_BY_SIDE", "US_FDA_NFP_2020_STANDARD_VOLUNTARY_ELEMENTS", "US_FDA_NFP_2020_TABULAR", "US_FDA_NFP_2020_TABULAR_DUAL_COLUMN", "US_FDA_NFP_2020_TABULAR_SMALL_PACKAGES"],
            Pack.NutritionFacts.Displays.Keys.Order(StringComparer.Ordinal));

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

        // Outside Appendix B, which draws only the vertical display: read from 101.9's tabular samples.
        Assert.Equal(3, b.TabularBarPoints.Value);
        Assert.Equal(1, b.ColumnGapEms.Value);
        foreach (Cited<double> measured in new[] { b.TabularBarPoints, b.ColumnGapEms })
        {
            Assert.Equal("the sample labels of 21 CFR 101.9(d)(11)(iii) and (j)(13)(ii)(A)(1)", measured.Cite);
            Assert.StartsWith("not annotated", measured.Text, StringComparison.Ordinal);
        }

        // And from the dual-column samples: the lines between the columns, measured against their hairlines.
        Assert.Equal((0.25, "the sample labels of 21 CFR 101.9(e)(5) and (e)(6)(i)"), (b.ColumnLinePoints.Value, b.ColumnLinePoints.Cite));
        Assert.StartsWith("not annotated", b.ColumnLinePoints.Text, StringComparison.Ordinal);
    }
}
