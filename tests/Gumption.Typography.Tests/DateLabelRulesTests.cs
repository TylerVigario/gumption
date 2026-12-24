using Gumption.Typography.Rules;
using Xunit;

namespace Gumption.Typography.Tests;

/// <summary>
/// Every value in the <c>us-state-date-labels</c> pack, pinned to its citation as read on
/// 2026-12-24: California's code section as published, and New York's in the bill that
/// added it. A change to the pack has to change a line here, with the reading that
/// justifies it.
/// </summary>
public sealed class DateLabelRulesTests
{
    private static readonly DateLabelRules Pack = DateLabelRules.UsStates;

    [Fact]
    public void ThePackSaysWhatItIsAndWhichStatesItHolds()
    {
        Assert.Equal("us-state-date-labels 1", Pack.ToString());
        Assert.Equal("2026-12-24", Pack.Read);
        Assert.Contains("not one known to have none", Pack.Scope, StringComparison.Ordinal);
        Assert.Equal(["US-CA", "US-NY"], Pack.States.Select(s => s.Id));
        Assert.Same(Pack.States[0], Pack.Find("us-ca"));
        Assert.Null(Pack.Find("California"));
        Assert.Equal(
            ["too small", "beverage", "infant formula", "eggs", "beer", "dietary supplement", "shellfish", "wine or spirits"],
            Pack.Exceptions);
    }

    [Fact]
    public void CaliforniasWordsAre82001()
    {
        StateDateLabels law = Pack.Find("US-CA")!;
        Assert.Equal("California", law.Name);
        Assert.Contains("82001, as amended by Stats. 2026, ch. 311 (AB 2779), in effect 2026-09-18", law.Law, StringComparison.Ordinal);
        Assert.Equal((new DateOnly(2026, 7, 1), "Cal. Food & Agric. Code 82001(a) and (b)"), (law.From.Value, law.From.Cite));
        Assert.Equal(["BEST if Used by", "BEST if Used or Frozen by", "Best if Used by", "Best if Used or Frozen by"], law.Quality.Value);
        Assert.Equal("Cal. Food & Agric. Code 82001(a)(1)", law.Quality.Cite);
        Assert.Equal(["USE by", "USE by or Freeze by", "Use by", "Use by or Freeze by"], law.Safety.Value);
        Assert.Equal("Cal. Food & Agric. Code 82001(a)(2)", law.Safety.Cite);
        Assert.Equal(["too small", "beverage"], law.ShortQualityFor.Value);
        Assert.Equal("Cal. Food & Agric. Code 82001(a)(3)", law.ShortQualityFor.Cite);
        Assert.Equal(["too small"], law.ShortSafetyFor.Value);
        Assert.Equal("Cal. Food & Agric. Code 82001(a)(4)", law.ShortSafetyFor.Cite);
        Assert.Equal(("refused", "Cal. Food & Agric. Code 82001(b)(2)"), (law.SellBy.Value, law.SellBy.Cite));
        Assert.Equal(["infant formula", "eggs", "beer", "dietary supplement", "shellfish"], law.Exempt.Value);
        Assert.Equal("Cal. Food & Agric. Code 82001(e), (f)(1) and (d)(6)", law.Exempt.Cite);
    }

    /// <summary>New York has no mixed-case words, no allowance for beverages and none for eggs, and exempts wine and spirits.</summary>
    [Fact]
    public void NewYorksWordsAre214p()
    {
        StateDateLabels law = Pack.Find("US-NY")!;
        Assert.Equal("New York", law.Name);
        Assert.Contains("214-p, added by ch. 578 of 2026 and read as its bill, A7291-B", law.Law, StringComparison.Ordinal);
        Assert.Equal((new DateOnly(2028, 7, 1), "N.Y. Agric. & Mkts. Law 214-p(1)(b) and (c)"), (law.From.Value, law.From.Cite));
        Assert.Equal(["BEST if Used by", "BEST if Used or Frozen by"], law.Quality.Value);
        Assert.Equal("N.Y. Agric. & Mkts. Law 214-p(1)(a)(ii)", law.Quality.Cite);
        Assert.Equal(["USE by", "USE by or Freeze by"], law.Safety.Value);
        Assert.Equal("N.Y. Agric. & Mkts. Law 214-p(1)(a)(i)", law.Safety.Cite);
        Assert.Equal(["too small"], law.ShortQualityFor.Value);
        Assert.Equal("N.Y. Agric. & Mkts. Law 214-p(1)(a)(iv)", law.ShortQualityFor.Cite);
        Assert.Equal(["too small"], law.ShortSafetyFor.Value);
        Assert.Equal("N.Y. Agric. & Mkts. Law 214-p(1)(a)(iii)", law.ShortSafetyFor.Cite);
        Assert.Equal(("refused", "N.Y. Agric. & Mkts. Law 214-p(1)(c)"), (law.SellBy.Value, law.SellBy.Cite));
        Assert.Equal(["infant formula", "beer", "wine or spirits", "shellfish"], law.Exempt.Value);
        Assert.Equal("N.Y. Agric. & Mkts. Law 214-p(5)(a) and (c)", law.Exempt.Cite);
    }
}
