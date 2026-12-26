using Gumption.Typography.Rules;
using Xunit;

namespace Gumption.Typography.Tests;

/// <summary>
/// Every value in the <c>us-food-allergens</c> pack, pinned to its citation as read on
/// 2026-12-26: 21 U.S.C. 343(w) and 321(qq), and FDA's guidance on food allergens,
/// edition 5 of January 2025. A change to the pack has to change a line here, with the
/// reading that justifies it.
/// </summary>
public sealed class AllergenRulesTests
{
    private static readonly AllergenRules Pack = AllergenRules.Us;

    [Fact]
    public void ThePackSaysWhatItIsAndWhatItDoesNotKnow()
    {
        Assert.Equal("us-food-allergens 1", Pack.ToString());
        Assert.Equal("2026-12-26", Pack.Read);
        Assert.Contains("not one known to be free of allergens", Pack.Scope, StringComparison.Ordinal);
    }

    [Fact]
    public void TheStatementsRulesAre343w()
    {
        Assert.Equal(("no-smaller-than-ingredients", "21 U.S.C. 343(w)(1)(A)"), (Pack.TypeSize.Value, Pack.TypeSize.Cite));
        Assert.Equal(("all", "FDA's allergen guidance, edition 5, D.6"), (Pack.AllNamed.Value, Pack.AllNamed.Cite));
        Assert.Equal(["tree nuts", "fish", "Crustacean shellfish"], Pack.TypeNamed.Value);
        Assert.Equal("21 U.S.C. 343(w)(2)", Pack.TypeNamed.Cite);
        Assert.Equal(("Contains", "FDA's allergen guidance, edition 5, D.7"), (Pack.FirstWord.Value, Pack.FirstWord.Cite));
    }

    /// <summary>Six named as they are, and three groups named by type: the nine of 321(qq).</summary>
    [Fact]
    public void TheAllergensAre321qqs()
    {
        Assert.Equal(["milk", "egg", "wheat", "peanuts", "soy", "sesame"], Pack.Allergens.Value.Select(a => a.Name));
        Assert.Equal(["whey", "casein", "caseinate"], Pack.Allergens.Value[0].From);
        Assert.Equal(["ovalbumin"], Pack.Allergens.Value[1].From);
        Assert.Equal(["durum", "spelt", "semolina", "einkorn", "emmer", "khorasan", "triticale"], Pack.Allergens.Value[2].From);
        Assert.Equal(["soy", "soya", "soybean"], Pack.Allergens.Value[4].Words);
        Assert.Equal(["bass", "cod", "flounder", "haddock", "pollock", "salmon", "tilapia", "crab", "lobster", "shrimp"], Pack.Seafood.Value.Select(a => a.Name));
    }

    /// <summary>Table 1's twelve, with its walnuts, black, California, English and Japanese, found by the one word.</summary>
    [Fact]
    public void TheNutsAreTable1s()
    {
        Assert.Equal(
            ["almonds", "Brazil nuts", "cashews", "hazelnuts", "macadamia nuts", "pecans", "pine nuts", "pistachios", "walnuts"],
            Pack.TreeNuts.Value.Select(a => a.Name));
        Assert.Equal("FDA's allergen guidance, edition 5, Table 1", Pack.TreeNuts.Cite);
        Assert.Contains("coconut", Pack.NotMajor.Value);
        Assert.Equal("FDA's allergen guidance, edition 5, C.8", Pack.NotMajor.Cite);
        Assert.Empty(Pack.NotMajor.Value.Intersect(Pack.TreeNuts.Value.SelectMany(n => n.Words)));
    }
}
