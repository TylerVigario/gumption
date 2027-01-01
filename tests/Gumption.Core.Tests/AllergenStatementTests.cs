using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A "Contains" statement names what it must, and prints no smaller than the ingredients (D36).
/// </summary>
public sealed class AllergenStatementTests
{
    private static Product Item(string ingredients, string allergens) => Product.FromFields("100001", new Dictionary<string, string>
    {
        ["name"] = "Snack Mix",
        ["price"] = "7.99",
        ["uom"] = "FW",
        ["fixedWeight"] = "7",
        ["ingredients"] = ingredients,
        ["allergens"] = allergens,
    });

    private static ZoneSpec Zone(string text, string id = "statement") => new()
    {
        Id = id,
        X = Length.Zero,
        Y = Length.Zero,
        Width = Length.FromInches(3),
        Height = Length.FromInches(1),
        Text = text,
    };

    private static string[] Findings(string ingredients, string allergens, string design = "Ingredients: {ingredients}\n{allergens}") =>
        [.. AllergenStatement.Findings([Zone(design)], Item(ingredients, allergens))];

    [Theory]
    [InlineData("Almonds, sea salt, sunflower oil.", "Contains: Tree Nuts (Almonds).")]
    [InlineData("Almonds, sea salt.", "CONTAINS ALMOND")]
    [InlineData("Peanuts, raisins, almonds, chocolate (sugar, soy lecithin).", "Contains: Peanuts, Tree Nuts (Almonds), Soy.")]
    [InlineData("Filberts, pi\u00F1on nuts, black walnuts, Brazil-nuts", "Contains hazelnuts, pine nuts, walnuts and brazil nuts.")]
    [InlineData("Nonfat dry milk, sodium caseinate", "")] // FDA's D.5: "milk" in the list is enough.
    [InlineData("Raisins", "")]
    [InlineData("Raisins", "None")]
    [InlineData("Raisins", "May contain milk, tree nuts and peanuts.")]
    [InlineData("Raisins", "Made in a facility that also contains tree nuts.")]
    [InlineData("Raisins", "Handmade in a kitchen that processes tree nuts (pecans).")]
    [InlineData("Raisins", "Shares equipment with products containing peanuts and milk.")]
    [InlineData("Raisins", "The supplier's plant also handles milk, fish.")]
    [InlineData("Apricots, almonds", "This product contains sulfur dioxide.")]
    [InlineData("Oats (may contain wheat), raisins", "Contains milk. May contain tree nuts, wheat.")]
    [InlineData("Oat milk, coconut milk, gluten-free oats, buckwheat, nutmeg, eggplant", "Contains sesame")]
    [InlineData("Cashews, soybean oil", "Contains cashews")] // As a rule highly refined, which is exempt.
    [InlineData("Cashews, highly refined peanut oil", "Contains cashews")]
    [InlineData("Cashews, fully refined peanut and vegetable oil (soybean, canola)", "Contains cashews")]
    [InlineData("Cashews, peanut oil (highly-refined), salt", "Contains cashews")]
    [InlineData("Cashews, refined, bleached, deodorized peanut oil", "Contains cashews")]
    [InlineData("Cashews, peanut oil", "Contains cashews, peanuts")]
    [InlineData("Cashews, sesame oil", "Contains cashews and sesame")]
    [InlineData("Potatoes, peanut oil, salt", "")] // The list names it, and with no statement that is enough: FDA's D.9.
    [InlineData("Cashews, extra virgin olive oil, coconut oil", "Contains cashews")]
    [InlineData("Wheat flour", "Contains: Wheat. Might have come into contact with: Fish, Crustaceans, Tree nuts, Milk.")]
    [InlineData("Wheat flour, natural almond flavor, almond extract", "Contains wheat")]
    [InlineData("Anchovies, salt", "Contains: Fish (anchovy), milk")]
    [InlineData("Tuna", "Contains tuna fish")]
    [InlineData("Pollock, crab", "Contains fish (pollock), crustacean shellfish (crab)")]
    [InlineData("Milk, soy, almonds", "Contains: Milk. Soy. Tree Nuts (Almonds).")] // Only names, so it goes on.
    [InlineData("Milk, soy, almonds", "Contains: Milk; Soy; Almonds.")]
    [InlineData("Milk, soy", "Contains milk.\nContains soy.")]
    [InlineData("Milk, soy", "Contains: Milk.Contains: Soy.")]
    [InlineData("Milk, Brazil nuts, soy", "Contains: Milk, Brazil\nNuts, Soy.")] // A line that breaks off in the middle.
    [InlineData("Milk, soy", "Contains:\nMilk,\nSoy Lecithin")]
    [InlineData("Whey, soy", "Contains\nMilk, Soy Lecithin")]
    [InlineData("Milk, soy", "Contains: Milk, Yellow No. 5 Lake, Soy.")]
    [InlineData("Milk, almonds", "Contains: Milk (incl. Whey. Casein), Almonds.")]
    [InlineData("Raisins", "Contains sulfites. Peanuts are packed here too.")] // It begins as it should, and names no allergen.
    [InlineData("Raisins", "Bagged in a store that also packs peanuts.")]
    [InlineData("Almonds. Bagged in a store that also packs peanuts.", "Contains almonds.")]
    [InlineData("Almonds. We pack peanuts.", "Contains almonds.")]
    [InlineData("Almonds. Bagged on the same scale as peanuts.", "Contains almonds.")]
    [InlineData("Almonds (from a grower that packs peanuts)", "Contains almonds.")]
    [InlineData("Almonds (packed where peanuts are), salt", "Contains almonds.")]
    [InlineData("Wheat", "Contains wheat produced in a nut free facility.")]
    public void AStatementThatNamesEachPasses(string ingredients, string allergens) =>
        Assert.Empty(Findings(ingredients, allergens));

    [Theory]
    [InlineData("Almonds", "Contains: Tree Nuts.", "it says \"Tree Nuts\" and not which: name each kind, here almonds (21 U.S.C. 343(w)(2))")]
    [InlineData("Mixed nuts", "Contains nuts, milk", "it says \"nuts\" and not which")]
    [InlineData("Surimi", "Contains: Fish, Milk and Soy.", "it says \"Fish\" and not which")]
    [InlineData("Surimi", "Contains crustacean shellfish. Keep refrigerated.", "it says \"crustacean shellfish\" and not which")]
    [InlineData("Almonds, whey", "Contains almonds", "the ingredients have milk, and the \"Contains\" statement does not name it")]
    [InlineData("Almonds, eggs, semolina", "Contains almonds", "have egg and wheat, and the \"Contains\" statement does not name them")]
    [InlineData("Almonds, vegetable oil (with soy lecithin)", "Contains almonds", "have soy, and")]
    [InlineData("Almonds, peanuts and sunflower oil", "Contains almonds", "have peanuts, and")]
    [InlineData("Almonds, peanuts", "Contains almonds. May contain peanuts.", "have peanuts, and")]
    [InlineData("Milk chocolate (sugar; may contain soy), walnuts", "Contains milk", "have walnuts, and")]
    [InlineData("Almond milk", "Contains soy", "have almonds, and")]
    [InlineData("Coconut, sugar", "Contains: Tree Nuts (Coconut).", "FDA does not count coconut as a major allergen")]
    [InlineData("Almonds, peanut oil", "Contains almonds", "the ingredients have \"peanut oil\", and the \"Contains\" statement does not name peanuts. Check with the supplier: ")]
    [InlineData("Almonds, peanut and vegetable oil (soybean)", "Contains almonds", "have \"peanut and vegetable oil (soybean)\", and the \"Contains\" statement does not name peanuts. Check")]
    [InlineData("Almonds, vegetable oil (peanut, canola)", "Contains almonds", "does not name peanuts. Check")]
    [InlineData("Almonds, vegetable oil (contains one or more of the following: canola, peanut)", "Contains almonds", "does not name peanuts. Check")]
    [InlineData("Almonds, peanut, cottonseed and/or sunflower oil", "Contains almonds", "have \"peanut, cottonseed and/or sunflower oil\"")]
    [InlineData("Almonds, refined peanut oil", "Contains almonds", "does not name peanuts. Check")] // Bleached and deodorized too?
    [InlineData("Almonds, highly refined sunflower oil, peanut oil", "Contains almonds", "does not name peanuts. Check")]
    [InlineData("Noodles, expeller-pressed sesame oil, wheat", "Contains wheat", "does not name sesame. Check")]
    [InlineData("Wheat, walnut oil", "Contains wheat", "does not name walnuts. Check")]
    [InlineData("Almonds, cold-pressed peanut oil", "Contains almonds", "the ingredients have peanuts, and the \"Contains\" statement does not name it")]
    [InlineData("Almonds, unrefined organic soybean oil", "Contains almonds", "the ingredients have soy, and")]
    [InlineData("Almonds, peanuts, peanut oil", "Contains almonds", "the ingredients have peanuts, and")]
    [InlineData("Milk", "Allergens: milk", "the statement does not begin with \"Contains\"")]
    [InlineData("Milk", "contains milk", "the statement does not begin with \"Contains\"")]
    [InlineData("Whey, salt", "", "whey is made from milk, and nothing on the label says milk")]
    [InlineData("Whey, coconut milk", "None", "whey is made from milk, and nothing on the label says milk")]
    [InlineData("Milk, peanuts", "Contains milk. May contain tree nuts. Peanuts.", "have peanuts, and")] // The advisory's, not the statement's.
    [InlineData("Milk, soy", "contains milk. Contains soy.", "the statement does not begin with \"Contains\"")]
    [InlineData("May contain soy\nAlmonds, peanuts", "Contains almonds.", "have peanuts, and")]
    [InlineData("Milk", "Milk. Contains sulfites.", "the statement does not begin with \"Contains\"")]
    [InlineData("Almonds (packed where peanuts are), walnuts", "Contains almonds.", "have walnuts, and")]
    public void AStatementThatDoesNotIsSaid(string ingredients, string allergens, string says) =>
        Assert.Contains(says, Assert.Single(Findings(ingredients, allergens)), StringComparison.Ordinal);

    /// <summary>What a store writes after its statement declares nothing, in its own words or a manufacturer's.</summary>
    [Theory]
    [InlineData(". Bagged in a store that also packs peanuts.")]
    [InlineData(". Peanuts are packed here too.")]
    [InlineData(".Not for anyone with a peanut allergy.")]
    [InlineData(". The store contains peanuts.")]
    [InlineData("\nThe same scoops are used for peanuts")]
    [InlineData("\r\nPeanuts are sold loose in this store")]
    [InlineData("! Peanuts are packed here too.")]
    [InlineData("; peanuts are packed here too.")]
    [InlineData(", bagged in a store that also packs peanuts.")]
    [InlineData(" (our bakery uses peanuts).")]
    [InlineData(" - packed by hand where peanuts are packed")]
    [InlineData(", packed on a line with peanuts")]
    public void WhatComesAfterTheStatementIsNotPartOfIt(string after) =>
        Assert.Contains("the ingredients have peanuts, and the \"Contains\" statement does not name it", Assert.Single(Findings("Almonds, peanuts", $"Contains: Almonds{after}")), StringComparison.Ordinal);

    /// <summary>"Processed with", "made with" and "packed in" are in many ingredient lists, and what comes after them is still food.</summary>
    [Theory]
    [InlineData("Sugar, cocoa processed with alkali, almonds, peanuts")]
    [InlineData("Almonds, cheese made with skim milk, peanuts", "Contains: Almonds, Milk.")]
    [InlineData("Almonds, apples prepared with lemon juice, peanuts")]
    [InlineData("Almonds, olives packed in water, peanuts")]
    [InlineData("Almonds, bacon with no nitrates except that naturally occurring in celery, peanuts")]
    [InlineData("Almonds, turmeric which imparts color, peanuts")]
    public void AnIngredientIsNotTakenForAnAdvisory(string ingredients, string allergens = "Contains: Almonds.") =>
        Assert.Contains("the ingredients have peanuts, and", Assert.Single(Findings(ingredients, allergens)), StringComparison.Ordinal);

    /// <summary>The first word may be the design's, before the value or on the line above it, and bold.</summary>
    [Theory]
    [InlineData("{ingredients}\n<b>Contains:</b> {allergens}")]
    [InlineData("Contains\n{allergens}")]
    [InlineData("{ingredients} Contains {facts.allergens}")]
    public void TheDesignMaySayContains(string design)
    {
        var fields = new Dictionary<string, string> { ["ingredients"] = "Milk", ["allergens"] = "Milk", ["facts.allergens"] = "Milk" };
        Assert.Empty(AllergenStatement.Findings([Zone(design)], Product.FromFields("1", fields)));
    }

    [Fact]
    public void ADesignThatLeavesTheAllergensOffIsSaid()
    {
        Assert.Equal(["this design prints the ingredients and not {allergens}, which this product has"], Findings("Milk", "Contains milk", "{ingredients}"));
        Assert.Empty(Findings("Milk", "None", "{ingredients}"));
        Assert.Empty(Findings("Whey", "Contains milk", "{name} {price}")); // A shelf tag.
    }

    [Fact]
    public void ThePreflightPutsTheProductToReview()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        PreflightRow row = Assert.Single(Preflight.Run(config, station, [Item("Almonds", "Contains: Tree Nuts")], config.FindTemplate("standard")!));
        Assert.Contains(row.Findings, f => f.Contains("name each kind, here almonds (21 U.S.C. 343(w)(2))", StringComparison.Ordinal));
        Assert.Equal(PreflightStatus.Review, row.Status);
    }

    private static LabelRender Label(Action<ZoneSpec, ZoneSpec> change, string allergens = "Contains: Peanuts, Tree Nuts (Almonds), Milk, Soy, Wheat, Egg and Sesame.")
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec template = config.FindTemplate("standard")!;
        ZoneSpec list = template.Zones.Single(z => z.Id == "ingredients");
        list.Text = "Ingredients: {ingredients}";
        list.MaxSize = Length.FromPoints(14);
        ZoneSpec statement = Zone("{allergens}");
        (statement.Face, statement.Regulated, statement.X, statement.Width) = (list.Face, true, list.X, list.Width);
        statement.Height = Length.FromInches(0.3);
        change(list, statement);
        template.Zones.Add(statement); // After the list, so it is drawn second.
        return new LabelRenderer(config).Render(config.FindStation("north")!, template, Item("Peanuts, almonds.", allergens), new DateTime(2026, 12, 26));
    }

    private static ZoneOutcome Of(LabelRender label, string id) => label.Zones.Single(z => z.ZoneId == id);

    /// <summary>The list had room for 14 pt; the statement, in a small box, did not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheIngredientsPrintNoLargerThanTheStatement(bool regulated)
    {
        LabelRender label = Label((list, _) => (list.Regulated, list.MinSize) = (regulated, Length.FromPoints(5)));
        double list = Of(label, "ingredients").Size!.Value.Value;
        double statement = Of(label, "statement").Size!.Value.Value;
        Assert.InRange(statement, 7, 13);
        Assert.InRange(list, statement - 0.3, statement);
    }

    [Fact]
    public void AnAdvisoryLineHoldsNothingToItsSize()
    {
        LabelRender label = Label((_, statement) => statement.MaxSize = Length.FromPoints(9), "May contain milk.");
        Assert.InRange(Of(label, "ingredients").Size!.Value.Value, 13, 14);
    }

    [Fact]
    public void IngredientsThatCannotBeThatSmallAreRefused()
    {
        LabelRender label = Label((list, statement) =>
        {
            (list.Regulated, list.Size) = (false, Length.FromPoints(12));
            (statement.Regulated, statement.Size) = (false, Length.FromPoints(8));
        }, "Contains peanuts.");
        ZoneOutcome list = Of(label, "ingredients");
        Assert.Equal(ZoneStatus.Refused, list.Status);
        Assert.StartsWith("the \"Contains\" statement would be smaller than the ingredients, which it may not be; they would print at 12 pt or more", list.Detail, StringComparison.Ordinal);
        Assert.Contains("21 U.S.C. 343(w)(1)(A)", list.Detail, StringComparison.Ordinal);
        Assert.False(label.Printable);
    }
}
