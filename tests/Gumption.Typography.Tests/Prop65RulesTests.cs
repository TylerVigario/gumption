using Gumption.Typography.Rules;
using Xunit;

namespace Gumption.Typography.Tests;

/// <summary>
/// Every value in the <c>us-ca-prop65</c> pack, pinned to its citation as read on 2026-12-26
/// in Title 27 of the California Code of Regulations, as amended in effect 2025-01-01. A
/// change to the pack has to change a line here, with the reading that justifies it.
/// </summary>
public sealed class Prop65RulesTests
{
    private static readonly Prop65Rules Pack = Prop65Rules.Food;

    [Fact]
    public void ThePackSaysWhatItIsAndWhatItDoesNotDecide()
    {
        Assert.Equal("us-ca-prop65 1", Pack.ToString());
        Assert.Equal("2026-12-26", Pack.Read);
        Assert.Contains("Whether a food needs a warning, and for which chemical, is not here", Pack.Scope, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFormIs25602And25607()
    {
        Assert.Equal(["WARNING:", "CA WARNING:", "CALIFORNIA WARNING:"], Pack.SignalWords.Value);
        Assert.Equal("27 CCR 25607.2(a)(1) and (b)(1)", Pack.SignalWords.Cite);
        Assert.Equal((6, "27 CCR 25602(a)(4)"), (Pack.ShortFormMinimumPoints.Value, Pack.ShortFormMinimumPoints.Cite));
        Assert.Equal(("box", "27 CCR 25607.1(b)"), (Pack.SetOff.Value, Pack.SetOff.Cite));
    }

    [Fact]
    public void TheWordsAre25607Point2()
    {
        Assert.Equal((4, "27 CCR 25607.2(a)(2) to (5)"), (Pack.Full.Value.Count, Pack.Full.Cite));
        Assert.Equal(
            "Consuming this product can expose you to chemicals including [name of one or more chemicals], which is [are] known to the State of California to cause cancer. For more information go to www.P65Warnings.ca.gov/food.",
            Pack.Full.Value[0]);
        Assert.All(Pack.Full.Value, t => Assert.EndsWith("For more information go to www.P65Warnings.ca.gov/food.", t, StringComparison.Ordinal));
        Assert.Equal((8, "27 CCR 25607.2(b)(2)"), (Pack.ShortForm.Value.Count, Pack.ShortForm.Cite));
        Assert.Equal("Cancer risk from exposure to [name of chemical]. See www.P65Warnings.ca.gov/food.", Pack.ShortForm.Value[0]);
        Assert.All(Pack.ShortForm.Value, t => Assert.EndsWith("See www.P65Warnings.ca.gov/food.", t, StringComparison.Ordinal));
        Assert.Equal((7, "27 CCR 25607.2(c)"), (Pack.Acrylamide.Value.Count, Pack.Acrylamide.Cite));
    }
}
