using System.Text.Json.Nodes;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Nutrition;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// The Nutrition Facts panel of a label whose facts come from Larder's file (D85): the one for
/// the package in hand, in a layout that package may have, with every word and figure it has.
/// </summary>
public sealed class LarderPanelTests
{
    private const string Arial = "Arial";

    /// <summary>A back label: the name, whatever else there is to say, and the panel, in an element of a size and for a package of one.</summary>
    private static TemplateSpec Design(LabelConfig config, string element, string? surface = null, string? space = null, Action<TemplateSpec>? change = null)
    {
        config.Stocks.RemoveAll(s => s.Id == "back");
        config.Stocks.Add(new StockSpec { Id = "back", Name = "Back", Width = Length.Parse("9in"), Height = Length.Parse("9in") });
        ZoneSpec text = config.FindTemplate("standard")!.Zones.Single(z => z.Id == "ingredients");
        string[] size = element.Split(" x ");
        ZoneSpec rest = DesignStore.Clone(text);
        (rest.Id, rest.Text, rest.X, rest.Y, rest.Width, rest.Height) = ("rest", "{statements}\n{ingredients}\n{allergens}\n{warnings}", Length.Zero, Length.Parse("8in"), Length.Parse("8in"), Length.Parse("0.9in"));
        rest.BoldFace = new FaceConfig { Family = Arial, Weight = "Bold", ExpectFile = "arialbd.ttf" };
        var design = new TemplateSpec { Id = "back", Name = "Back", StockId = "back" };
        design.Zones.Add(rest);
        design.Zones.Add(new ZoneSpec
        {
            Id = "panel", Type = ZoneType.NutritionFacts, Panel = "facts.panel", PanelGraphics = PanelGraphicsNames.AppendixB,
            X = Length.Zero, Y = Length.Zero, Width = Length.Parse(size[0]), Height = Length.Parse(size[1]),
            Face = new FaceConfig { Family = Arial, ExpectFile = "arial.ttf" },
            BoldFace = new FaceConfig { Family = Arial, Weight = "Bold", ExpectFile = "arialbd.ttf" },
        });
        design.PackageSurface = surface is null ? null : PackageSurface.TryParse(surface, out PackageSurface? area, out _) ? area : throw new ArgumentException(surface);
        design.PanelSpace = space is null ? null : PanelSpace.TryParse(space, out PanelSpace? room, out _) ? room : throw new ArgumentException(space);
        change?.Invoke(design);
        config.Templates.RemoveAll(t => t.Id == design.Id);
        config.Templates.Add(design);
        config.ResolveStocks();
        return design;
    }

    private const string Items = "code,name,price,uom,net_wt,count,weighed\n" +
        "1001,ALMONDS 8OZ,7.99,FW,8,,\n1002,ALMONDS 2.5OZ,2.99,FW,2.5,,\n1003,ALMONDS,9.99,LB,,,yes\n1005,TRAIL MIX,8.99,FW,10,,\n" +
        "1007,MINTS,2.99,FW,2,24,\n1010,COFFEE,12.99,FW,12,,\n1011,WALNUTS,9.99,FW,16,,\n0012,GIFT CARD,25,EA,,,\n9999,NEW,1.99,FW,4,,\n";

    /// <summary>The roomiest upright element; a wide one that is too short for it; and a small one.</summary>
    private const string Upright = "3.5in x 6in", Wide = "8in x 2.6in", Small = "4in x 1.6in";

    private static LarderStore Store(Action<JsonNode>? change = null, string items = Items)
    {
        var store = new LarderStore(change, items);
        store.Station.Products.Columns["count"] = "count";
        store.Station.Products.Columns["weighed"] = "weighed";
        return store;
    }

    private static LabelRender Render(LarderStore store, string code, string element = Upright, string? surface = null, string? space = null, Action<TemplateSpec>? design = null, bool asked = false) =>
        new LabelRenderer(store.Config).Render(store.Station, Design(store.Config, element, surface, space, design), store.Product(code), LarderStore.Day, rasterize: false,
            answers: asked ? new Dictionary<string, string>() : null);

    private static ZoneOutcome Panel(LabelRender label) => label.Zones.Single(z => z.ZoneId == "panel");

    private static JsonNode PanelOf(JsonNode file, string product = "roasted-almonds", int at = 0) => file.Version(product)["panels"]![at]!;

    private static LarderNutritionFacts Facts(int at = 0, Action<JsonNode>? change = null)
    {
        LarderFile file = LarderFile.Read(System.Text.Encoding.UTF8.GetBytes(LarderStore.Changed(f => change?.Invoke(PanelOf(f, at: at)["panel"]!))));
        LarderProduct? almonds = file.Product("example:roasted-almonds", out string? problem);
        Assert.Null(problem);
        return almonds!.Versions[0].Panels[at].Panel!;
    }

    // ---- what it says ----

    private const string Footnote = "*The % Daily Value (DV) tells you how much a nutrient in a serving of food contributes to a daily diet. 2,000 calories a day is used for general nutrition advice.";

    [Fact]
    public void ThePanelSaysWhatTheFileHas()
    {
        using LarderStore store = Store();

        LabelRender label = Render(store, "1001");

        Assert.Null(label.WhyNotPrintable);
        Assert.Equal("Nutrition Facts, in the standard vertical display: 10 nutrients, 4 vitamins and minerals", Panel(label).Text);
        Assert.Equal(
            "Nutrition Facts. About 8 servings per container. Serving size 1/4 cup (30g). Amount per serving. Calories 180. % Daily Value*. " +
            "Total Fat 16g 21%. Saturated Fat 1g 5%. Trans Fat 0g. Cholesterol 0mg 0%. Sodium 95mg 4%. Total Carbohydrate 6g 2%. Dietary Fiber 3g 11%. " +
            "Total Sugars 1g. Includes 0g Added Sugars 0%. Protein 6g. Vitamin D 0mcg 0%. Calcium 80mg 6%. Iron 1.1mg 6%. Potassium 220mg 4%. " + Footnote,
            Wrapped(Panel(label).Words!));
        Assert.DoesNotContain(Preflight.Findings(label, ownDesign: false), f => f.StartsWith("panel", StringComparison.Ordinal) || f.Contains("Nutrition Facts", StringComparison.Ordinal));
    }

    /// <summary>The footnote's lines, each a sentence of its own in what a screen reader is told, as one again.</summary>
    private static string Wrapped(string words)
    {
        int at = words.IndexOf("*The", StringComparison.Ordinal);
        return at < 0 ? words : words[..at] + string.Join(' ', Footnote.Split(' ').Where(w => words[at..].Contains(w.TrimEnd('.'), StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData(PanelDisplays.Standard, ShortForms.None, "Nutrition Facts|About 8 servings per container|Serving size|Amount per serving|Calories||% Daily Value*|Total Fat|Saturated Fat|Trans Fat|Cholesterol|Sodium|Total Carbohydrate|Dietary Fiber|Total Sugars|Includes 0g Added Sugars|Protein|Vitamin D|Calcium|Iron|Potassium|*")]
    [InlineData(PanelDisplays.Standard, ShortForms.All, "Nutrition Facts|About 8 servings per container|Serving size|Amount per serving|Calories||% Daily Value*|Total Fat|Sat. Fat|Trans Fat|Cholest.|Sodium|Total Carb.|Fiber|Total Sugars|Incl. 0g Added Sugars|Protein|Vit. D|Calcium|Iron|Potas.|*")]
    [InlineData(PanelDisplays.SideBySide, ShortForms.SideBySide, "Nutrition Facts|About 8 servings per container|Serving size|Amount per serving|Calories||% Daily Value*|Total Fat|Saturated Fat|Trans Fat|Cholesterol|Sodium|Total Carbohydrate|Dietary Fiber|Total Sugars|Includes 0g Added Sugars|Protein|Vit. D|Calcium|Iron|Potas.|*")]
    [InlineData(PanelDisplays.Tabular, ShortForms.None, "Nutrition Facts|About 8 servings per container|Serving size|Amount/serving|Calories|per serving|% Daily Value*|Total Fat|Saturated Fat|Trans Fat|Cholesterol|Sodium|Total Carbohydrate|Dietary Fiber|Total Sugars|Includes 0g Added Sugars|Protein|Vitamin D|Calcium|Iron|Potassium|*")]
    [InlineData(PanelDisplays.TabularSmallPackages, ShortForms.All, "Nutrition Facts|About 8 servings per container|Serving size|Amount/serving|Calories|per serving|% DV|Total Fat|Sat. Fat|Trans Fat|Cholest.|Sodium|Total Carb.|Fiber|Total Sugars|Incl. 0g Added Sugars|Protein|Vit. D|Calcium|Iron|Potas.|")]
    [InlineData(PanelDisplays.LinearSmallPackages, ShortForms.None, "Nutrition Facts|About 8 servings per container|Serving size:|Amount per serving:|Calories|||Total Fat|Saturated Fat|Trans Fat|Cholesterol|Sodium|Total Carbohydrate|Dietary Fiber|Total Sugars|Includes 0g Added Sugars|Protein|Vitamin D|Calcium|Iron|Potassium|")]
    [InlineData(PanelDisplays.LinearSmallPackages, ShortForms.All, "Nutrition Facts|Servings: about 8|Serv. size:|Amount per serving:|Calories|||Total Fat|Sat. Fat|Trans Fat|Cholest.|Sodium|Total Carb.|Fiber|Total Sugars|Incl. 0g Added Sugars|Protein|Vit. D|Calcium|Iron|Potas.|")]
    internal void EachDisplayHasTheWordsItsSampleHas(string display, ShortForms forms, string words)
    {
        NutritionPanel panel = PanelWords.For(Facts(), display, forms);

        Assert.Null(panel.Problem());
        Assert.Equal(words, string.Join('|',
            [panel.Heading, panel.Servings, panel.ServingSize!.Label, panel.AmountPerServing, panel.Calories!.Label, panel.Calories.Basis, panel.DailyValueHeading,
                .. panel.Nutrients.Concat(panel.VitaminsAndMinerals).Select(r => r.Name), panel.Footnote?[..1]]));
        Assert.Equal(("1/4 cup (30g)", "180"), (panel.ServingSize.Amount, panel.Calories.Amount));
        string dv = display == PanelDisplays.LinearSmallPackages ? " DV" : string.Empty;
        Assert.Equal(("16g", $"21%{dv}", 0), (panel.Nutrients[0].Amount, panel.Nutrients[0].DailyValue, panel.Nutrients[0].Level));
        Assert.Equal((null, $"0%{dv}", 2), (panel.Nutrients[8].Amount, panel.Nutrients[8].DailyValue, panel.Nutrients[8].Level));
        Assert.Equal(("6g", null), (panel.Nutrients[9].Amount, panel.Nutrients[9].DailyValue));
    }

    [Theory]
    [InlineData(PanelDisplays.DualColumn, ShortForms.None, "% Daily Value*", "Total Carbohydrate", "Includes Added Sugars", "Vitamin D", null)]
    [InlineData(PanelDisplays.DualColumn, ShortForms.DualColumn, "% DV*", "Total Carb.", "Incl. Added Sugars", "Vitamin D", null)]
    [InlineData(PanelDisplays.DualColumn, ShortForms.DualColumn | ShortForms.All, "% DV*", "Total Carb.", "Incl. Added Sugars", "Vit. D", null)]
    [InlineData(PanelDisplays.TabularDualColumn, ShortForms.DualColumn, "% DV*", "Total Carb.", "Incl. Added Sugars", "Vitamin D", "per container")]
    internal void TwoColumnsHaveAFigureEach(string display, ShortForms forms, string heading, string carbohydrate, string sugars, string vitamin, string? basis)
    {
        NutritionPanel panel = PanelWords.For(Facts(at: 1), display, forms);

        Assert.Null(panel.Problem());
        Assert.Equal((heading, carbohydrate, sugars, vitamin), (panel.DailyValueHeading, panel.Nutrients[5].Name, panel.Nutrients[8].Name, panel.VitaminsAndMinerals[0].Name));
        Assert.Equal(("Per container", "430", basis), (panel.Columns![1].Heading, panel.Columns[1].Calories!.Amount, panel.Columns[1].Calories!.Basis));
        Assert.Equal(["16g 21%", "38g 49%"], panel.Nutrients[0].Values!.Select(v => $"{v.Amount} {v.DailyValue}"));
        Assert.Equal(["0g ", "0g "], panel.Nutrients[2].Values!.Select(v => $"{v.Amount} {v.DailyValue}"));
    }

    /// <summary>Whatever else a panel may have: a statement of what is left out, the calories per gram, and a name of its own that no short form stands for.</summary>
    [Theory]
    [InlineData(PanelDisplays.Simplified)]
    [InlineData(PanelDisplays.Tabular)]
    [InlineData(PanelDisplays.TabularSmallPackages)]
    [InlineData(PanelDisplays.LinearSmallPackages)]
    public void NothingElseIsEverLeftOut(string display)
    {
        LarderNutritionFacts facts = Facts(change: p =>
        {
            p["form"] = "simplified";
            p["notSignificant"] = new JsonObject { ["nutrients"] = new JsonArray("iron"), ["words"] = "Not a significant source of iron" };
            p["caloriesPerGram"] = JsonNode.Parse("""{ "heading": "Calories per gram:", "amounts": [{ "name": "Fat", "amount": "9" }, { "name": "Protein", "amount": "4" }] }""");
            p["nutrients"]![6]!["name"] = "Xylitol";
            p["servings"] = null;
            p["nutrients"]![3]!["values"]![0] = null;
        });

        NutritionPanel panel = PanelWords.For(facts, display, ShortForms.All);

        Assert.Null(panel.Problem());
        Assert.Equal(("Not a significant source of iron", "Calories per gram: Fat 9, Protein 4", "Xylitol", null), (panel.NotSignificantSource, panel.CaloriesPerGram, panel.Nutrients[6].Name, panel.Servings));
        Assert.Equal(("Cholest.", null, null), (panel.Nutrients[3].Name, panel.Nutrients[3].Amount, panel.Nutrients[3].DailyValue));
    }

    /// <summary>Two foods in one package: each has its own name, servings and serving size over its figures.</summary>
    [Fact]
    public void SeveralFoodsAreColumnsOfTheirOwn()
    {
        using LarderStore store = Store(f => Foods(PanelOf(f, at: 1)["panel"]!));

        LabelRender label = Render(store, "1002", "5in x 7in");

        Assert.Null(label.WhyNotPrintable);
        Assert.StartsWith("Nutrition Facts, in the aggregate display: 10 nutrients, 4 vitamins and minerals, in 2 columns (Roasted Almonds, Trail Mix)", Panel(label).Text, StringComparison.Ordinal);
        Assert.Contains("Servings per container about 2 about 1. Serving size 1/4 cup (30g) 1/4 cup (35g).", Panel(label).Words, StringComparison.Ordinal);

        // No sample has another layout of it, so none is offered, however small the package.
        string? why = Panel(Render(store, "1002", Small, "10 sq in")).Detail;
        Assert.Matches("^[^.]*needs [^.]*[.][^.]* of (width|height)", why);
        Assert.DoesNotContain("display", why, StringComparison.Ordinal);
    }

    private static void Foods(JsonNode panel)
    {
        (panel["servings"], panel["servingSize"]) = (null, null);
        panel["headings"]!["amountPerServing"] = "Amount per serving";
        foreach ((int at, string name, string number, string size) in new[] { (0, "Roasted Almonds", "about 2", "1/4 cup (30g)"), (1, "Trail Mix", "about 1", "1/4 cup (35g)") })
        {
            JsonNode column = panel["columns"]![at]!;
            (column["per"], column["heading"]) = ("food", name);
            column["servings"] = new JsonObject { ["words"] = $"{number} servings per container", ["number"] = number };
            column["servingSize"] = new JsonObject { ["words"] = size, ["metric"] = null };
        }
    }

    // ---- the layout ----

    /// <summary>
    /// Which layout prints, by the element, the package's surface and the space it has for a
    /// panel. Any package may have an upright one; a tabular one only where no upright one fits
    /// the package; and a small package's only where it is small.
    /// </summary>
    [Theory]
    [InlineData("1001", Upright, null, null, "the standard vertical display")]
    [InlineData("1001", Upright, "10 sq in", "3in x 2in", "the standard vertical display")] // It fits, so there is nothing to ask the package.
    [InlineData("1001", "2.2in x 4.8in", null, null, "the side-by-side display")]
    [InlineData("1001", Wide, null, null, null)]
    [InlineData("1001", Wide, "36 sq in", null, null)] // Small, and nobody has said it has no room for an upright one.
    [InlineData("1001", Wide, null, "9in x 6in", null)]
    [InlineData("1001", Wide, null, "9in x 2.5in", "the tabular display")]
    [InlineData("1001", Wide, "60 sq in", "9in x 2.5in", "the tabular display")]
    [InlineData("1001", Small, "60 sq in", "3.5in x 2.5in", null)]
    [InlineData("1001", Small, null, "3.5in x 2.5in", null)]
    [InlineData("1001", Small, "36 sq in", "9in x 2.5in", null)] // The package has room for the tabular display, so the element has to.
    [InlineData("1001", Small, "36 sq in", "3.5in x 2.5in", "the linear display")]
    [InlineData("1001", Small, "40 sq in", "3.5in x 2.5in", "the linear display")]
    [InlineData("1001", Small, "40.1 sq in", "3.5in x 2.5in", null)]
    [InlineData("1001", Small, "11.9 sq in", null, "the linear display")]
    [InlineData("1001", Small, "12 sq in", null, null)]
    [InlineData("1001", "5.2in x 1.8in", "11.9 sq in", null, "the tabular display for small packages")]
    [InlineData("1002", Upright, null, null, "the dual-column display")]
    [InlineData("1002", Wide, null, null, null)]
    [InlineData("1002", Wide, null, "9in x 2.5in", "the tabular dual-column display")]
    [InlineData("1002", "5.2in x 1.8in", "60 sq in", "9in x 2.5in", null)]
    [InlineData("1002", "5.2in x 1.8in", "36 sq in", "3.5in x 2.5in", "the tabular display for small packages")] // Without the container's column, as such a package may be.
    [InlineData("1002", Small, "11 sq in", null, "the linear display")]
    public void TheFirstLayoutThePackageMayHaveIsTheOneThatFits(string code, string element, string? surface, string? space, string? display)
    {
        using LarderStore store = Store();

        ZoneOutcome panel = Panel(Render(store, code, element, surface, space));

        Assert.Equal(display is null ? ZoneStatus.Refused : ZoneStatus.Drawn, panel.Status);
        if (display is not null)
        {
            Assert.StartsWith($"Nutrition Facts, in {display}: 10 nutrients, 4 vitamins and minerals", panel.Text, StringComparison.Ordinal);
        }
    }

    /// <summary>What has to fit the package is the panel up to potassium: the footnote may be moved.</summary>
    [Theory]
    [InlineData("9in x 4.2in", true)] // Less than the 4.36 in the whole panel takes.
    [InlineData("9in x 3.9in", false)]
    public void APackageHasRoomWhereThePanelUpToPotassiumFits(string space, bool upright)
    {
        using LarderStore store = Store();

        ZoneOutcome panel = Panel(Render(store, "1001", Wide, null, space));

        Assert.Equal(upright ? ZoneStatus.Refused : ZoneStatus.Drawn, panel.Status);
    }

    /// <summary>Short forms are for a package that is small, or for a display whose sample has them, and only where the full words do not fit.</summary>
    [Fact]
    public void ShortFormsPrintOnlyWhereTheFullWordsDoNotFit()
    {
        using LarderStore store = Store();

        Assert.Contains("Total Carbohydrate", Panel(Render(store, "1001", "5.5in x 2.3in", "36 sq in", "9in x 2.5in")).Words, StringComparison.Ordinal);
        Assert.Contains("Total Carb.", Panel(Render(store, "1001", "5.3in x 2.5in", "36 sq in", "9in x 2.5in")).Words, StringComparison.Ordinal);
        Assert.Equal(ZoneStatus.Refused, Panel(Render(store, "1001", "5.3in x 2.5in", "60 sq in", "9in x 2.5in")).Status);

        Assert.Contains("Total Carbohydrate", Panel(Render(store, "1002", "3.6in x 6in")).Words, StringComparison.Ordinal);
        Assert.Contains("Total Carb.", Panel(Render(store, "1002", "3.2in x 6in")).Words, StringComparison.Ordinal);
    }

    /// <summary>The short forms each display may have, which are more on a small package, and each after the same display in full.</summary>
    [Theory]
    [InlineData(0, false, "STANDARD: none|STANDARD_SIDE_BY_SIDE: none|STANDARD_SIDE_BY_SIDE: Vit. D", "TABULAR: none")]
    [InlineData(0, true, "STANDARD: none|STANDARD_SIDE_BY_SIDE: none|STANDARD_SIDE_BY_SIDE: Vit. D|STANDARD: Sat. Fat, Total Carb., Incl., Vit. D|STANDARD_SIDE_BY_SIDE: Sat. Fat, Total Carb., Incl., Vit. D",
        "TABULAR: none|TABULAR: Sat. Fat, Total Carb., Incl., Vit. D")]
    [InlineData(1, false, "DUAL_COLUMN: none|DUAL_COLUMN: Total Carb., Incl., % DV", "TABULAR_DUAL_COLUMN: none|TABULAR_DUAL_COLUMN: Total Carb., Incl., % DV")]
    [InlineData(1, true, "DUAL_COLUMN: none|DUAL_COLUMN: Total Carb., Incl., % DV|DUAL_COLUMN: Sat. Fat, Total Carb., Incl., Vit. D, % DV",
        "TABULAR_DUAL_COLUMN: none|TABULAR_DUAL_COLUMN: Total Carb., Incl., % DV|TABULAR_DUAL_COLUMN: Sat. Fat, Total Carb., Incl., Vit. D, % DV")]
    public void TheDisplaysAreTriedInTheirOrder(int at, bool small, string upright, string sideways)
    {
        Assert.Equal(upright, string.Join("|", PanelChoice.Upright(Facts(at), small).Select(Said)));
        Assert.Equal(sideways, string.Join("|", PanelChoice.Sideways(Facts(at), small).Select(Said)));

        static string Said(NutritionPanel panel)
        {
            string[] names = [.. panel.Nutrients.Concat(panel.VitaminsAndMinerals).Select(r => r.Name!)];
            string[] brief = [.. new[] { "Sat. Fat", "Total Carb.", "Incl.", "Vit. D" }.Where(s => names.Any(n => n.StartsWith(s, StringComparison.Ordinal)))];
            string[] all = panel.DailyValueHeading!.StartsWith("% DV", StringComparison.Ordinal) ? [.. brief, "% DV"] : brief;
            return $"{panel.Display!.Replace("US_FDA_NFP_2020_", string.Empty, StringComparison.Ordinal)}: {(all.Length == 0 ? "none" : string.Join(", ", all))}";
        }
    }

    [Theory]
    [InlineData("5.4in x 1.95in", "the tabular display for small packages", "Total Carbohydrate")]
    [InlineData("5in x 1.95in", "the tabular display for small packages", "Total Carb.")]
    [InlineData("7.5in x 0.9in", "the linear display", "Total Carbohydrate")]
    [InlineData("6.4in x 0.9in", "the linear display", "Total Carb.")]
    public void ASmallPackagesDisplaysAreInFullWhereThereIsRoom(string element, string display, string words)
    {
        using LarderStore store = Store();

        ZoneOutcome panel = Panel(Render(store, "1001", element, "10 sq in"));

        Assert.StartsWith($"Nutrition Facts, in {display}:", panel.Text, StringComparison.Ordinal);
        Assert.Contains(words, panel.Words, StringComparison.Ordinal);
    }

    /// <summary>Without the container's column a small package's panel is the serving's alone.</summary>
    [Theory]
    [InlineData("container", "the tabular display for small packages")]
    [InlineData("unit", "the tabular display for small packages")]
    [InlineData("prepared", null)]
    public void OnlyTheColumnTheLawLetsGoIsLeftOff(string per, string? display)
    {
        using LarderStore store = Store(f => PanelOf(f, at: 1)["panel"]!["columns"]![1]!["per"] = per);

        ZoneOutcome panel = Panel(Render(store, "1002", "5.2in x 1.8in", "11 sq in"));

        Assert.Equal(display is null ? ZoneStatus.Refused : ZoneStatus.Drawn, panel.Status);
        if (display is not null)
        {
            Assert.Contains("Amount/serving", panel.Words, StringComparison.Ordinal);
            Assert.Contains("Total Fat 16g 21%", panel.Words, StringComparison.Ordinal);
            Assert.DoesNotContain("38g", panel.Words, StringComparison.Ordinal);
        }

        string columns = PanelDisplays.NameOf(per == "prepared" ? PanelDisplays.DualColumnTwoForms : PanelDisplays.DualColumn);
        Assert.StartsWith($"Nutrition Facts, in {columns}:", Panel(Render(store, "1002")).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ASimplifiedPanelIsDrawnAsOne()
    {
        using LarderStore store = Store(f =>
        {
            JsonNode panel = PanelOf(f)["panel"]!;
            (panel["form"], panel["vitaminsAndMinerals"], panel["footnote"]) = ("simplified", new JsonArray(), "*%DV = %Daily Value");
            panel["notSignificant"] = new JsonObject { ["nutrients"] = new JsonArray("iron"), ["words"] = "Not a significant source of iron" };
        });

        Assert.StartsWith("Nutrition Facts, in the simplified display: 10 nutrients, 0 vitamins", Panel(Render(store, "1001")).Text, StringComparison.Ordinal);
        Assert.Contains("Not a significant source of iron", Panel(Render(store, "1001", Small, "10 sq in")).Words, StringComparison.Ordinal);
    }

    [Fact]
    public void AFormItDoesNotKnowIsNotGuessedAt()
    {
        using LarderStore store = Store(f => PanelOf(f)["panel"]!["form"] = "bilingual");

        Assert.Equal("Larder has the panel in the form \"bilingual\", which this version of Gumption does not know", Panel(Render(store, "1001")).Detail);
    }

    // ---- what a refusal says ----

    [Theory]
    [InlineData(null, null, "The tabular display, which lies on its side, is only for a package with no room for an upright panel: if this is one, give the space it has for a panel, on the Design tab or as the product's panelSpace")]
    [InlineData(null, "9in x 6in", "The tabular display, which lies on its side, is only for a package with no room for an upright panel, and this one has a space of 9in x 6in")]
    [InlineData(null, "3.5in x 2.5in", "A package with 40 sq in or less to carry labeling may have a smaller layout: if this is one, give how much of it can, in Larder, on the Design tab or as the product's packageSurface")]
    [InlineData("60 sq in", "9in x 2.5in", "In the tabular display, the tabular panel needs 5.271\" of width at its smallest lawful type, and the panel has 3.904\" inside its box; make the element wider")]
    [InlineData("36 sq in", "9in x 2.5in", "In the tabular display, the tabular panel needs 5.108\" of width at its smallest lawful type, and the panel has 3.904\" inside its box; make the element wider")]
    [InlineData("60 sq in", "3.5in x 2.5in", "In the tabular display, the tabular panel needs 5.271\" of width at its smallest lawful type, and the panel has 3.904\" inside its box; make the element wider")]
    public void ARefusalSaysWhatEachLayoutNeeds(string? surface, string? space, string ends)
    {
        using LarderStore store = Store();

        string why = Panel(Render(store, "1001", "4in x 1in", surface, space)).Detail!;

        Assert.StartsWith("the Nutrition Facts panel needs 4.", why, StringComparison.Ordinal);
        Assert.EndsWith(ends, why, StringComparison.Ordinal);
    }

    /// <summary>A package small enough for any layout has nothing left to measure, and several foods have no other layout.</summary>
    [Theory]
    [InlineData("10 sq in", false)]
    [InlineData(null, true)]
    public void ARefusalAsksForNoMeasureThatWouldChangeNothing(string? surface, bool foods)
    {
        using LarderStore store = Store(f =>
        {
            if (foods)
            {
                Foods(PanelOf(f, at: 1)["panel"]!);
            }
        });

        ZoneOutcome panel = Panel(Render(store, foods ? "1002" : "1001", "1in x 1in", surface));

        Assert.Equal(ZoneStatus.Refused, panel.Status);
        Assert.DoesNotContain("upright panel", panel.Detail, StringComparison.Ordinal);
        Assert.DoesNotContain("or as the product's", panel.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheHeightAnElementNeedsIsTheLeastOfWhatThePackageMayHave()
    {
        using LarderStore store = Store();

        Assert.InRange(Panel(Render(store, "1001", "4in x 1in")).NeedsHeight!.Value.Value / 96, 4, 5);
        Assert.InRange(Panel(Render(store, "1001", "4in x 1in", "10 sq in")).NeedsHeight!.Value.Value / 96, 1, 1.5);
    }

    /// <summary>The linear display is for a label with no room for the tabular one, and an element may be smaller than it has to be.</summary>
    [Fact]
    public void ALinearPanelOnALabelWithRoomForATabularOneIsToCheck()
    {
        using LarderStore store = Store();

        LabelRender large = Render(store, "1001", Small, "10 sq in");
        Assert.Contains(Preflight.Findings(large, ownDesign: false), f => f.StartsWith("panel: the panel is in the linear display, which is only for a label with no room for a tabular one", StringComparison.Ordinal));

        LabelRender small = Render(store, "1001", Small, "10 sq in", design: d => store.Config.Stocks.Single(s => s.Id == "back").Width = Length.Parse("4in"));
        Assert.Equal(ZoneStatus.Drawn, Panel(small).Status);
        Assert.DoesNotContain(Preflight.Findings(small, ownDesign: false), f => f.Contains("linear", StringComparison.Ordinal));
    }

    // ---- the package ----

    [Theory]
    [InlineData("8", "oz", "8", true)]
    [InlineData("8.25", "oz", "8", false)]
    [InlineData("1", "lb", "16", true)]
    [InlineData("1.5", "lb", "24", true)]
    [InlineData("1", "lb", "15", false)]
    [InlineData("227", "g", "8", true)] // rounded
    [InlineData("226", "g", "8", true)] // cut off, as a packer may
    [InlineData("228", "g", "8", false)]
    [InlineData("225", "g", "8", false)]
    [InlineData("235", "g", "8", false)]
    [InlineData("226.8", "g", "8", true)]
    [InlineData("226.5", "g", "8", false)]
    [InlineData("28", "g", "1", true)]
    [InlineData("453", "g", "16", true)]
    [InlineData("0.227", "kg", "8", true)]
    [InlineData("0.235", "kg", "8", false)]
    [InlineData("1", "kg", "35.27", true)]
    [InlineData("12", "fl oz", "12", false)]
    [InlineData("227", "mL", "8", false)]
    [InlineData("much", "oz", "8", false)]
    public void WeightsAreComparedAsWeights(string amount, string unit, string ounces, bool same) =>
        Assert.Equal(same, new LarderMeasure(amount, unit).IsOunces(decimal.Parse(ounces, System.Globalization.CultureInfo.InvariantCulture)));

    [Theory]
    [InlineData("1001", "1001,ALMONDS,1,FW,10,,", "8 oz", "10 oz")]
    [InlineData("1001", "1001,ALMONDS,1,LB,,,yes", "8 oz", "a product weighed as it is packed")]
    [InlineData("1003", "1003,ALMONDS,1,FW,8,,", "a weight taken as it is packed", "8 oz")]
    [InlineData("1007", "1007,MINTS,1,FW,2,20,", "24 count (2 oz)", "a count of 20")]
    [InlineData("1007", "1007,MINTS,1,FW,3,24,", "24 count (2 oz)", "3 oz")]
    public void APanelOfAnotherSizeOfPackageIsRefused(string code, string listed, string panel, string list)
    {
        using LarderStore store = Store(Ready, Items.Split('\n')[0] + $"\n{listed}\n");

        Assert.Contains($"Larder's Nutrition Facts panel is for a package of {panel}, and the product list has {list}: correct whichever is wrong", Render(store, code).Holds);
    }

    [Theory]
    [InlineData("1001", "1001,ALMONDS,1,FW,8,,", true)]
    [InlineData("1001", "1001,ALMONDS,1,EA,,,", false)]
    [InlineData("1003", "1003,ALMONDS,1,LB,,,yes", true)]
    [InlineData("1003", "1003,ALMONDS,1,LB,,,", false)]
    [InlineData("1007", "1007,MINTS,1,FW,2,,", true)]
    [InlineData("1007", "1007,MINTS,1,EA,,24,", true)]
    [InlineData("1007", "1007,MINTS,1,EA,,,", false)]
    public void AListThatDoesNotSayHowMuchIsToCheck(string code, string listed, bool compared)
    {
        using LarderStore store = Store(Ready, Items.Split('\n')[0] + $"\n{listed}\n");

        LabelRender label = Render(store, code);

        Assert.DoesNotContain(label.Holds, h => h.Contains("anel", StringComparison.Ordinal));
        Assert.Equal(!compared, Preflight.Findings(label, ownDesign: false).Any(f => f.EndsWith("and the product list does not say how much a package holds: check that it is the one in hand", StringComparison.Ordinal)));
    }

    /// <summary>The mints with a panel, as the almonds have.</summary>
    private static void Ready(JsonNode file)
    {
        JsonNode panel = PanelOf(file).DeepClone();
        panel["contents"] = PanelOf(file, "sugar-free-mints")["contents"]!.DeepClone();
        file.Version("sugar-free-mints")["panels"] = new JsonArray(panel);
    }

    /// <summary>A kind of package with no figure for it is not said, whatever the file's other parts are.</summary>
    [Fact]
    public void ContentsWithoutTheirFigureAreNotSaid()
    {
        Assert.False(new LarderContents(LarderContents.FixedWeight).IsSaid);
        Assert.False(new LarderContents(LarderContents.Counted, new LarderMeasure("2", "oz")).IsSaid);
        Assert.False(new LarderContents(LarderContents.Unknown).IsSaid);
        Assert.True(new LarderContents(LarderContents.RandomWeight).IsSaid);
    }

    [Fact]
    public void WithNoPanelForThePackageTheLabelIsStopped()
    {
        using LarderStore store = Store(f => f.Item("1002")["contents"]!["measure"]!["amount"] = "3");
        Assert.Equal("Larder's file does not say how much a package of this item holds, so which Nutrition Facts panel is for it is not known", Render(store, "1011").WhyNotPrintable);

        LabelRender other = Render(store, "1002");
        Assert.Contains("Larder's file has no Nutrition Facts panel of this recipe for a package of 3 oz", other.Holds);
        Assert.Equal(ZoneStatus.Hidden, Panel(other).Status); // Said once, by what stops it.

        using LarderStore unsaid = Store(f => f.Item("1001").AsObject().Remove("contents"));
        Assert.StartsWith("Larder's file does not say how much", Render(unsaid, "1001").WhyNotPrintable, StringComparison.Ordinal);
    }

    [Fact]
    public void APanelNobodyApprovedStopsTheLabelsThatPrintIt()
    {
        using LarderStore store = Store(f => f.Version("roasted-almonds")["panels"]![0] = JsonNode.Parse(
            """{ "contents": { "kind": "fixed_weight", "measure": { "amount": "8", "unit": "oz" } }, "state": "not_ready", "reasons": [{ "code": "not_approved", "says": "Nobody has approved it." }, { "code": "unchecked", "says": "Nobody has checked the figures." }] }"""));

        Assert.Equal(["the Nutrition Facts panel is not ready: Nobody has approved it.", "the Nutrition Facts panel is not ready: Nobody has checked the figures."], Render(store, "1001").Holds);
        Assert.Empty(Render(store, "1001", design: d => d.Zones.RemoveAll(z => z.Id == "panel")).Holds);
    }

    // ---- a food that needs none ----

    private static void SmallPackage(JsonNode file, string? contact = "For nutrition information, call 555-0100.")
    {
        JsonNode exempt = PanelOf(file, "coffee-beans").DeepClone();
        exempt["contents"] = PanelOf(file)["contents"]!.DeepClone();
        (exempt["because"], exempt["says"]) = ("small_package", "Its package has less than 12 sq in for labeling.");
        if (contact is not null)
        {
            exempt["contact"] = contact;
        }

        file.Version("roasted-almonds")["panels"]![0] = exempt;
    }

    [Fact]
    public void AFoodThatNeedsNoPanelPrintsWithoutOne()
    {
        using LarderStore store = Store();

        LabelRender label = Render(store, "1010");

        Assert.Null(label.WhyNotPrintable);
        Assert.Equal((ZoneStatus.Hidden, "Larder's file says this package needs no panel: Coffee beans have next to nothing of every nutrient, and the label makes no claim."), (Panel(label).Status, Panel(label).Detail));
    }

    [Fact]
    public void ASmallPackageWithoutAPanelSaysWhereToAsk()
    {
        using LarderStore store = Store(f =>
        {
            SmallPackage(f);
            f.Item("1001")["package"] = new JsonObject { ["labelingSquareInches"] = "11.5" };
        });

        LabelRender label = Render(store, "1001");
        Assert.Null(label.WhyNotPrintable);
        Assert.Contains("For nutrition information, call 555-0100.", label.Zones.Single(z => z.ZoneId == "rest").Text, StringComparison.Ordinal);

        // In a place of its own, and refused with none, with a panel's element or with the statements'.
        Assert.Equal("For nutrition information, call 555-0100.", Render(store, "1001", design: d =>
        {
            ZoneSpec own = DesignStore.Clone(d.Zones[0]);
            (own.Id, own.Text, own.Y) = ("ask", "{statement:nutrition_contact}", Length.Parse("7in"));
            d.Zones.Add(own);
        }).Zones.Single(z => z.ZoneId == "ask").Text);
        const string Refused = "this design has no {statements}, so the label would leave out \"For nutrition information, call 555-0100.\"";
        Assert.Contains(Refused, Render(store, "1001", design: d => d.Zones.RemoveAll(z => z.Id == "rest")).Holds);
        Assert.Contains(Refused, Render(store, "1001", design: d =>
        {
            d.Zones.RemoveAll(z => z.Id == "panel");
            d.Zones[0].Text = "{ingredients}\n{allergens}";
        }).Holds);

        // A design with neither may be one of two labels on the package, so it is to check.
        LabelRender name = Render(store, "1001", design: d =>
        {
            d.Zones.RemoveAll(z => z.Id == "panel");
            d.Zones[0].Text = "{name}";
        });
        Assert.Empty(name.Holds);
        Assert.Contains(Preflight.Findings(name, ownDesign: false), f => f.EndsWith("and this design has no place for it: \"For nutrition information, call 555-0100.\"", StringComparison.Ordinal));
        Assert.DoesNotContain(Preflight.Findings(label, ownDesign: false), f => f.Contains("where to ask", StringComparison.Ordinal));
    }

    /// <summary>Said of the product, so that a condition that hides the element of one with no panel cannot hide it.</summary>
    [Theory]
    [InlineData(null, "nothing says how much this package has: give it in Larder")]
    [InlineData("11 sq in", null)]
    [InlineData("12 sq in", "this package has 12 sq in: correct whichever is wrong")]
    [InlineData("54 sq in", "this package has 54 sq in: correct whichever is wrong")]
    public void APackageNotKnownToBeThatSmallIsNotLeftWithoutOne(string? surface, string? why)
    {
        using LarderStore store = Store(f => SmallPackage(f));

        foreach (string? when in new[] { null, "{facts.panel}" })
        {
            LabelRender label = Render(store, "1001", surface: surface, design: d => d.Zones.Single(z => z.Id == "panel").When = when);

            Assert.Equal(why is null, label.WhyNotPrintable is null);
            Assert.Equal((ZoneStatus.Hidden, "Larder's file says this package needs no panel: Its package has less than 12 sq in for labeling."), (Panel(label).Status, Panel(label).Detail));
            if (why is not null)
            {
                Assert.Equal([$"Larder's file leaves the Nutrition Facts panel off as a small package's, which has less than 12 sq in to carry labeling (21 CFR 101.9(j)(13)(i)), and {why}"], label.Holds);
            }
        }

        Assert.Empty(Render(store, "1010", surface: surface).Holds); // Needed by none of its kind, whatever the package.
    }

    [Fact]
    public void ASizeThatCannotBeReadIsNotTakenForASmallPackage()
    {
        using LarderStore store = Store(f => SmallPackage(f), "code,name,price,uom,net_wt,count,weighed,surface\n1001,A,1,FW,8,,,large\n1010,C,1,FW,12,,,large\n1002,B,1,FW,2.5,,,large\n");
        store.Station.Products.Columns["packageSurface"] = "surface";
        const string Why = "product field \"packageSurface\": \"large\" is not an area with its unit; write it as \"36 sq in\" or \"230 sq cm\"";

        Assert.Equal([Why], Render(store, "1001").Holds);
        Assert.Null(Render(store, "1010").WhyNotPrintable);
        Assert.Equal((ZoneStatus.Refused, Why), (Panel(Render(store, "1002")).Status, Panel(Render(store, "1002")).Detail));
    }

    // ---- what a design asks ----

    /// <summary>A design that prints nothing of a food but its panel still asks which recipe is in hand: each has figures of its own.</summary>
    [Fact]
    public void APanelAloneAsksWhichRecipe()
    {
        using LarderStore store = Store();
        static void Alone(TemplateSpec design) => design.Zones.RemoveAll(z => z.Id == "rest");

        Assert.Equal(["Which recipe is not chosen"], Render(store, "1005", design: Alone, asked: true).Holds.Take(1).Select(h => h.Split(':')[0]));
        Assert.Equal(2, RecipeQuestion.Choices(store.Product("1005"), Design(store.Config, Upright, change: Alone), LarderStore.Day).Count);
    }

    [Theory]
    [InlineData("1001", "facts.panel", "panel", true)]
    [InlineData("1010", "facts.panel", "panel", false)]
    [InlineData("1001", "panel", "facts.panel", true)]
    [InlineData("1001", "nutrition", "facts.panel", true)]
    public void AConditionMayAskWhetherThereIsAPanel(string code, string element, string text, bool has)
    {
        using LarderStore store = Store();

        LabelRender label = Render(store, code, design: d =>
        {
            (d.Zones.Single(z => z.Id == "panel").When, d.Zones.Single(z => z.Id == "panel").Panel) = ($"{{{element}}}", element);
            ZoneSpec also = DesignStore.Clone(d.Zones[0]);
            (also.Id, also.Text, also.When, also.Y) = ("also", "See the panel", $"{{{text}}}", Length.Parse("7in"));
            d.Zones.Add(also);
        });

        Assert.Null(label.WhyNotPrintable);
        Assert.Equal(has ? ZoneStatus.Drawn : ZoneStatus.Hidden, Panel(label).Status);
        Assert.Equal(has ? ZoneStatus.Drawn : ZoneStatus.Hidden, label.Zones.Single(z => z.ZoneId == "also").Status);
    }

    /// <summary>A panel the product list has is not Larder's, and a product that is stopped does not show it either.</summary>
    [Fact]
    public void AListsOwnPanelIsNeverTaken()
    {
        using LarderStore store = Store(items: "code,name,price,uom,net_wt,count,weighed,panel\n5555,NOT IN THE FILE,1.99,FW,4,,,from the list\n");

        LabelRender label = Render(store, "5555", design: d => d.Zones.Single(z => z.Id == "panel").Panel = "panel");

        Assert.NotNull(label.WhyNotPrintable);
        Assert.DoesNotContain("from the list", Panel(label).Detail, StringComparison.Ordinal);
        Assert.Equal(string.Empty, label.Product.Get("panel"));
    }

    // ---- the file ----

    public static TheoryData<string, Action<JsonNode>> NotAsTheFormatHasIt => new()
    {
        { "two panels for a package of 8 oz", f => f.Version("roasted-almonds")["panels"]!.AsArray().Add(PanelOf(f).DeepClone()) },
        { "panels: for a package of 8 oz: its Total Fat has 2 figures for 1 columns", f => PanelOf(f)["panel"]!["nutrients"]![0]!["values"]!.AsArray().Add((JsonNode?)null) },
        { "panels: for a package of 8 oz: its Iron has 0 figures for 1 columns", f => PanelOf(f)["panel"]!["vitaminsAndMinerals"]![2]!["values"] = new JsonArray() },
        { "panels: for a package of 8 oz: its panel has no columns", f => PanelOf(f)["panel"]!["columns"] = new JsonArray() },
        { "panels: for a package of 8 oz: its panel has no nutrients", f => PanelOf(f)["panel"]!["nutrients"] = new JsonArray() },
        { "panels: for a package of 8 oz: it is ready, and has no figures", f => PanelOf(f).AsObject().Remove("panel") },
        { "panels: it says that none is needed, and not why", f => PanelOf(f)["state"] = "not_needed" },
        { "it has an empty panel", f => f.Version("roasted-almonds")["panels"]![0] = null },
        { "'panels'", f => f.Version("roasted-almonds").AsObject().Remove("panels") },
        { "'footnote'", f => PanelOf(f)["panel"]!.AsObject().Remove("footnote") },
    };

    [Theory]
    [MemberData(nameof(NotAsTheFormatHasIt), DisableDiscoveryEnumeration = true)]
    public void APanelThatIsNotAsItShouldBeStopsItsProduct(string why, Action<JsonNode> change)
    {
        LarderFile file = LarderFile.Read(System.Text.Encoding.UTF8.GetBytes(LarderStore.Changed(change)));

        Assert.Null(file.Product("example:roasted-almonds", out string? problem));
        Assert.Contains(why, problem, StringComparison.Ordinal);
        Assert.NotNull(file.Product("example:trail-mix", out _));
    }

    // ---- the package's sizes ----

    [Theory]
    [InlineData("36 sq in", 36, "36 sq in", "36 sq in")]
    [InlineData(" 230.5 SQ. CM ", 35.727571, "230.5 sq cm", "230.5 sq cm (35.7 sq in)")]
    [InlineData("258.064 sq cm", 40, "258.064 sq cm", "258.064 sq cm (40 sq in)")]
    public void ASurfaceIsAnAreaWithItsUnit(string text, double inches, string written, string said)
    {
        Assert.True(PackageSurface.TryParse(text, out PackageSurface? surface, out string? error), error);
        Assert.Equal((inches, written, said), (surface!.SquareInches, surface.ToString(), surface.Description));
    }

    [Theory]
    [InlineData("", "is not an area with its unit")]
    [InlineData("36", "is not an area with its unit")]
    [InlineData("36 in", "is not an area with its unit")]
    [InlineData("0 sq in", "is more than 0")]
    public void WhatIsNoSurfaceSaysWhy(string text, string why)
    {
        Assert.False(PackageSurface.TryParse(text, out PackageSurface? surface, out string? error));
        Assert.Null(surface);
        Assert.Contains(why, error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("9in x 2.5in", "9in x 2.5in")]
    [InlineData("9 x 2.5 in", "9in x 2.5in")]
    [InlineData("228mm × 2.5in", "228mm x 2.5in")]
    public void ASpaceIsAWidthAndAHeight(string text, string written)
    {
        Assert.True(PanelSpace.TryParse(text, out PanelSpace? space, out string? error), error);
        Assert.Equal(written, space!.ToString());
        Assert.Equal(2.5, space.Height.Inches, 3);
    }

    [Theory]
    [InlineData("9in", "is not a width and a height")]
    [InlineData("9in x 2in x 1in", "is not a width and a height")]
    [InlineData("9 x 2", "has no unit")]
    [InlineData("9in x 0in", "are more than 0")]
    public void WhatIsNoSpaceSaysWhy(string text, string why)
    {
        Assert.False(PanelSpace.TryParse(text, out PanelSpace? space, out string? error));
        Assert.Null(space);
        Assert.Contains(why, error, StringComparison.Ordinal);
    }

    [Fact]
    public void AProductsOwnPackageTakesTheDesignsPlace()
    {
        using LarderStore store = Store(items: "code,name,price,uom,net_wt,count,weighed,surface,space\n1001,A,1,FW,8,,,10 sq in,\n1002,B,1,FW,2.5,,,,9in x 2.5in\n1010,C,1,FW,12,,,much,\n1005,D,1,FW,10,,,,wide\n");
        store.Station.Products.Columns["packageSurface"] = "surface";
        store.Station.Products.Columns["panelSpace"] = "space";

        Assert.StartsWith("Nutrition Facts, in the linear display", Panel(Render(store, "1001", Small, "60 sq in", "9in x 6in")).Text, StringComparison.Ordinal);
        Assert.StartsWith("Nutrition Facts, in the tabular dual-column display", Panel(Render(store, "1002", Wide, null, "9in x 6in")).Text, StringComparison.Ordinal);

        // One that cannot be read says so, and is not taken for none.
        PanelPackage? package = PanelPackage.Of(new TemplateSpec { Id = "a", Name = "a", StockId = "a" }, store.Product("1010"), out string? problem);
        Assert.Null(package);
        Assert.Equal("product field \"packageSurface\": \"much\" is not an area with its unit; write it as \"36 sq in\" or \"230 sq cm\"", problem);
        Assert.Null(PanelPackage.Of(new TemplateSpec { Id = "a", Name = "a", StockId = "a" }, store.Product("1005"), out problem));
        Assert.StartsWith("product field \"panelSpace\": \"wide\" is not a width and a height", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ADesignsSizesAreWrittenReadAndWarnedOfWhereTheyDoNothing()
    {
        using LarderStore store = Store();
        TemplateSpec design = Design(store.Config, Upright, "36 sq in", "9in x 2.5in");
        TemplateSpec again = DesignStore.Clone(design);
        Assert.Equal((design.PackageSurface, design.PanelSpace), (again.PackageSurface, again.PanelSpace));

        Assert.Empty(Warnings(design));
        design.Zones.RemoveAll(z => z.Id == "panel");
        Assert.Equal(["packageSurface", "panelSpace"], Warnings(design));

        string[] Warnings(TemplateSpec of) =>
            [.. ConfigLoader.Validate(store.Config).Where(i => i.ToString()!.Contains("so it does nothing", StringComparison.Ordinal) && i.ToString()!.Contains($"[{of.Id}]", StringComparison.Ordinal))
                .Select(i => i.ToString()!.Contains("packageSurface", StringComparison.Ordinal) ? "packageSurface" : "panelSpace")];
    }

    /// <summary>The sizes are the list's to give where a design prints a panel; the panel itself is not, where it is Larder's.</summary>
    [Fact]
    public void TheListIsAskedForThePackagesSizesAndNotForLardersPanel()
    {
        using LarderStore store = Store();
        Design(store.Config, Upright, change: d => (d.Zones[1].Panel, d.Zones[1].When) = ("panel", "{panel}"));

        IReadOnlyList<string> fields = DesignFields.ProductFields(store.Config, store.Station);

        Assert.Contains("packageSurface", fields);
        Assert.Contains("panelSpace", fields);
        Assert.DoesNotContain("panel", fields);
        store.Station.Products.Facts = null;
        Assert.Contains("panel", DesignFields.ProductFields(store.Config, store.Station));
        store.Config.Templates.RemoveAll(t => PanelPackage.IsRead(t));
        Assert.DoesNotContain("panelSpace", DesignFields.ProductFields(store.Config, store.Station));
    }

    // ---- a finished panel, from a table ----

    /// <summary>A panel made elsewhere names its display itself, which the package it goes on may not have.</summary>
    [Theory]
    [InlineData("54 sq in", true)]
    [InlineData("36 sq in", false)]
    [InlineData(null, false)]
    public void AFinishedPanelInASmallPackagesDisplayIsToCheckOnALargerOne(string? surface, bool found)
    {
        using LarderStore store = Store();
        store.Station.Products.Facts = null;
        TemplateSpec design = Design(store.Config, "6in x 3in", surface, change: d => d.Zones.RemoveAll(z => z.Id == "rest"));
        var product = Product.FromFields("1", new Dictionary<string, string> { ["name"] = "Mints", ["facts.panel"] = PanelWords.For(Facts(), PanelDisplays.LinearSmallPackages).ToJson() });

        LabelRender label = new LabelRenderer(store.Config).Render(store.Station, design, product, LarderStore.Day, rasterize: false);

        Assert.Equal(ZoneStatus.Drawn, Panel(label).Status);
        Assert.Equal(found, Preflight.Findings(label, ownDesign: false).Contains(
            "panel: the panel is in the linear display, which is only for a package with 40 sq in or less to carry labeling (21 CFR 101.9(j)(13)(ii)(A)), and this one has 54 sq in"));
    }
}
