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
        Assert.Equal("us-fda 1", Pack.ToString());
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
}
