using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Media;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Nutrition;
using Gumption.Rendering;
using Gumption.Typography;
using Gumption.Typography.Rules;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A Nutrition Facts element (D22): a finished panel drawn in the display it names, its type at
/// 21 CFR 101.9's sizes and never under 1/16", its rules in whole printer dots, and refused,
/// never shrunk, when it does not fit. The panel is made up.
/// </summary>
public sealed class NutritionPanelTests
{
    private const string Arial = """{ "family": "Arial", "expectFile": "arial.ttf" }""";
    private const string ArialBold = """{ "family": "Arial", "weight": "Bold", "expectFile": "arialbd.ttf" }""";

    internal static NutritionPanel Sample()
    {
        var panel = new NutritionPanel
        {
            Format = NutritionPanel.CurrentFormat,
            Display = PanelDisplays.Standard,
            Heading = "Nutrition Facts",
            Servings = "About 6 servings per container",
            ServingSize = new PanelPair { Label = "Serving size", Amount = "1/4 cup (30g)" },
            AmountPerServing = "Amount per serving",
            Calories = new PanelCalories { Label = "Calories", Amount = "170" },
            DailyValueHeading = "% Daily Value*",
            Nutrients =
            [
                new PanelRow { Name = "Total Fat", Amount = "13g", DailyValue = "17%" },
                new PanelRow { Name = "Saturated Fat", Amount = "1.5g", DailyValue = "8%", Level = 1 },
                new PanelRow { Name = "Trans Fat", Amount = "0g", Level = 1 },
                new PanelRow { Name = "Cholesterol", Amount = "0mg", DailyValue = "0%" },
                new PanelRow { Name = "Sodium", Amount = "95mg", DailyValue = "4%" },
                new PanelRow { Name = "Total Carbohydrate", Amount = "7g", DailyValue = "3%" },
                new PanelRow { Name = "Dietary Fiber", Amount = "3g", DailyValue = "11%", Level = 1 },
                new PanelRow { Name = "Total Sugars", Amount = "1g", Level = 1 },
                new PanelRow { Name = "Includes 0g Added Sugars", DailyValue = "0%", Level = 2 },
                new PanelRow { Name = "Protein", Amount = "6g" },
            ],
            VitaminsAndMinerals =
            [
                new PanelRow { Name = "Vitamin D", Amount = "0mcg", DailyValue = "0%" },
                new PanelRow { Name = "Calcium", Amount = "70mg", DailyValue = "6%" },
                new PanelRow { Name = "Iron", Amount = "1.1mg", DailyValue = "6%" },
                new PanelRow { Name = "Potassium", Amount = "210mg", DailyValue = "4%" },
            ],
            Footnote = "*The % Daily Value (DV) tells you how much a nutrient in a serving of food contributes to a daily diet. 2,000 calories a day is used for general nutrition advice.",
        };
        return panel;
    }

    /// <summary>The sample panel as JSON, changed.</summary>
    private static string Changed(Action<JsonObject> change)
    {
        JsonObject json = JsonNode.Parse(Sample().ToJson())!.AsObject();
        change(json);
        return json.ToJsonString();
    }

    /// <summary>The sample in a tabular display, worded as 101.9's tabular samples are.</summary>
    private static string Tabular(string display = PanelDisplays.Tabular) => Changed(p =>
    {
        p["display"] = display;
        p["amountPerServing"] = "Amount/serving";
        p["calories"]!["basis"] = "per serving";
    });

    /// <summary>The sample in the simplified format, as 101.9(f)(4)'s sample is: no vitamins or minerals, a statement and the short footnote.</summary>
    private static string Simplified() => Changed(p =>
    {
        p["display"] = PanelDisplays.Simplified;
        p.Remove("vitaminsAndMinerals");
        p["notSignificantSource"] = "Not a significant source of vitamin D, calcium, iron, and potassium";
        p["footnote"] = "*%DV = %Daily Value";
    });

    private static NutritionPanel Read(string json) => NutritionPanel.Parse(json, out _)!;

    private static FaceConfig Face(string weight = "Normal", string file = "arial.ttf") =>
        new() { Family = "Arial", Weight = weight, ExpectFile = file };

    private static ZoneSpec Element(string width = "2.8in", string height = "5.6in", string? graphics = PanelGraphicsNames.AppendixB) => new()
    {
        Id = "nutrition",
        Type = ZoneType.NutritionFacts,
        X = Length.Parse("0.2in"),
        Y = Length.Parse("0.2in"),
        Width = Length.Parse(width),
        Height = Length.Parse(height),
        Panel = "facts.panel",
        PanelGraphics = graphics,
        Face = Face(),
        BoldFace = Face("Bold", "arialbd.ttf"),
    };

    private static LabelRender Render(ZoneSpec zone, string? panelJson, int dpi = 305, string stockWidth = "4in", string stockHeight = "6in")
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        station.Printer.Dpi = dpi;
        TemplateSpec template = config.FindTemplate(station.Template)!;
        template.Stock.Width = Length.Parse(stockWidth);
        template.Stock.Height = Length.Parse(stockHeight);
        template.Zones.Clear();
        template.Zones.Add(zone);
        var fields = new Dictionary<string, string> { ["name"] = "Test" };
        if (panelJson is not null)
        {
            fields["facts.panel"] = panelJson;
        }

        return new LabelRenderer(config).Render(station, template, Product.FromFields("1", fields), DateTime.Today);
    }

    private static ZoneOutcome Outcome(LabelRender render) => render.Zones.Single(z => z.ZoneId == "nutrition");

    [Fact]
    public void APanelIsDrawnAtTheSizesTheLawSetsAndNeverUnderTheFloor()
    {
        LabelRender render = Render(Element(), Sample().ToJson());
        ZoneOutcome panel = Outcome(render);

        Assert.True(panel.Status == ZoneStatus.Drawn, $"{panel.Status}: {panel.Detail}");
        Assert.True(panel.Regulated);
        Assert.NotNull(render.Bitmap);
        Assert.Contains("10 nutrients, 4 vitamins and minerals", panel.Text, StringComparison.Ordinal);

        // The smallest type is the footnote's 6 point, raised to Arial's 1/16" floor.
        Assert.True(panel.Size!.Value.Value >= 6);
        Assert.True(panel.Size.Value.Value >= panel.Floor!.Value.Value - 1e-9);
        Assert.True(panel.Floor.Value.Value > 6, $"Arial's mixed-case floor at 305 dpi is above 6 point, not {panel.Floor}");

        // Every size is a whole number of printer dots.
        double dots = panel.Size.Value.Value * 305 / 72;
        Assert.Equal(Math.Round(dots), dots, 6);
    }

    private static (FaceMetrics Regular, FaceMetrics Bold) Arial2()
    {
        ResolvedFace regular = FaceResolver.Resolve(Face(), out _)!;
        ResolvedFace bold = FaceResolver.Resolve(Face("Bold", "arialbd.ttf"), out _)!;
        return (regular.Metrics!, bold.Metrics!);
    }

    private static PanelDrawer.Layout Lay(Rect box, int dpi, NutritionPanel? panel = null)
    {
        (FaceMetrics regular, FaceMetrics bold) = Arial2();
        (PanelDrawer.Layout? layout, string? refusal) = PanelDrawer.Lay(panel ?? Sample(), regular, bold, box, dpi, RulePack.UsFda.NutritionFacts.AppendixB);
        Assert.True(layout is not null, refusal);
        return layout;
    }

    /// <summary>No two texts' ink touch, and no text touches a rule.</summary>
    private static void NothingOverlaps(PanelDrawer.Layout layout)
    {
        var inks = layout.Texts.Select(t => (t.Text.Text, Ink: t.Text.BuildGeometry(t.Origin).Bounds)).Where(t => !t.Ink.IsEmpty).ToList();
        static bool Touch(Rect a, Rect b)
        {
            Rect both = Rect.Intersect(a, b);
            return !both.IsEmpty && both.Width > 0.01 && both.Height > 0.01;
        }

        for (int i = 0; i < inks.Count; i++)
        {
            for (int j = i + 1; j < inks.Count; j++)
            {
                Assert.False(Touch(inks[i].Ink, inks[j].Ink), $"\"{inks[i].Text}\" and \"{inks[j].Text}\" overlap");
            }

            foreach (Rect rule in layout.Rules)
            {
                Assert.False(Touch(inks[i].Ink, rule), $"\"{inks[i].Text}\" touches the rule at {rule}");
            }
        }
    }

    private static (FormattedText Text, Point Origin) Find(PanelDrawer.Layout layout, string text) =>
        layout.Texts.Single(t => t.Text.Text == text);

    /// <summary>The thicknesses of the rules across the panel, in dots.</summary>
    private static HashSet<int> Across(PanelDrawer.Layout layout, int dpi) =>
        layout.Rules.Where(r => r.Width > r.Height).Select(r => (int)Math.Round(r.Height * dpi / 96)).ToHashSet();

    [Fact]
    public void AtTwoHundredAndThreeDotsAnInchEveryRuleIsWholeDotsAndAHairlineIsOneNotNone()
    {
        // A 1/4 point hairline is 0.70 of a dot at 203 dpi; 3 points is 8.46, 7 points 19.7.
        PanelDrawer.Layout layout = Lay(new Rect(10, 10, 2.8 * 96, 5.6 * 96), 203);
        foreach (Rect rule in layout.Rules)
        {
            foreach (double edge in new[] { rule.X, rule.Y, rule.Width, rule.Height })
            {
                double dots = edge * 203 / 96;
                Assert.Equal(Math.Round(dots), dots, 6);
            }
        }

        Assert.Equal(new HashSet<int> { 1, 8, 20 }, Across(layout, 203));
        NothingOverlaps(layout);
    }

    [Fact]
    public void AHeadingSetFullWidthGivesWayWhenThePanelWouldNotOtherwiseFit()
    {
        PanelDrawer.Layout roomy = Lay(new Rect(0, 0, 2.8 * 96, 6 * 96), 305);
        PanelDrawer.Layout tight = Lay(new Rect(0, 0, 2.8 * 96, roomy.Height - 4), 305);
        Assert.True(tight.Height < roomy.Height - 4, $"{tight.Height} should be under {roomy.Height - 4}");
    }

    [Theory]
    [InlineData("3in", "of height at its smallest lawful type")]
    [InlineData("1.3in", "of width")]
    public void APanelThatDoesNotFitIsRefusedAndSaysWhatItNeeds(string size, string says)
    {
        ZoneSpec zone = says.Contains("height", StringComparison.Ordinal) ? Element(height: size) : Element(width: size);
        ZoneOutcome panel = Outcome(Render(zone, Sample().ToJson()));
        Assert.Equal(ZoneStatus.Refused, panel.Status);
        Assert.Contains(says, panel.Detail, StringComparison.Ordinal);
        Assert.Contains("make the element", panel.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AProductWithNoPanelIsRefusedUnlessAConditionHidesTheElement()
    {
        ZoneOutcome none = Outcome(Render(Element(), null));
        Assert.Equal(ZoneStatus.Refused, none.Status);
        Assert.Contains("has no Nutrition Facts panel in facts.panel", none.Detail, StringComparison.Ordinal);

        ZoneSpec hidden = Element();
        hidden.When = "{facts.panel}";
        Assert.Equal(ZoneStatus.Hidden, Outcome(Render(hidden, null)).Status);
    }

    [Fact]
    public void AnElementThatNamesNoGraphicsIsRefusedNamingTheChoice()
    {
        ZoneOutcome panel = Outcome(Render(Element(graphics: null), Sample().ToJson()));
        Assert.Equal(ZoneStatus.Refused, panel.Status);
        Assert.Contains("\"fda-appendix-b\"", panel.Detail, StringComparison.Ordinal);
    }

    public static TheoryData<string, string> Broken => new()
    {
        { "no-calories", "the panel has no calories.label" },
        { "unknown-member", "cannot be read" },
        { "linear", "which Gumption cannot draw yet" },
        { "basis-in-standard", "only a tabular display prints" },
        { "later-format", "this Gumption reads \"gumption.nutrition-panel/1\"" },
        { "two-lines", "more than one line" },
        { "deep", "a nutrient is indented 0, 1 or 2" },
        { "not-json", "cannot be read" },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void APanelThatCannotBeDrawnAsItIsIsRefusedAndSaysWhy(string broken, string says)
    {
        string json = broken switch
        {
            "no-calories" => Changed(p => p.Remove("calories")),
            "unknown-member" => Changed(p => p["italicTrans"] = true),
            "linear" => Changed(p => p["display"] = "US_FDA_NFP_2020_LINEAR_SMALL_PACKAGES"),
            "basis-in-standard" => Changed(p => p["calories"]!["basis"] = "per serving"),
            "later-format" => Changed(p => p["format"] = "gumption.nutrition-panel/2"),
            "two-lines" => Changed(p => p["nutrients"]![0]!["name"] = "Total\nFat"),
            "deep" => Changed(p => p["nutrients"]![1]!["level"] = 3),
            _ => "Calories 170",
        };

        ZoneOutcome panel = Outcome(Render(Element(), json));
        Assert.Equal(ZoneStatus.Refused, panel.Status);
        Assert.Contains(says, panel.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ATabularPanelSetsTheBlockBesideTwoColumnsAndTheFootnoteToTheRight()
    {
        // 101.9(d)(11)(iii)'s sample, short and wide. In Arial at the 1/16" floor it needs about 5.9" of width.
        ZoneOutcome outcome = Outcome(Render(Element(width: "6.4in", height: "2.6in"), Tabular(), 305, "7in", "3in"));
        Assert.True(outcome.Status == ZoneStatus.Drawn, $"{outcome.Status}: {outcome.Detail}");
        Assert.True(outcome.Size!.Value.Value >= outcome.Floor!.Value.Value - 1e-9);

        PanelDrawer.Layout layout = Lay(new Rect(0, 0, 6.4 * 96, 2.6 * 96), 203, Read(Tabular()));
        NothingOverlaps(layout);

        // The heading on two lines, at the block's left.
        (_, Point nutrition) = Find(layout, "Nutrition");
        (_, Point facts) = Find(layout, "Facts");
        Assert.Equal(nutrition.X, facts.X, 3);
        Assert.True(facts.Y > nutrition.Y);

        // The second column starts at Total Carbohydrate, level with Total Fat; each under its own headings.
        (_, Point fat) = Find(layout, "Total Fat 13g");
        (_, Point carbohydrate) = Find(layout, "Total Carbohydrate 7g");
        Assert.Equal(fat.Y, carbohydrate.Y, 3);
        Assert.True(carbohydrate.X > fat.X + 96);
        Assert.Equal(2, layout.Texts.Count(t => t.Text.Text == "Amount/serving"));
        Assert.True(fat.X > nutrition.X + 48, "the nutrients are to the right of the block");

        // The vitamins and minerals under both columns, a bullet between each and none at a line's
        // end; the footnote to their right, where it leaves the panel shortest.
        var vitamins = layout.Texts.Where(t => t.Text.Text.Contains("mcg", StringComparison.Ordinal) || t.Text.Text.Contains("Potassium", StringComparison.Ordinal)).ToList();
        Assert.StartsWith("Vitamin D 0mcg 0% \u2022 Calcium 70mg 6%", vitamins[0].Text.Text, StringComparison.Ordinal);
        Assert.All(vitamins, v => Assert.Equal(fat.X, v.Origin.X, 3));
        Assert.All(vitamins, v => Assert.DoesNotMatch("\u2022\\s*$", v.Text.Text));
        Assert.EndsWith("Potassium 210mg 4%", vitamins[^1].Text.Text, StringComparison.Ordinal);
        (FormattedText footnote, Point footnoteAt) = layout.Texts.Single(t => t.Text.Text.StartsWith("*The % Daily Value", StringComparison.Ordinal));
        Assert.True(footnoteAt.X > carbohydrate.X + 96);
        Assert.True(footnoteAt.X + footnote.Width <= (6.4 * 96) + 0.01);

        // "per serving" under "Calories", the figure on its baseline; bars of 3 points, 8 dots.
        (FormattedText basis, Point basisAt) = Find(layout, "per serving");
        (FormattedText figure, Point figureAt) = Find(layout, "170");
        Assert.Equal(basisAt.Y + basis.Baseline, figureAt.Y + figure.Baseline, 3);
        Assert.True(Find(layout, "Calories").Origin.Y < basisAt.Y);
        Assert.Equal(new HashSet<int> { 1, 8 }, Across(layout, 203));
    }

    [Fact]
    public void WhereTheFootnoteBesideWouldMakeThePanelTallerItGoesBeneathTheVitaminsAfterABar()
    {
        // 5.6": room for the columns, but a footnote beside them would be a narrow, tall column.
        PanelDrawer.Layout layout = Lay(new Rect(0, 0, 5.6 * 96, 3 * 96), 203, Read(Tabular()));
        NothingOverlaps(layout);
        (_, Point fat) = Find(layout, "Total Fat 13g");
        (FormattedText potassium, Point potassiumAt) = layout.Texts.Single(t => t.Text.Text.EndsWith("Potassium 210mg 4%", StringComparison.Ordinal));
        (_, Point footnoteAt) = layout.Texts.Single(t => t.Text.Text.StartsWith("*The % Daily Value", StringComparison.Ordinal));
        Assert.Equal(fat.X, footnoteAt.X, 3);
        Assert.True(footnoteAt.Y > potassiumAt.Y);

        // 101.9(d)(9): set off from the vitamins and minerals by a bar.
        Assert.Contains(layout.Rules, r => r.Y > potassiumAt.Y + potassium.Baseline && r.Y < footnoteAt.Y && (int)Math.Round(r.Height * 203 / 96) == 8);
    }

    [Fact]
    public void TheTabularDisplayForSmallPackagesSetsItsCaloriesFigureAtFourteenPointNotTwentyTwo()
    {
        // 101.9(d)(1)(iii): 22 point, but 14 in the tabular display for small packages.
        FormattedText Figure(string display) => Find(Lay(new Rect(0, 0, 6.4 * 96, 2.6 * 96), 305, Read(Tabular(display))), "170").Text;
        double ratio = Figure(PanelDisplays.Tabular).Height / Figure(PanelDisplays.TabularSmallPackages).Height;
        Assert.Equal(22.0 / 14.0, ratio, 1);
    }

    [Fact]
    public void ATabularPanelWithoutRoomIsRefusedAndSaysTheWidthItNeeds()
    {
        ZoneOutcome outcome = Outcome(Render(Element(width: "4.6in", height: "2.6in"), Tabular(), 305, "5in", "3in"));
        Assert.Equal(ZoneStatus.Refused, outcome.Status);
        Assert.Contains("the tabular panel needs", outcome.Detail, StringComparison.Ordinal);
        Assert.Contains("make the element wider", outcome.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSimplifiedFormatEndsWithItsStatementThenAHairlineThenItsFootnote()
    {
        PanelDrawer.Layout layout = Lay(new Rect(0, 0, 2.8 * 96, 5.6 * 96), 203, Read(Simplified()));
        NothingOverlaps(layout);
        (FormattedText protein, Point proteinAt) = Find(layout, "Protein 6g");
        (FormattedText statement, Point statementAt) = layout.Texts.Single(t => t.Text.Text.StartsWith("Not a significant source", StringComparison.Ordinal));
        (_, Point footnoteAt) = Find(layout, "*%DV = %Daily Value");
        Assert.True(proteinAt.Y < statementAt.Y && statementAt.Y < footnoteAt.Y);

        // With no vitamins and minerals, the 3 point bar, not the 7, closes the nutrients, as in (f)(4)'s sample.
        double proteinBottom = proteinAt.Y + protein.Height;
        Rect closing = layout.Rules.Where(r => r.Width > r.Height && r.Y > proteinBottom - 2).OrderBy(r => r.Y).First();
        Assert.Equal(8, (int)Math.Round(closing.Height * 203 / 96));
        Rect between = layout.Rules.Single(r => r.Width > r.Height && r.Y > statementAt.Y && r.Y < footnoteAt.Y);
        Assert.Equal(1, (int)Math.Round(between.Height * 203 / 96));
    }

    [Fact]
    public void AStatementInTheStandardDisplayPrintsUnderTheVitaminsAndMineralsAtTheirSize()
    {
        NutritionPanel panel = Read(Changed(p => p["notSignificantSource"] = "Not a significant source of added sugars"));
        PanelDrawer.Layout layout = Lay(new Rect(0, 0, 2.8 * 96, 6 * 96), 305, panel);
        NothingOverlaps(layout);
        (FormattedText statement, Point statementAt) = Find(layout, "Not a significant source of added sugars");
        (FormattedText potassium, Point potassiumAt) = Find(layout, "Potassium 210mg");
        Assert.True(statementAt.Y > potassiumAt.Y);
        Assert.Equal(potassium.Height, statement.Height, 3);
    }

    [Fact]
    public void GumptionDrawsTheDisplaysThePackHoldsSizesFor() =>
        Assert.Equal(RulePack.UsFda.NutritionFacts.Displays.Keys.Order(StringComparer.Ordinal), PanelDisplays.All.Order(StringComparer.Ordinal));

    [Fact]
    public void APanelInAFactsTablesCellReachesTheElementAsItWasWritten()
    {
        // The panel's JSON, written over several lines, is one quoted CSV cell.
        using TempFolder dir = Fixture.Temp();
        File.WriteAllText(dir.File("items.csv"), "code,name,product\r\n1,Trail Mix,trail-mix\r\n");
        File.WriteAllText(dir.File("facts.csv"),
            "product,status,ingredients,panel\r\n" +
            $"trail-mix,current,\"Peanuts, raisins.\",{CsvTable.Quote(Sample().ToJson())}\r\n");
        var station = new StationProfile
        {
            Id = "s",
            Name = "S",
            Template = "t",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Path = "items.csv",
                Columns = new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "code", ["ingredients"] = "facts.ingredients" },
                Facts = new FactsSpec { Table = "facts.csv" },
            },
        };

        Product product = ProductLoader.Load(new LabelConfig { BaseDirectory = dir.Path }, station).Products.Single();
        Assert.Equal(Sample().ToJson(), product.Get("facts.panel"));
        Assert.Equal(ZoneStatus.Drawn, Outcome(Render(Element(), product.Get("facts.panel"))).Status);
    }

    [Fact]
    public void APanelReadsBackAsItWasWritten()
    {
        NutritionPanel? read = NutritionPanel.Parse(Sample().ToJson(), out string? problem);
        Assert.Null(problem);
        Assert.Null(read!.Problem());
        Assert.Equal(Sample().ToJson(), read.ToJson());
    }

    private const string PanelElement = """{ "id": "n", "type": "nutritionFacts", "x": "0in", "y": "0in", "width": "2.8in", "height": "4.5in" """;

    [Fact]
    public void ANutritionFactsElementIsCheckedAsTheConfigurationLoads()
    {
        Assert.Empty(ConfigurationTests.ValidateZone($$"""{{PanelElement}}, "panel": "facts.panel", "panelGraphics": "fda-appendix-b", "face": {{Arial}}, "boldFace": {{ArialBold}} }"""));

        var issues = ConfigurationTests.ValidateZone($$"""{{PanelElement}}, "face": {{Arial}} }""");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".panel", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".boldFace", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Warning && i.Where.EndsWith(".panelGraphics", StringComparison.Ordinal)
            && i.Message.Contains("fda-appendix-b", StringComparison.Ordinal));

        issues = ConfigurationTests.ValidateZone($$"""{{PanelElement}}, "panel": "facts.panel", "panelGraphics": "heavy", "face": {{Arial}}, "boldFace": { "family": "Verdana", "weight": "Bold", "expectFile": "verdanab.ttf" } }""");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".panelGraphics", StringComparison.Ordinal));
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Warning && i.Where.EndsWith(".boldFace", StringComparison.Ordinal)
            && i.Message.Contains("single type style", StringComparison.Ordinal));
    }

    [Fact]
    public void ADesignFileKeepsTheElementsPanelAndGraphics()
    {
        string written = DesignStore.Serialize(new TemplateSpec { Id = "t", Name = "t", StockId = "s", Zones = [Element()] });
        Assert.Contains("\"type\": \"nutritionFacts\"", written, StringComparison.Ordinal);
        Assert.Contains("\"panel\": \"facts.panel\"", written, StringComparison.Ordinal);
        Assert.Contains("\"panelGraphics\": \"fda-appendix-b\"", written, StringComparison.Ordinal);
    }
}
