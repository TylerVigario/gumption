using System.Text.Json.Nodes;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// What a label says at a station that reads Larder's file (D84): the recipe in hand and no
/// other, every statement or none of the label, and nothing that is stopped or not ready.
/// </summary>
public sealed class LarderLabelTests
{
    /// <summary>A package's label with a place for everything: a box for a warning, and a line for what else there is to say.</summary>
    private static TemplateSpec Design(LabelConfig config, Action<TemplateSpec>? change = null)
    {
        TemplateSpec design = DesignStore.Clone(config.FindTemplate("roomy") ?? config.FindTemplate("standard")!);
        ZoneSpec text = config.FindTemplate("standard")!.Zones.Single(z => z.Id == "ingredients");
        design.Id = "larder";
        design.Zones.Clear();
        design.Zones.AddRange(config.FindTemplate("standard")!.Zones.Where(z => z.Id is "name" or "weight" or "price").Select(DesignStore.Clone));
        design.WeightFormats["FW"] = "{netQuantity:upper lb-oz grams}";
        Add("ingredients", 104, 84, "Ingredients: {ingredients}\n{allergens}");
        Add("warning", 194, 72, "{warnings}");
        Add("else", 272, 30, "{statements}");
        Add("packer", 360, 24, "{station.packedBy}");
        design.PackageFront = PackageFront.TryParse("2in x 2in", out PackageFront? front, out _) ? front : null;
        design.Zones.Single(z => z.Id == "warning").BoldFace = new FaceConfig { Family = "Arial", Weight = "Bold", ExpectFile = "arialbd.ttf" };
        design.Zones.Add(new ZoneSpec { Id = "box", Type = ZoneType.Box, X = Length.Parse("8diu"), Y = Length.Parse("191diu"), Width = Length.Parse("272diu"), Height = Length.Parse("78diu"), Stroke = Length.Parse("1diu"), When = "{warnings}" });
        change?.Invoke(design);
        config.Templates.RemoveAll(t => t.Id == design.Id);
        config.Templates.Add(design);
        config.ResolveStocks();
        return design;

        void Add(string id, int y, int height, string says)
        {
            ZoneSpec zone = DesignStore.Clone(text);
            zone.Id = id;
            zone.Text = says;
            zone.Y = Length.Parse($"{y}diu");
            zone.Height = Length.Parse($"{height}diu");
            design.Zones.Add(zone);
        }
    }

    private static ZoneSpec Zone(TemplateSpec design, string id) => design.Zones.Single(z => z.Id == id);

    private static LabelRender Render(LarderStore store, string code, DateTime? day = null, string? recipe = null, Action<TemplateSpec>? design = null, bool asked = true)
    {
        Dictionary<string, string> answers = new(StringComparer.OrdinalIgnoreCase);
        if (recipe is not null)
        {
            answers[RecipeQuestion.Question.Label] = recipe;
        }

        return new LabelRenderer(store.Config).Render(store.Station, Design(store.Config, design), store.Product(code), day ?? LarderStore.Day, rasterize: false, answers: asked ? answers : null);
    }

    private static string? Text(LabelRender label, string zone) => label.Zones.Single(z => z.ZoneId == zone).Text;

    [Fact]
    public void ALabelSaysWhatTheFileHas()
    {
        using var store = new LarderStore();

        LabelRender label = Render(store, "1001");

        Assert.Null(label.WhyNotPrintable);
        Assert.Equal("Roasted and salted almonds", Text(label, "name"));
        Assert.Equal("Ingredients: Almonds, salt.\nContains: Almonds.\nMade on equipment that also handles peanuts.", Text(label, "ingredients"));
        Assert.Equal("Store in a cool, dry place.", Text(label, "else"));
        Assert.Equal(ZoneStatus.Hidden, label.Zones.Single(z => z.ZoneId == "warning").Status);
        Assert.Equal("example:roasted-almonds 1", label.Product.OfLarder!.Written);
        Assert.Empty(Preflight.Findings(label, ownDesign: false));
    }

    /// <summary>The screens go on showing the register's name, which is how staff know it.</summary>
    [Fact]
    public void TheListKeepsItsOwnName()
    {
        using var store = new LarderStore();

        Assert.Equal("ALMONDS RSTD 8OZ", store.Product("1001").Name);
    }

    // ---- whose words ----

    /// <summary>Words of the product list, its rules or the item values never print beside Larder's, or in place of them.</summary>
    [Fact]
    public void NoOtherSourcesWordsPrint()
    {
        using var store = new LarderStore(items: "code,name,price,uom,net_wt,said\n1001,ALMONDS,7.99,FW,8,FROM THE LIST\n1010,COFFEE,12.99,FW,12,FROM THE LIST\n");
        foreach (string field in new[] { "ingredients", "allergens", "warnings", "statements", "claims" })
        {
            store.Station.Products.Columns[field] = "said";
        }

        store.Station.Products.Rules.Add(new ItemRule { Step = RuleStep.Replace, From = "name", Into = "allergens", Pattern = "^.*$", With = "FROM A RULE" });
        string values = Path.Combine(store.Folder, "values.csv");
        File.WriteAllText(values, "itemNumber,ingredients,warnings\n1001,FROM THE VALUES,FROM THE VALUES\n1010,FROM THE VALUES,FROM THE VALUES\n");
        store.Station.Products.ItemValues = values;

        ProductLoadResult read = store.Load();
        foreach (string code in new[] { "1001", "1010" })
        {
            Assert.DoesNotContain("FROM", Render(store, code, design: d => Zone(d, "else").Text = "{statements}\n{claims}").Words, StringComparison.Ordinal);
        }

        Assert.Contains(read.Problems, p => p == "item values: ingredients, warnings are not used at this station, whose labels say what Larder's file has");
    }

    [Fact]
    public void AColumnOfATableIsRefusedAndNeverBlank()
    {
        using var store = new LarderStore();

        Assert.Equal("this design prints {facts.size}, a column of a facts table, and Larder's file has none",
            Render(store, "1001", design: d => Zone(d, "else").Text = "{statements}\n{facts.size}").WhyNotPrintable);
        Assert.Null(Render(store, "1001", design: d => Zone(d, "ingredients").Text = "Ingredients: {facts.ingredients}\n{facts.allergens}").WhyNotPrintable);
    }

    // ---- the item ----

    [Fact]
    public void AnItemThatIsNotThereOrIsNoFoodSaysWhich()
    {
        using var store = new LarderStore();

        Assert.Equal("Larder's file does not list this item (it is for Example Market, North Street)", Render(store, "9999").WhyNotPrintable);
        Assert.Equal("Larder's file has this item as no food, and this design prints what it says of one", Render(store, "0012").WhyNotPrintable);

        // A design that says nothing of a food prints a gift card's own name.
        LabelRender card = Render(store, "0012", design: d => d.Zones.RemoveAll(z => z.Id is "ingredients" or "warning" or "box" or "else"));
        Assert.Null(card.WhyNotPrintable);
        Assert.Equal("GIFT CARD", Text(card, "name"));
    }

    [Theory]
    [InlineData("2027-01-31", "Potato chips")]
    [InlineData("2027-02-01", "the name on the front is not ready: Nobody has approved the name on the front.")]
    public void AnItemIsWhatItIsOnItsDay(string day, string says)
    {
        using var store = new LarderStore();

        LabelRender label = Render(store, "1009", DateTime.Parse(day));

        Assert.Equal(says, label.WhyNotPrintable ?? Text(label, "name"));
    }

    [Fact]
    public void AnItemThatHasNotBegunSaysSo()
    {
        using var store = new LarderStore(f => f.Item("1001")["from"] = "2027-03-01");

        Assert.Equal("Larder's file has nothing for this item before 2027-03-01", Render(store, "1001").WhyNotPrintable);
    }

    // ---- stops ----

    [Theory]
    [InlineData("""{"versions": [1]}""", true)]
    [InlineData("""{"versions": "all"}""", true)]
    [InlineData("""{"versions": "most"}""", true)] // not known, so every one
    [InlineData("""{"versions": [2]}""", false)]
    [InlineData("""{"versions": [1], "since": "2030-01-01"}""", true)] // since is only for staff to read
    public void AStopRefusesWhatItCoversWhateverIsReady(string stop, bool stops)
    {
        using var store = new LarderStore(f =>
        {
            JsonObject given = JsonNode.Parse(stop)!.AsObject();
            f.Of("roasted-almonds")["stops"] = new JsonArray(new JsonObject
            {
                ["reason"] = "Recalled by the maker.",
                ["since"] = (string?)given["since"] ?? "2027-01-19",
                ["versions"] = given["versions"]!.DeepClone(),
                ["shelfTags"] = "refused",
            });
        });

        string? why = Render(store, "1001").WhyNotPrintable;

        Assert.Equal(stops, why is not null);
        Assert.Equal(stops, why?.EndsWith(": Recalled by the maker.", StringComparison.Ordinal) == true);
    }

    [Theory]
    [InlineData("refused", "all", true)]
    [InlineData("allowed", "all", false)]
    [InlineData("perhaps", "all", true)]
    [InlineData("refused", "1", false)] // the shelf may hold the other recipe
    public void AStopRefusesAShelfTagUnlessItSaysNot(string tags, string versions, bool stops)
    {
        using var store = new LarderStore(f => f.Of("trail-mix")["stops"] = new JsonArray(new JsonObject
        {
            ["reason"] = "Recalled.",
            ["since"] = "2027-01-19",
            ["versions"] = versions == "all" ? "all" : new JsonArray(1),
            ["shelfTags"] = tags,
        }));

        LabelRender tag = Render(store, "1005", design: Tag);

        Assert.Equal(stops ? "stopped since 2027-01-19: Recalled." : null, tag.WhyNotPrintable);
    }

    private static void Tag(TemplateSpec design) => design.Zones.RemoveAll(z => z.Id is not ("name" or "price"));

    /// <summary>A tag has the register's name and price, so nothing of a food waits for approval or asks for a recipe.</summary>
    [Theory]
    [InlineData("1005", "TRAIL MIX CHOC")]
    [InlineData("1011", "WALNUTS")]
    [InlineData("9999", "NEW THING")]
    [InlineData("0012", "GIFT CARD")]
    public void AShelfTagIsTheRegisters(string code, string name)
    {
        using var store = new LarderStore();

        LabelRender tag = Render(store, code, design: Tag);

        Assert.Null(tag.WhyNotPrintable);
        Assert.Equal(name, Text(tag, "name"));
        Assert.Empty(RecipeQuestion.Choices(store.Product(code), store.Config.FindTemplate("larder")!, LarderStore.Day));
    }

    // ---- which recipe ----

    [Fact]
    public void StaffSayWhichRecipeIsInHandAndNoneIsTaken()
    {
        using var store = new LarderStore();
        Product mix = store.Product("1005");
        TemplateSpec design = Design(store.Config);

        IReadOnlyList<RecipeChoice> choices = RecipeQuestion.Choices(mix, design, LarderStore.Day);

        Assert.Equal(["Recipe 1, from Jun 1, 2025. Stock made before recipe 2.", "Recipe 2, from Jan 10, 2027. Has almonds in place of cashews. Best by 2027-10-01 or later."], choices.Select(c => c.ToString()));
        Assert.Equal(RecipeQuestion.Question, CounterQuestions.For(design, new FieldContext(mix, store.Station, design, LarderStore.Day))[0]);
        Assert.Equal("Which recipe is not chosen", Render(store, "1005").WhyNotPrintable);
        Assert.Equal("Which recipe is not chosen", Assert.Single(CounterQuestions.Waiting([RecipeQuestion.Question], new Dictionary<string, string>(), 1)));

        LabelRender old = Render(store, "1005", recipe: "1");
        Assert.Null(old.WhyNotPrintable);
        Assert.Contains("cashews", Text(old, "ingredients"), StringComparison.Ordinal);
        Assert.Equal("example:trail-mix 1", old.Product.OfLarder!.Written);

        LabelRender @new = Render(store, "1005", recipe: "2");
        Assert.Equal(
        [
            "the statements are not ready: Nobody has checked the ingredients against the new sheet.",
            "the statements are not ready: Nobody has confirmed whether it is bioengineered. It has corn syrup, so it is presumed to be.",
            "the statements are not ready: Nobody has confirmed that the list of allergens is whole.",
        ], @new.Holds);
        Assert.DoesNotContain("cashews", @new.Words, StringComparison.Ordinal);

        Assert.Equal("Larder's file no longer has recipe 7 of this food: choose which is in hand", Render(store, "1005", recipe: "7").WhyNotPrintable);
    }

    [Theory]
    [InlineData("2027-01-09", 0)] // the new recipe has not begun
    [InlineData("2027-01-10", 2)]
    public void OnlyRecipesThatHaveBegunAreAskedAbout(string day, int choices)
    {
        using var store = new LarderStore();

        Assert.Equal(choices, RecipeQuestion.Choices(store.Product("1005"), Design(store.Config), DateTime.Parse(day)).Count);
    }

    [Fact]
    public void AnItemOfOneRecipeIsNeverAnothers()
    {
        using var store = new LarderStore();

        LabelRender label = Render(store, "1006");
        Assert.Null(label.WhyNotPrintable);
        Assert.Equal(1, label.Product.OfLarder!.Recipe!.Version);

        store.Write(f => f.Item("1006")["version"] = 9);
        Assert.Equal("Larder's file has this item as recipe 9, and does not have that recipe", Render(store, "1006").WhyNotPrintable);
    }

    /// <summary>Nobody knows the day, so it may be on hand on any.</summary>
    [Fact]
    public void ARecipeWithNoKnownDayIsAskedAbout()
    {
        using var store = new LarderStore(f => f.Of("cherry-chews")["stops"] = new JsonArray());

        Assert.Equal(["Recipe 1, the older one", "Recipe 2, first day not known"],
            RecipeQuestion.Choices(store.Product("1008"), Design(store.Config), new DateTime(2020, 1, 1)).Select(c => c.Title));
    }

    /// <summary>The recipe before a correction was wrong and is not in the file, so nothing of the food prints before its day.</summary>
    [Fact]
    public void BeforeACorrectionNothingPrints()
    {
        using var store = new LarderStore();

        Assert.Null(Render(store, "1007").WhyNotPrintable);
        Assert.Equal("Larder's file has no recipe of this food before 2026-11-20", Render(store, "1007", new DateTime(2026, 11, 1)).WhyNotPrintable);
    }

    // ---- the parts ----

    /// <summary>A label waits for the parts its design prints, and for no other.</summary>
    [Fact]
    public void EachPartIsWaitedForWhereItPrints()
    {
        using var store = new LarderStore();

        Assert.Equal(["the name on the front is not ready: Nobody has approved the name on the front."], Render(store, "1011").Holds);
        Assert.Null(Render(store, "1011", design: d => d.Zones.RemoveAll(z => z.Id == "name")).WhyNotPrintable);
        Assert.Null(Render(store, "1005", recipe: "2", design: d => d.Zones.RemoveAll(z => z.Id is "ingredients" or "warning" or "box" or "else")).WhyNotPrintable);
    }

    [Fact]
    public void AStateItDoesNotKnowIsNotReady()
    {
        using var store = new LarderStore(f => f.Version("roasted-almonds")["statements"]!["state"] = "provisional");

        Assert.Equal("the statements are not ready: Larder has it as \"provisional\", and does not say why.", Render(store, "1001").WhyNotPrintable);
    }

    /// <summary>What nobody approved does not show in the preview of a label that waits either, where it would look like Larder's.</summary>
    [Fact]
    public void TheListsWordsAreNotShownInPlaceOfOnesThatAreNotReady()
    {
        using var store = new LarderStore(
            f => f.Version("roasted-almonds")["statements"] = new JsonObject { ["state"] = "not_ready", ["reasons"] = new JsonArray(new JsonObject { ["code"] = "not_approved", ["says"] = "Nobody has approved it yet." }) },
            items: "code,name,price,uom,net_wt,said\n1001,ALMONDS,7.99,FW,8,FROM THE LIST\n");
        store.Station.Products.Columns["ingredients"] = "said";

        LabelRender label = Render(store, "1001");

        Assert.Equal("the statements are not ready: Nobody has approved it yet.", Assert.Single(label.Holds));
        Assert.DoesNotContain("FROM", label.Words, StringComparison.Ordinal);
        Assert.Empty(label.Problems); // said once, and not again as ingredients that nobody recorded
    }

    [Fact]
    public void WithNoWholeFileNoLabelPrints()
    {
        using var store = new LarderStore();
        Product almonds = store.Product("1001");
        almonds.Larder = almonds.Larder! with { File = null };

        Assert.Contains("no whole file from Larder could be read, so what this label may say is not known",
            LarderLabel.For(almonds, Design(store.Config), LarderStore.Day, null).Holds);
    }

    [Fact]
    public void AFoodThatNeedsNoIngredientsPrintsWithoutThem()
    {
        using var store = new LarderStore();

        LabelRender label = Render(store, "1010");

        Assert.Null(label.WhyNotPrintable);
        Assert.Equal(ZoneStatus.Hidden, label.Zones.Single(z => z.ZoneId == "ingredients").Status);
        Assert.Equal("yes", label.Product.Get("noIngredientList")); // for a condition that asks
        Assert.Empty(Preflight.Findings(label, ownDesign: false));
    }

    [Fact]
    public void APanelIsRefusedUntilOneCanBeDrawn()
    {
        using var store = new LarderStore();

        LabelRender label = Render(store, "1001", design: d => d.Zones.Add(new ZoneSpec
        {
            Id = "panel", Type = ZoneType.NutritionFacts, Panel = "facts.panel", X = Length.Zero, Y = Length.Parse("360diu"), Width = Length.Parse("1in"), Height = Length.Parse("1in"),
        }));

        Assert.Contains("this design prints a Nutrition Facts panel, and this version of Gumption does not draw one from Larder's file yet", label.Holds);
    }

    /// <summary>A design shared by stations of both kinds prints at each: Larder's own fields are empty where there is no file of its.</summary>
    [Fact]
    public void AtAStationWithATableLardersFieldsAreEmpty()
    {
        using var store = new LarderStore();
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = Design(config, d => Zone(d, "else").Text = "{statements}\n{claims}\n{statement:storage}");

        LabelRender label = new LabelRenderer(config).Render(station, design, Fixture.Products(station.Id).Single(p => p.Code == "100001"), LarderStore.Day, rasterize: false);

        Assert.Null(label.WhyNotPrintable);
        Assert.Equal(ZoneStatus.Hidden, label.Zones.Single(z => z.ZoneId == "else").Status);
    }

    // ---- every statement, where and how it has to be ----

    [Theory]
    [InlineData("else", "1001", "this design has no {statements}, so the label would leave out \"Store in a cool, dry place.\"")]
    [InlineData("ingredients", "1001", "this design has no {ingredients}, so the label would leave out \"Almonds, salt.\"")]
    public void AStatementWithNoPlaceRefusesTheLabelByName(string without, string code, string why)
    {
        using var store = new LarderStore();

        Assert.Contains(why, Render(store, code, design: d => d.Zones.RemoveAll(z => z.Id == without)).Holds);
    }

    /// <summary>With no place for either, the field named is the one that gives the warning an element of its own.</summary>
    [Fact]
    public void AWarningWithNoPlaceNamesTheFieldOfItsOwn()
    {
        using var store = new LarderStore();

        Assert.Contains(Render(store, "1006", design: d => d.Zones.RemoveAll(z => z.Id is "warning" or "else")).Holds,
            h => h.StartsWith("this design has no {warnings}, so the label would leave out \"WARNING: ", StringComparison.Ordinal));
    }

    /// <summary>A kind nobody had heard of when this was written prints like any other.</summary>
    [Fact]
    public void AStatementOfAnUnknownKindPrints()
    {
        using var store = new LarderStore(f => f.Version("roasted-almonds")["statements"]!["statements"]!.AsArray()
            .Add(new JsonObject { ["kind"] = "moon_phase", ["statement"] = new JsonObject { ["words"] = "Packed at a full moon." } }));

        Assert.Equal("Store in a cool, dry place.\nPacked at a full moon.", Text(Render(store, "1001"), "else"));
        LabelRender apart = Render(store, "1001", design: d => Zone(d, "packer").Text = "{statement:moon_phase}");
        Assert.Equal(("Store in a cool, dry place.", "Packed at a full moon."), (Text(apart, "else"), Text(apart, "packer")));
    }

    /// <summary>A condition that leaves the element off would leave the statement off without a word.</summary>
    /// <remarks>A condition asks whether the label has a statement, whichever field prints it.</remarks>
    [Fact]
    public void AConditionMayNotLeaveAStatementOff()
    {
        using var store = new LarderStore();

        Assert.Equal("else: its condition leaves it off, so the label would leave out \"Store in a cool, dry place.\"",
            Render(store, "1001", design: d => Zone(d, "else").When = "{count}").WhyNotPrintable);
        Assert.Null(Render(store, "1001", design: d => Zone(d, "else").When = "{statement:storage}").WhyNotPrintable);

        LabelRender warning = Render(store, "1006", design: d => Zone(d, "warning").Text = "{statement:us-ca-prop65}");
        Assert.Equal(ZoneStatus.Drawn, warning.Zones.Single(z => z.ZoneId == "box").Status);
        Assert.Empty(Preflight.Findings(warning, ownDesign: false)); // and it is not said to be left off
    }

    [Fact]
    public void AWarningIsBoldWhereItHasToBeAndBoxed()
    {
        using var store = new LarderStore();

        LabelRender label = Render(store, "1006");

        Assert.Null(label.WhyNotPrintable);
        Assert.StartsWith("WARNING: Consuming this product", Text(label, "warning"), StringComparison.Ordinal);
        Assert.Empty(Preflight.Findings(label, ownDesign: false));

        // Its bold is added, never a tag in its words, and not twice where the design has it all bold.
        var context = new FieldContext(label.Product, label.Station, label.Template, label.PackDate);
        Assert.Equal([new TextSpan(0, 8)], BoldRuns.Split(FieldFormatter.ExpandText("{warnings}", context)).Bold);
        Assert.Equal([new TextSpan(0, Text(label, "warning")!.Length)], BoldRuns.Split(FieldFormatter.ExpandText("<b>{warnings}</b>", context)).Bold);

        Assert.Contains("no face to print it in", Render(store, "1006", design: d => Zone(d, "warning").BoldFace = null).WhyNotPrintable, StringComparison.Ordinal);
        Assert.Contains(Preflight.Findings(Render(store, "1006", design: d => d.Zones.RemoveAll(z => z.Id == "box")), false), f => f.Contains("enclosed in a box", StringComparison.Ordinal));
    }

    [Fact]
    public void AStatementInABoxHasItToItself()
    {
        using var store = new LarderStore();

        Assert.Contains("a statement that must be in a box by itself shares this element, so give it one of its own, with {warnings}",
            Render(store, "1006", design: d => d.Zones.RemoveAll(z => z.Id == "warning")).WhyNotPrintable, StringComparison.Ordinal);
        Assert.Contains("warning: a statement that must be in a box by itself shares this element, so give it one of its own, with {statement:us-ca-prop65}",
            Render(store, "1006", design: d => Zone(d, "warning").Text = "Note: {warnings}").WhyNotPrintable, StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherBoxedStatementIsHeldToItsBoxToo()
    {
        using var store = new LarderStore(f => f.Version("roasted-almonds")["statements"]!["statements"]!.AsArray().Add(new JsonObject
        {
            ["kind"] = "safe_handling", ["statement"] = new JsonObject { ["words"] = "Keep refrigerated.", ["boxed"] = true },
        }));

        Assert.Empty(Preflight.Findings(Render(store, "1001"), false));
        Assert.Contains("warning: this statement is to be in a box with nothing else in it: draw a box element, with an outline, around this one",
            Preflight.Findings(Render(store, "1001", design: d => d.Zones.RemoveAll(z => z.Id == "box")), false));
    }

    [Fact]
    public void WhatGoesBesideTheNameOrAClaimIsAlwaysThere()
    {
        using var store = new LarderStore(f => f.Of("cherry-chews")["stops"] = new JsonArray());

        LabelRender chews = Render(store, "1008", recipe: "1");
        Assert.Equal("Cherry chews\nArtificially flavored", Text(chews, "name"));
        Assert.Equal("Cherry chews", chews.Product.Name);

        LabelRender mints = Render(store, "1007", design: d => Zone(d, "else").Text = "{statements}\n{claims}");
        Assert.Equal(("Mints", "Excess consumption may have a laxative effect.\nSugar free\nNot a low calorie food"), (Text(mints, "name"), Text(mints, "else")));
    }

    /// <summary>A claim is the label's to make or not, so a design without one says nothing.</summary>
    [Fact]
    public void AClaimLeftOffIsNoFinding()
    {
        using var store = new LarderStore();

        Assert.Empty(Preflight.Findings(Render(store, "1007"), false));
    }

    // ---- where ----

    [Theory]
    [InlineData("0diu", "0diu", true)] // over one another
    [InlineData("100diu", "0diu", true)]
    [InlineData("0diu", "60diu", true)] // a gap with nothing in it
    [InlineData("100diu", "20diu", false)] // corner to corner
    public void ElementsAreBesideEachOtherAcrossASide(string x, string y, bool beside)
    {
        static ZoneSpec At(string x, string y) => new() { Id = x + y, X = Length.Parse(x), Y = Length.Parse(y), Width = Length.Parse("100diu"), Height = Length.Parse("20diu") };
        ZoneSpec one = At("0diu", "0diu"), other = At(x, y);

        Assert.Equal(beside, StatementPlace.AreBeside(one, other, [one, other]));
    }

    [Fact]
    public void AnAllergenStatementAwayFromTheIngredientsIsAFinding()
    {
        using var store = new LarderStore();
        static void Apart(TemplateSpec d)
        {
            Zone(d, "ingredients").Text = "Ingredients: {ingredients}";
            Zone(d, "packer").Text = "{allergens}";
            Zone(d, "packer").Height = Length.Parse("60diu");
        }

        Assert.Null(Render(store, "1001", design: Apart).WhyNotPrintable);
        Assert.Contains("packer: this statement is to come right after the ingredients or beside them, with nothing between",
            Preflight.Findings(Render(store, "1001", design: Apart), false));
        Assert.DoesNotContain(Preflight.Findings(Render(store, "1001", design: d =>
        {
            Apart(d);
            Zone(d, "packer").Y = Length.Parse("189diu");
            d.Zones.Single(z => z.Id == "else").Y = Length.Parse("288diu");
        }), false), f => f.Contains("right after the ingredients", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, "1in", false)] // the front, as its net quantity says
    [InlineData(false, "284diu", false)] // right under the company
    [InlineData(false, "3.6in", true)]
    public void ABioengineeredStatementIsOnTheFrontOrBesideTheCompany(bool weight, string y, bool finding)
    {
        using var store = new LarderStore(f => f.Of("cherry-chews")["stops"] = new JsonArray());

        LabelRender label = Render(store, "1008", recipe: "1", design: d =>
        {
            d.Zones.RemoveAll(z => z.Id is "warning" or "box" || (z.Id == "weight" && !weight));
            Zone(d, "packer").Y = Length.Parse("255diu");
            Zone(d, "else").Y = Length.Parse(y);
        });

        Assert.Null(label.WhyNotPrintable);
        Assert.Equal(finding, Preflight.Findings(label, false).Any(f => f.StartsWith("else: this statement is to be on the front of the package, or right beside the company's name and address", StringComparison.Ordinal)));
    }

    [Fact]
    public void APlaceItDoesNotKnowIsSaid()
    {
        using var store = new LarderStore(f => f.Version("roasted-almonds")["statements"]!["statements"]![3]!["statement"]!["place"] = "under_the_lid");

        Assert.Contains("else: Larder says this statement is to be \"under_the_lid\", which this version of Gumption does not know: check where it prints",
            Preflight.Findings(Render(store, "1001"), false));
    }

    // ---- what Larder settled, and what nobody has ----

    /// <summary>Peanut oil somebody looked into in Larder is not asked about again, and any other is.</summary>
    [Fact]
    public void WordsLarderClearedAreNotAskedAbout()
    {
        void Declares(JsonNode f) => f.Version("potato-chips")["statements"]!["statements"]![1]!["statement"]!["words"] = "Contains: Milk.";
        using var store = new LarderStore(Declares);

        Assert.DoesNotContain(Preflight.Findings(Render(store, "1004"), false), f => f.StartsWith("allergens:", StringComparison.Ordinal));

        store.Write(f =>
        {
            Declares(f);
            f.Version("potato-chips")["statements"]!["cleared"] = new JsonArray();
        });
        Assert.Contains(Preflight.Findings(Render(store, "1004"), false), f => f.Contains("the ingredients have \"peanut oil\"", StringComparison.Ordinal));
    }

    [Fact]
    public void ARuleNobodyHasAnsweredIsToldAndStopsNothing()
    {
        using var store = new LarderStore();

        LabelRender label = Render(store, "1004");

        Assert.Null(label.WhyNotPrintable);
        Assert.Equal(
        [
            "nobody has said in Larder whether us-ca-prop65 asks for a statement on this label",
        ], Preflight.Findings(label, false));

        // Nor is an answer it does not know one.
        store.Write(f => f.Version("potato-chips")["statements"]!["disclosures"]![1]!["needed"] = "perhaps");
        Assert.Single(Preflight.Findings(Render(store, "1004"), false));
    }

    // ---- the check of every product ----

    [Fact]
    public void AProductIsStoppedOnlyWhereEveryRecipeIs()
    {
        using var store = new LarderStore();
        TemplateSpec design = Design(store.Config);

        PreflightRow[] rows = [.. Preflight.Run(store.Config, store.Station, store.Load().Products, design, LarderStore.Day)];

        PreflightRow mix = rows.Single(r => r.Product.Code == "1005");
        Assert.Equal((PreflightStatus.Review, 0), (mix.Status, mix.Stops.Count));
        Assert.Equal("recipe 2: the statements are not ready: Nobody has checked the ingredients against the new sheet.", mix.Findings[0]);
        Assert.Equal(4, mix.Needs.Count(n => n.ZoneId is "name" or "ingredients" or "warning" or "weight"));

        PreflightRow chews = rows.Single(r => r.Product.Code == "1008");
        Assert.Equal(PreflightStatus.Blocked, chews.Status);
        Assert.Contains("recipe 1: stopped since 2027-01-02: Has a color that this store no longer sells.", chews.Stops);
        Assert.Contains("recipe 2: the name on the front is not ready: The sheet says \"fat free\", and nobody has confirmed it.", chews.Stops);

        Assert.Equal(["1001", "1006", "1007", "1010"], rows.Where(r => r.Status == PreflightStatus.Ok).Select(r => r.Product.Code));
    }

    /// <summary>A design is shown with a recipe that prints, where there is one.</summary>
    [Fact]
    public void ADesignIsShownWithARecipeThatPrints()
    {
        using var store = new LarderStore();

        Assert.Equal("1", CounterQuestions.StandIns(Design(store.Config), store.Product("1005"), LarderStore.Day)["which recipe"]);
        Assert.DoesNotContain("Which recipe", CounterQuestions.StandIns(Design(store.Config), store.Product("1001"), LarderStore.Day).Keys);
    }

    // ---- the record ----

    [Fact]
    public void ThePrintLogKeepsWhichRecipeItWas()
    {
        using var store = new LarderStore();
        string path = Path.Combine(store.Folder, "log.csv");
        File.WriteAllText(path, "time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price,size\n2027-01-02T08:00:00,north,1,Old,standard,1,true,,,2027-01-02,,,,\n");
        var log = new PrintLog(path);

        log.Append(store.Station, Render(store, "1005", recipe: "1"), 3, new PrintOutcome(true, "sent"));
        log.Append(store.Station, Render(store, "1005", design: Tag), 1, new PrintOutcome(true, "sent"));

        CsvTable table = CsvTable.Parse(File.ReadAllText(path));
        Assert.Equal(["", "example:trail-mix 1", ""], table.Rows.Select(r => table.Get(r, "recipe")));
        PrintedLabel printed = log.Recent("north", 5)[1];
        Assert.Equal("Which recipe: 1", printed.Entered);
        Assert.Equal("1", CounterQuestions.Read(printed.Entered, [RecipeQuestion.Question])["Which recipe"]);
    }

    // ---- the design ----

    [Theory]
    [InlineData("{statement}", "does not say which")]
    [InlineData("{statement: }", "does not say which")]
    [InlineData("{statement:ingredients}", "use {ingredients}")]
    [InlineData("{statement:Contains}", "use {allergens}")]
    [InlineData("{statement:storage}", null)]
    [InlineData("{statements}", null)]
    public void AStatementNamedWronglyIsAnErrorInTheDesign(string text, string? problem)
    {
        using var store = new LarderStore();
        TemplateSpec design = Design(store.Config, d => Zone(d, "else").Text = text);

        ConfigIssue[] issues = [.. ConfigLoader.Validate(store.Config).Where(i => i.Where.Contains("zones[else]", StringComparison.Ordinal))];

        Assert.Equal(problem is null ? 0 : 1, issues.Length);
        Assert.Contains(problem ?? string.Empty, issues.FirstOrDefault()?.Message ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>A station that reads a table prints nothing for a field that is Larder's, and asks nothing.</summary>
    [Fact]
    public void AStationWithATableIsAsItWas()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        TemplateSpec design = Design(config);
        Product almonds = ProductLoader.Load(config, station).Products[0];

        LabelRender label = new LabelRenderer(config).Render(station, design, almonds, LarderStore.Day, rasterize: false);

        Assert.Null(label.Product.OfLarder);
        Assert.Equal(ZoneStatus.Hidden, label.Zones.Single(z => z.ZoneId == "else").Status);
        Assert.Empty(RecipeQuestion.Choices(almonds, design, LarderStore.Day));
    }
}
