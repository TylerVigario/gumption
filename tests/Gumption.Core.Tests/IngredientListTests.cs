using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>A label that would print ingredients is refused while none are recorded, unless its product says it needs no list (D66).</summary>
public sealed class IngredientListTests
{
    private const string Reason = "ingredients: no ingredients recorded, so the label would read as if the product had none: ";
    private const string OrNone = ". If it needs no ingredient list, give it noIngredientList yes in the item values";

    private static Product Tin(string? none = null, string? ingredients = null, string? ounces = null)
    {
        var fields = new Dictionary<string, string> { ["name"] = "Gift Tin", ["price"] = "19.99", ["fixedWeight"] = ounces ?? "8" };
        if (none is not null)
        {
            fields["noIngredientList"] = none;
        }

        if (ingredients is not null)
        {
            fields["ingredients"] = ingredients;
        }

        return Product.FromFields("100009", fields);
    }

    private static PreflightRow Row(Product product, string design = "standard", Action<TemplateSpec>? change = null)
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec template = config.FindTemplate(design)!;
        change?.Invoke(template);
        return Assert.Single(Preflight.Run(config, config.FindStation("north")!, [product], template));
    }

    private static ZoneSpec Ingredients(TemplateSpec template) => template.Zones.Single(z => z.Id == "ingredients");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("no")]
    public void ALabelWithNoIngredientsRecordedIsRefused(string? none)
    {
        PreflightRow row = Row(Tin(none));
        Assert.Equal(PreflightStatus.Blocked, row.Status);
        Assert.Equal([$"{Reason}give them in the product list or the item values{OrNone}"], row.Stops);
        Assert.Equal("ingredients: no ingredients recorded", Preflight.Brief(row.Stops[0]));
        Assert.DoesNotContain("no ingredients", row.Findings); // Said once, by what stops it.
    }

    /// <summary>Only the ingredients are answered: a food of one ingredient still has its allergens to say, and a blank there is still to review.</summary>
    [Theory]
    [InlineData("yes")]
    [InlineData(" Yes ")]
    public void OneSaidToNeedNoListPrints(string none)
    {
        PreflightRow row = Row(Tin(none));
        Assert.Equal(PreflightStatus.Review, row.Status);
        Assert.DoesNotContain(row.Findings, f => f.Contains("ingredient", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("no allergens", row.Findings);
    }

    [Fact]
    public void AnAnswerThatIsNeitherIsRefusedOnlyWhereItIsNeeded()
    {
        Assert.Equal(["ingredients: no ingredients recorded, and noIngredientList is \"n/a\": yes or no"], Row(Tin("n/a")).Stops);
        Assert.Empty(Row(Tin("n/a", ingredients: "Almonds.")).Stops);
    }

    /// <summary>Ingredients that are there print, whatever is said of needing them: nothing recorded is left off a label.</summary>
    [Fact]
    public void IngredientsThatAreThereAlwaysPrint()
    {
        LabelConfig config = Fixture.Load();
        LabelRender render = new LabelRenderer(config).Render(config.FindStation("north")!, config.FindTemplate("standard")!, Tin("yes", ingredients: "Almonds."), new DateTime(2026, 12, 30), rasterize: false);
        Assert.True(render.Printable, render.WhyNotPrintable);
        Assert.Contains("Ingredients: Almonds.", render.Words, StringComparison.Ordinal);
    }

    /// <summary>A shelf tag prints no ingredients and lacks none, even for a product with no facts, which D20 held whatever the design.</summary>
    [Fact]
    public void ADesignThatPrintsNoIngredientsIsNotStopped()
    {
        (LabelConfig config, StationProfile south, IReadOnlyList<Product> products) = South(
            keys: "site,code,product\r\n", facts: "product,version,status,ingredients,none\r\n", items: "code,name,price,net_wt\r\n100001,Unlinked Mix,8.49,7\r\n");
        Assert.Equal(PreflightStatus.Blocked, Preflight.Run(config, south, products).Single().Status);

        config.FindTemplate("standard")!.Zones.RemoveAll(z => z.Id == "ingredients");
        PreflightRow tag = Preflight.Run(config, south, products).Single();
        Assert.Empty(tag.Stops);
        Assert.Contains("no ingredients", tag.Findings);
    }

    /// <summary>A condition that is the ingredients themselves would hide the gap; one of the design's own that leaves them off is the design's to make.</summary>
    [Theory]
    [InlineData("{ingredients}", true)]
    [InlineData("{facts.ingredients}", true)]
    [InlineData("{name}", true)]
    [InlineData("{isFood}", false)]
    public void AConditionThatHidesTheGapDoesNotLetItPass(string when, bool refused)
    {
        PreflightRow row = Row(Tin(), change: t => Ingredients(t).When = when);
        Assert.Equal(refused, row.Status == PreflightStatus.Blocked);
    }

    [Fact]
    public void AFactsColumnNamedByTheDesignIsReadTheSame()
    {
        static void Named(TemplateSpec t) => Ingredients(t).Text = "Ingredients: {facts.ingredients}";
        Assert.StartsWith(Reason, Assert.Single(Row(Tin(), change: Named).Stops), StringComparison.Ordinal);

        Product linked = Fixture.Products("north").Single(p => p.Code == "100001");
        Assert.Empty(Row(linked, change: Named).Stops);
    }

    /// <summary>What to do differs by what is missing: a link to facts, or the ingredients in them (D20).</summary>
    [Fact]
    public void WhereTheyGoIsSaidForWhatIsMissing()
    {
        (LabelConfig config, StationProfile south, IReadOnlyList<Product> products) = South(
            keys: "site,code,product\r\nsouth,100002,new-mix\r\nsouth,100003,gift-tin\r\nsouth,100004,almonds\r\n",
            facts: "product,version,status,ingredients,none\r\nnew-mix,1,current,,\r\ngift-tin,1,current,,yes\r\nalmonds,1,current,Almonds.,\r\n",
            items: "code,name,price,net_wt\r\n100001,Unlinked Mix,8.49,7\r\n100002,New Mix,8.49,7\r\n100003,Gift Tin,19.99,7\r\n100004,Almonds,8.49,7\r\n");

        string[][] stops = [.. Preflight.Run(config, south, products).Select(r => r.Stops.ToArray())];

        Assert.Equal([$"{Reason}it has no facts, so give south's code a row in the keys file naming its product, or give its ingredients in the item values{OrNone}"], stops[0]);
        Assert.Equal([$"{Reason}its facts, new-mix, have none, so give them there or in the item values{OrNone}"], stops[1]);
        Assert.Empty(stops[2]);
        Assert.Empty(stops[3]);
    }

    /// <summary>A site can say it of a whole kind of product, as with any other field (D17).</summary>
    [Fact]
    public void ARuleCanSayItOfAKindOfProduct()
    {
        (LabelConfig config, StationProfile south, IReadOnlyList<Product> products) = South(
            keys: "site,code,product\r\n", facts: "product,version,status,ingredients,none\r\n",
            items: "code,name,price,net_wt,dept\r\n100001,Gift Tin,8.49,7,Tins\r\n100002,Snack Mix,8.49,7,Bagged\r\n",
            rules: [new ItemRule { Step = RuleStep.Replace, From = "dept", Into = IngredientList.NotNeededField, Where = { ["dept"] = "^Tins$" }, Pattern = "^.*$", With = "yes" }]);

        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, south, products);
        Assert.Empty(rows[0].Stops);
        Assert.StartsWith($"{Reason}it has no facts", Assert.Single(rows[1].Stops), StringComparison.Ordinal);
    }

    [Fact]
    public void StationsOffersTheAnswerWhereADesignPrintsIngredients()
    {
        LabelConfig config = Fixture.Load();
        StationProfile south = config.FindStation("south")!;
        Assert.Contains(IngredientList.NotNeededField, DesignFields.ProductFields(config, south));

        foreach (TemplateSpec template in config.Templates)
        {
            template.Zones.RemoveAll(z => z.Id == "ingredients");
        }

        Assert.DoesNotContain(IngredientList.NotNeededField, DesignFields.ProductFields(config, south));
    }

    private static (LabelConfig Config, StationProfile South, IReadOnlyList<Product> Products) South(string keys, string facts, string items, List<ItemRule>? rules = null)
    {
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), items);
        File.WriteAllText(dir.File("keys.csv"), keys);
        File.WriteAllText(dir.File("facts.csv"), facts);
        LabelConfig config = Fixture.Load();
        StationProfile south = config.FindStation("south")!;
        south.TemplateCodes.Clear();
        south.Template = "standard";
        south.Products = new ProductSourceSpec
        {
            Path = "items.csv",
            Columns = new(StringComparer.OrdinalIgnoreCase)
            {
                ["itemNumber"] = "code",
                ["fixedWeight"] = "net_wt",
                ["ingredients"] = "facts.ingredients",
                [IngredientList.NotNeededField] = "facts.none",
            },
            Facts = new FactsSpec { Table = "facts.csv", Keys = "keys.csv", Site = "south" },
            Rules = rules ?? [],
        };
        return (config, south, ProductLoader.Load(new LabelConfig { BaseDirectory = dir.Path }, south).Products);
    }
}
