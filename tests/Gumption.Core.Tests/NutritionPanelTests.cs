using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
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

    internal static NutritionPanel Sample() => SamplePanels.Standard();

    /// <summary>The sample panel as JSON, changed.</summary>
    private static string Changed(Action<JsonObject> change) => Changed(Sample().ToJson(), change);

    private static string Changed(string panel, Action<JsonObject> change)
    {
        JsonObject json = JsonNode.Parse(panel)!.AsObject();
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

    /// <summary>
    /// The sample in the linear display, worded as 101.9(j)(13)(ii)(A)(2)'s sample is: "DV" in
    /// each daily value, no Daily Value heading or footnote, and (j)(13)(ii)(B)'s abbreviations.
    /// </summary>
    private static string Linear() => Changed(p =>
    {
        p["display"] = PanelDisplays.LinearSmallPackages;
        p.Remove("dailyValueHeading");
        p.Remove("footnote");
        p["servings"] = "Servings: 6";
        p["servingSize"]!["label"] = "Serv. size:";
        p["amountPerServing"] = "Amount per serving:";
        var abbreviations = new Dictionary<string, string>
        {
            ["Saturated Fat"] = "Sat. Fat",
            ["Cholesterol"] = "Cholest.",
            ["Total Carbohydrate"] = "Total Carb.",
            ["Dietary Fiber"] = "Fiber",
            ["Includes 0g Added Sugars"] = "Incl. 0g Added Sugars",
            ["Vitamin D"] = "Vit. D",
            ["Potassium"] = "Potas.",
        };
        foreach (JsonNode? row in p["nutrients"]!.AsArray().Concat(p["vitaminsAndMinerals"]!.AsArray()))
        {
            if (abbreviations.TryGetValue(row!["name"]!.GetValue<string>(), out string? shorter))
            {
                row["name"] = shorter;
            }

            if (row["dailyValue"] is JsonNode dv)
            {
                row["dailyValue"] = dv.GetValue<string>() + " DV";
            }
        }
    });

    /// <summary>
    /// The sample in dual columns, per serving and per container, worded as 101.9(e)(6)(i)'s sample
    /// is: no "Amount per serving", "% DV*" over each column, and "Incl. Added Sugars" with its
    /// amounts in the columns. The container holds two servings, so its figures are twice the serving's.
    /// </summary>
    private static string Dual(string display = PanelDisplays.DualColumn, string first = "Per serving", string second = "Per container") => Changed(p =>
    {
        p["display"] = display;
        p["servings"] = "2 servings per container";
        p.Remove("amountPerServing");
        p["calories"]!.AsObject().Remove("amount");
        p["columns"] = new JsonArray(
            new JsonObject { ["heading"] = first, ["calories"] = new JsonObject { ["amount"] = "170" } },
            new JsonObject { ["heading"] = second, ["calories"] = new JsonObject { ["amount"] = "340" } });
        p["dailyValueHeading"] = "% DV*";
        foreach (JsonNode? row in p["nutrients"]!.AsArray().Concat(p["vitaminsAndMinerals"]!.AsArray()))
        {
            string? amount = row!["amount"]?.GetValue<string>();
            string? dv = row["dailyValue"]?.GetValue<string>();
            if (row["name"]!.GetValue<string>() == "Includes 0g Added Sugars")
            {
                row["name"] = "Incl. Added Sugars";
                amount = "0g";
            }
            else if (row["name"]!.GetValue<string>() == "Total Carbohydrate")
            {
                row["name"] = "Total Carb.";
            }

            row.AsObject().Remove("amount");
            row.AsObject().Remove("dailyValue");
            row["values"] = new JsonArray(Value(amount, dv), Value(Twice(amount), Twice(dv)));
        }

        static JsonObject Value(string? amount, string? dv)
        {
            var value = new JsonObject();
            if (amount is not null)
            {
                value["amount"] = amount;
            }

            if (dv is not null)
            {
                value["dailyValue"] = dv;
            }

            return value;
        }

        static string? Twice(string? figure) => figure is null ? null : System.Text.RegularExpressions.Regex.Replace(
            figure, @"^[0-9.]+", m => (double.Parse(m.Value, System.Globalization.CultureInfo.InvariantCulture) * 2).ToString(System.Globalization.CultureInfo.InvariantCulture));
    });

    /// <summary>The dual columns in the tabular display, as 101.9(e)(6)(ii)'s sample is: each column's basis under its figure.</summary>
    private static string TabularDual() => Changed(Dual(PanelDisplays.TabularDualColumn), p =>
    {
        p["columns"]![0]!["calories"]!["basis"] = "per serving";
        p["columns"]![1]!["calories"]!["basis"] = "per container";
    });

    /// <summary>
    /// Three made-up foods in one aggregate panel, as 101.9(d)(13)(ii)'s sample sets its three
    /// cereals: "Amount per serving" printed, "Serving size" and "1/4 cup" shared, and each
    /// food's servings and weight in its column. The first two foods' lines are the dual
    /// sample's, and the third's like the first's.
    /// </summary>
    private static string Aggregate() => Changed(Dual(), p =>
    {
        p["display"] = PanelDisplays.Aggregate;
        p["servings"] = "Servings per container";
        p["servingSize"]!["amount"] = "1/4 cup";
        p["amountPerServing"] = "Amount per serving";
        p["columns"] = new JsonArray(
            Food("Roasted Almonds", "about 8", "(30g)", "170"),
            Food("Salted Cashews", "about 6", "(28g)", "340"),
            Food("Trail Mix", "about 4", "(35g)", "150"));
        foreach (JsonNode? row in p["nutrients"]!.AsArray().Concat(p["vitaminsAndMinerals"]!.AsArray()))
        {
            JsonArray values = row!["values"]!.AsArray();
            values.Add(values[0]!.DeepClone());
        }

        static JsonObject Food(string name, string servings, string weight, string calories) => new()
        {
            ["heading"] = name,
            ["servings"] = servings,
            ["servingSize"] = new JsonObject { ["amount"] = weight },
            ["calories"] = new JsonObject { ["amount"] = calories },
        };
    });

    /// <summary>A layout's texts in reading order, as lines: a text ends one where the next starts below it.</summary>
    private static List<List<(FormattedText Text, Point Origin)>> Lines(PanelDrawer.Layout layout) =>
        [.. layout.Texts
            .GroupBy(t => Math.Round(t.Origin.Y + t.Text.Baseline, 1))
            .OrderBy(g => g.Key)
            .Select(g => g.OrderBy(t => t.Origin.X).ToList())];

    /// <summary>
    /// Whether a text is in Arial Bold: its ink for its height is the bold's, at any size. Not its
    /// width, since Arial's figures are as wide in either.
    /// </summary>
    private static bool IsBold(FormattedText text)
    {
        static double Ink(FormattedText set) => set.BuildGeometry(default).GetArea() / (set.Height * set.Height);

        double Ratio(FontWeight weight) => Ink(new FormattedText(text.Text, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Arial"), FontStyles.Normal, weight, FontStretches.Normal), 20, Brushes.Black, 1.0));

        double ratio = Ink(text);
        return Math.Abs(ratio - Ratio(FontWeights.Bold)) < Math.Abs(ratio - Ratio(FontWeights.Normal));
    }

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

    /// <summary>A panel drawn is a picture of figures: read out, each line's own stay together (D55).</summary>
    [Fact]
    public void APanelIsReadLineByLine()
    {
        NutritionPanel panel = Sample();
        string words = Render(Element(), panel.ToJson()).Words;

        Assert.StartsWith($"{panel.Heading}. ", words, StringComparison.Ordinal);
        Assert.Contains($"{panel.Calories!.Label} {panel.Calories.Amount}.", words, StringComparison.Ordinal);
        Assert.All(panel.Nutrients.Where(n => n.Name is not null && n.Amount is not null && n.DailyValue is not null), n =>
            Assert.Contains($"{n.Name} {n.Amount} {n.DailyValue}.", words, StringComparison.Ordinal));
        Assert.All(panel.VitaminsAndMinerals, v => Assert.Contains($"{v.Name} {v.Amount}", words, StringComparison.Ordinal));
    }

    private static (FaceMetrics Regular, FaceMetrics Bold) Arial2()
    {
        ResolvedFace regular = FaceResolver.Resolve(Face(), null, out _)!;
        ResolvedFace bold = FaceResolver.Resolve(Face("Bold", "arialbd.ttf"), null, out _)!;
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
        { "not-a-display", "which Gumption cannot draw yet" },
        { "infants-footnote", "which a panel for infants through 12 months does not include" },
        { "aggregate-one-food", "it needs one for each food" },
        { "aggregate-no-serving-size", "the panel has no columns[1].servingSize.amount" },
        { "aggregate-no-amount-per-serving", "the panel has no amountPerServing" },
        { "aggregate-serving-size-label-in-a-column", "prints once, from servingSize.label" },
        { "servings-in-a-dual-column", "which only the aggregate display prints" },
        { "tabular-dual-panel-basis", "each column's prints under its own figure" },
        { "basis-in-a-vertical-dual-column", "only the tabular dual-column display prints" },
        { "dual-one-column", "it needs two or more" },
        { "dual-amount-per-serving", "which the dual-column displays do not print" },
        { "dual-calories-amount", "each column has its own" },
        { "dual-a-value-short", "has 1 values and the panel has 2 columns" },
        { "dual-own-amount", "of its own" },
        { "dual-calories-label-in-a-column", "prints once, from calories.label" },
        { "columns-in-standard", "the panel has columns, which only a dual-column display prints" },
        { "values-in-standard", "has values, which only a dual-column display prints" },
        { "linear-dv-heading", "which the linear display does not print" },
        { "linear-nested-under-a-daily-value", "which has a daily value" },
        { "linear-nested-first", "with no nutrient above it" },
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
            "not-a-display" => Changed(p => p["display"] = "US_FDA_NFP_2020_NOT_A_DISPLAY"),
            "infants-footnote" => Changed(p => p["display"] = PanelDisplays.Infants),
            "aggregate-one-food" => Changed(Aggregate(), p =>
            {
                p["columns"]!.AsArray().RemoveAt(2);
                p["columns"]!.AsArray().RemoveAt(1);
                foreach (JsonNode? row in p["nutrients"]!.AsArray().Concat(p["vitaminsAndMinerals"]!.AsArray()))
                {
                    row!["values"]!.AsArray().RemoveAt(2);
                    row["values"]!.AsArray().RemoveAt(1);
                }
            }),
            "aggregate-no-serving-size" => Changed(Aggregate(), p =>
            {
                p["servingSize"]!.AsObject().Remove("amount");
                p["columns"]![1]!.AsObject().Remove("servingSize");
            }),
            "aggregate-no-amount-per-serving" => Changed(Aggregate(), p => p.Remove("amountPerServing")),
            "aggregate-serving-size-label-in-a-column" => Changed(Aggregate(), p => p["columns"]![0]!["servingSize"]!["label"] = "Serving size"),
            "servings-in-a-dual-column" => Changed(Dual(), p => p["columns"]![0]!["servings"] = "about 2"),
            "tabular-dual-panel-basis" => Changed(TabularDual(), p => p["calories"]!["basis"] = "per serving"),
            "basis-in-a-vertical-dual-column" => Changed(TabularDual(), p => p["display"] = PanelDisplays.DualColumn),
            "dual-one-column" => Changed(Dual(), p => p["columns"]!.AsArray().RemoveAt(1)),
            "dual-amount-per-serving" => Changed(Dual(), p => p["amountPerServing"] = "Amount per serving"),
            "dual-calories-amount" => Changed(Dual(), p => p["calories"]!["amount"] = "170"),
            "dual-a-value-short" => Changed(Dual(), p => p["nutrients"]![3]!["values"]!.AsArray().RemoveAt(1)),
            "dual-own-amount" => Changed(Dual(), p => p["nutrients"]![3]!["amount"] = "0mg"),
            "dual-calories-label-in-a-column" => Changed(Dual(), p => p["columns"]![0]!["calories"]!["label"] = "Calories"),
            "columns-in-standard" => Changed(Dual(), p =>
            {
                p["display"] = PanelDisplays.Standard;
                p["amountPerServing"] = "Amount per serving";
                p["calories"]!["amount"] = "170";
            }),
            "values-in-standard" => Changed(p => p["nutrients"]![0]!["values"] = new JsonArray(new JsonObject { ["amount"] = "13g" })),
            "linear-dv-heading" => Changed(p => p["display"] = PanelDisplays.LinearSmallPackages),
            "linear-nested-under-a-daily-value" => Changed(Linear(), p => p["nutrients"]![7]!["dailyValue"] = "2% DV"),
            "linear-nested-first" => Changed(p =>
            {
                p["display"] = PanelDisplays.LinearSmallPackages;
                p.Remove("dailyValueHeading");
                p["nutrients"]![0]!["level"] = 2;
            }),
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
    public void TheLinearDisplayStringsThePanelAsItsSampleDoes()
    {
        // 101.9(j)(13)(ii)(A)(2)'s sample: one paragraph, a comma after each part, Added Sugars in
        // Total Sugars' parentheses, a period after the last.
        ZoneOutcome outcome = Outcome(Render(Element(width: "3.6in", height: "1.6in"), Linear(), 305, "4in", "2in"));
        Assert.True(outcome.Status == ZoneStatus.Drawn, $"{outcome.Status}: {outcome.Detail}");

        PanelDrawer.Layout layout = Lay(new Rect(0, 0, 3.6 * 96, 1.6 * 96), 203, Read(Linear()));
        NothingOverlaps(layout);
        var lines = Lines(layout);
        Assert.Equal(
            "Nutrition Facts Servings: 6, Serv. size: 1/4 cup (30g), Amount per serving: Calories 170, " +
            "Total Fat 13g (17% DV), Sat. Fat 1.5g (8% DV), Trans Fat 0g, Cholest. 0mg (0% DV), Sodium 95mg (4% DV), " +
            "Total Carb. 7g (3% DV), Fiber 3g (11% DV), Total Sugars 1g (Incl. 0g Added Sugars, 0% DV), Protein 6g, " +
            "Vit. D 0mcg (0% DV), Calcium 70mg (6% DV), Iron 1.1mg (6% DV), Potas. 210mg (4% DV).",
            string.Join(" ", lines.SelectMany(line => line).Select(t => t.Text.Text)));

        // Bold is what 101.9(d)(1)(iv) lists: the heading, the serving size, "Amount per serving",
        // the calories, the names that are not indented and the nutrients' daily values. The
        // sample sets the last two regular; the text says bold.
        foreach (string bold in new[] { "Nutrition Facts", "Serv. size: 1/4 cup (30g),", "Amount per serving:", "Calories", "170,", "Total Fat", "(17% DV),", "(8% DV)," })
        {
            Assert.True(IsBold(Find(layout, bold).Text), $"\"{bold}\" is not bold");
        }

        foreach (string regular in new[] { "Servings: 6,", "13g", "Sat. Fat 1.5g", "Trans Fat 0g,", "Total Sugars 1g (Incl. 0g Added Sugars," })
        {
            Assert.False(IsBold(Find(layout, regular).Text), $"\"{regular}\" is bold");
        }

        Assert.False(IsBold(layout.Texts.Single(t => t.Text.Text.StartsWith("Vit. D 0mcg (0% DV),", StringComparison.Ordinal)).Text), "a vitamin's daily value is bold");

        // Each part moves to the next line whole, so every line ends after one.
        Assert.All(lines, line => Assert.Matches("[,.]$", line[^1].Text.Text));
        Assert.True(lines.Count >= 4);

        // "Calories" at 10 point, its figure at 14 (101.9(d)(1)(iii)), on one baseline; no rule but the box.
        (FormattedText calories, Point caloriesAt) = Find(layout, "Calories");
        (FormattedText figure, Point figureAt) = Find(layout, "170,");
        Assert.Equal(caloriesAt.Y + calories.Baseline, figureAt.Y + figure.Baseline, 3);
        Assert.InRange(figure.Height / calories.Height, 1.3, 1.45);
        Assert.Equal(4, layout.Rules.Count);
    }

    [Fact]
    public void ALinearPartWiderThanALineBreaksBetweenItsWordsAndAWordWiderThanThePanelIsRefused()
    {
        // 1.3": "Total Sugars 1g (Incl. 0g Added Sugars, 0% DV)," is wider than a line.
        PanelDrawer.Layout layout = Lay(new Rect(0, 0, 1.3 * 96, 4 * 96), 203, Read(Linear()));
        NothingOverlaps(layout);
        Assert.All(layout.Texts, t => Assert.True(t.Origin.X + t.Text.Width <= (1.3 * 96) + 0.01, $"\"{t.Text.Text}\" runs past the panel"));
        string all = string.Join(" ", Lines(layout).SelectMany(line => line).Select(t => t.Text.Text));
        Assert.Contains("Total Sugars 1g (Incl. 0g Added Sugars, 0% DV), Protein 6g,", all, StringComparison.Ordinal);

        (FaceMetrics regular, FaceMetrics bold) = Arial2();
        (PanelDrawer.Layout? none, string? refusal) = PanelDrawer.Lay(Read(Linear()), regular, bold, new Rect(0, 0, 0.6 * 96, 4 * 96), 203, RulePack.UsFda.NutritionFacts.AppendixB);
        Assert.Null(none);
        Assert.Contains("\"Nutrition\" needs", refusal, StringComparison.Ordinal);
        Assert.Contains("make the element wider", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void InTheLinearDisplayAStatementAndTheFootnoteFollowOnLinesOfTheirOwn()
    {
        string json = Changed(Linear(), p =>
        {
            p["notSignificantSource"] = "Not a significant source of other nutrients";
            p["footnote"] = "*% DV = % Daily Value";
        });
        PanelDrawer.Layout layout = Lay(new Rect(0, 0, 3.6 * 96, 2 * 96), 203, Read(json));
        NothingOverlaps(layout);
        (_, Point potassium) = layout.Texts.Single(t => t.Text.Text.EndsWith("Potas. 210mg (4% DV).", StringComparison.Ordinal));
        (_, Point statement) = Find(layout, "Not a significant source of other nutrients");
        (_, Point footnote) = Find(layout, "*% DV = % Daily Value");
        Assert.True(statement.Y > potassium.Y && footnote.Y > statement.Y);
        Assert.Equal(statement.X, footnote.X, 3);
        Assert.Equal(Lines(layout)[0][0].Origin.X, statement.X, 3);
    }

    /// <summary>The vertical lines between a dual-column panel's columns, left to right: tall rules inside its box.</summary>
    private static List<Rect> ColumnLines(PanelDrawer.Layout layout, Rect box) =>
        [.. layout.Rules.Where(r => r.Height > r.Width && r.X > box.X + 2 && r.Right < box.Right - 2).OrderBy(r => r.X)];

    [Fact]
    public void ADualColumnPanelSetsEachColumnsFiguresBesideTheNamesBetweenVerticalLines()
    {
        // 101.9(e)(6)(i)'s sample, per serving and per container. In Arial at the 1/16" floor it needs about 2.7" inside its box.
        var box = new Rect(10, 10, 3.0 * 96, 6 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(Dual()));
        NothingOverlaps(layout);

        // (e)(3), (e)(6): the columns "separated by vertical lines", drawn as the hairline is, one dot at 203 dpi.
        List<Rect> lines = ColumnLines(layout, box);
        Assert.Equal(2, lines.Count);
        Assert.All(lines, line => Assert.Equal(1, Math.Round(line.Width * 203 / 96)));
        (double first, double second) = (lines[0].X, lines[1].X);

        bool Between(string text, double left, double right) =>
            layout.Texts.Where(t => t.Text.Text == text).Any(t => t.Origin.X > left && t.Origin.X + t.Text.Width < right);

        foreach (string name in new[] { "Calories", "Total Fat", "Incl. Added Sugars", "Total Carb.", "Potassium" })
        {
            Assert.True(Between(name, box.X, first), $"\"{name}\" is among the names, left of the first line");
        }

        foreach (string text in new[] { "Per serving", "170", "13g", "17%", "% DV*", "210mg" })
        {
            Assert.True(Between(text, first, second), $"\"{text}\" is in the first column");
        }

        foreach (string text in new[] { "340", "26g", "34%", "% DV*", "420mg" })
        {
            Assert.True(Between(text, second, box.Right), $"\"{text}\" is in the second column");
        }

        // "Calories" stands on its figures' baseline, as the samples set it.
        double Baseline(string text) => Find(layout, text).Origin.Y + Find(layout, text).Text.Baseline;
        Assert.Equal(Baseline("Calories"), Baseline("170"), 3);
        Assert.Equal(Baseline("Calories"), Baseline("340"), 3);

        // The bars and hairlines across the columns stop short of the lines; the bar over them and the one under them do not.
        foreach (Rect rule in layout.Rules.Where(r => r.Width > r.Height && r.Y > lines[0].Y && r.Bottom < lines[0].Bottom))
        {
            Assert.All(lines, line => Assert.False(rule.X < line.X && rule.Right > line.Right, $"the rule at {rule} crosses the line at {line.X}"));
        }

        Assert.Equal(3, layout.Rules.Count(r => r.Width > r.Height && Math.Round(r.Height * 203 / 96) == 8 && r.Y > lines[0].Y && r.Bottom < lines[0].Bottom));

        // Bold is (d)(1)(iv)'s: the column headings stand in for "Amount per serving"; the amounts and the vitamins' daily values are not bold.
        foreach (string text in new[] { "Per serving", "Per", "% DV*", "Total Fat", "17%", "34%", "170", "Calories" })
        {
            Assert.True(IsBold(layout.Texts.First(t => t.Text.Text == text).Text), $"\"{text}\" is bold");
        }

        foreach (string text in new[] { "13g", "26g", "Saturated Fat", "Vitamin D", "12%" })
        {
            Assert.False(IsBold(layout.Texts.First(t => t.Text.Text == text).Text), $"\"{text}\" is not bold");
        }

        ZoneOutcome outcome = Outcome(Render(Element(width: "3in", height: "5.6in"), Dual(), 203));
        Assert.True(outcome.Status == ZoneStatus.Drawn, $"{outcome.Status}: {outcome.Detail}");
        Assert.EndsWith("in 2 columns (Per serving, Per container)", outcome.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void AColumnsHeadingWrapsToItsColumnAndTheHeadingsEndOnOneBaseline()
    {
        // 101.9(e)(5)'s sample, two forms of the same food; its headings take two lines each there too.
        var box = new Rect(0, 0, 3.0 * 96, 6 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(Dual(PanelDisplays.DualColumnTwoForms, "Per 1/4 cup dry mix", "Per baked portion")));
        NothingOverlaps(layout);
        List<Rect> lines = ColumnLines(layout, box);

        (FormattedText Text, Point Origin) dryMix = Find(layout, "dry mix");
        (FormattedText Text, Point Origin) portion = Find(layout, "portion");
        Assert.Equal(dryMix.Origin.Y + dryMix.Text.Baseline, portion.Origin.Y + portion.Text.Baseline, 3);
        Assert.True(Find(layout, "Per 1/4 cup").Origin.Y < dryMix.Origin.Y);

        // Each line is set right in its column, as its figure is.
        double RightEdge(string text) => Find(layout, text).Origin.X + Find(layout, text).Text.Width;
        Assert.Equal(RightEdge("170"), RightEdge("dry mix"), 3);
        Assert.Equal(RightEdge("340"), RightEdge("portion"), 3);
        Assert.True(Find(layout, "Per baked").Origin.X > lines[1].Right);
    }

    [Fact]
    public void ADualColumnPanelMayHaveMoreColumnsAndOneWithoutRoomIsRefused()
    {
        // (e)(1): "two or more column headings".
        NutritionPanel three = Read(Changed(Dual(PanelDisplays.DualColumnTwoForms), p =>
        {
            p["columns"]!.AsArray().Add(new JsonObject { ["heading"] = "Per 100g", ["calories"] = new JsonObject { ["amount"] = "570" } });
            foreach (JsonNode? row in p["nutrients"]!.AsArray().Concat(p["vitaminsAndMinerals"]!.AsArray()))
            {
                row!["values"]!.AsArray().Add(new JsonObject { ["amount"] = "1g" });
            }
        }));
        var wide = new Rect(0, 0, 4.0 * 96, 6 * 96);
        PanelDrawer.Layout layout = Lay(wide, 203, three);
        NothingOverlaps(layout);
        Assert.Equal(3, ColumnLines(layout, wide).Count);

        ZoneOutcome narrow = Outcome(Render(Element(width: "2.5in"), Dual(), 203));
        Assert.Equal(ZoneStatus.Refused, narrow.Status);
        Assert.Contains("a line across the names and 2 columns needs", narrow.Detail, StringComparison.Ordinal);
        Assert.Contains("make the element wider", narrow.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ATabularDualColumnPanelSetsEachFigureOverItsBasisAndTheVitaminsInTheColumns()
    {
        // 101.9(e)(6)(ii)'s sample. In Arial at the 1/16" floor it needs about 7.4" of width.
        var box = new Rect(10, 10, 7.6 * 96, 3 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(TabularDual()));
        NothingOverlaps(layout);
        (FormattedText Text, Point Origin) At(string text) => Find(layout, text);
        double Right(string text) => At(text).Origin.X + At(text).Text.Width;
        double Baseline((FormattedText Text, Point Origin) t) => t.Origin.Y + t.Text.Baseline;

        // In the block: "Calories" over the figures side by side, each over its basis, a line between them.
        Assert.True(Baseline(At("Calories")) < At("170").Origin.Y + At("170").Text.Baseline - At("170").Text.Extent);
        Assert.Equal(Baseline(At("170")), Baseline(At("340")), 3);
        Assert.Equal(At("170").Origin.X, At("per serving").Origin.X, 3);
        Assert.Equal(At("340").Origin.X, At("per container").Origin.X, 3);
        Assert.True(Baseline(At("per serving")) > Baseline(At("170")));
        List<Rect> lines = ColumnLines(layout, box);
        Assert.Equal(2, lines.Count);
        Assert.True(lines[0].X > Right("per serving") && lines[0].Right < At("340").Origin.X, "a line between the figures");

        // Two groups with a line between them, and none between a group's own columns.
        Assert.True(lines[1].X > Right("34%") && lines[1].Right < At("Total Carb.").Origin.X, "a line between the groups");
        Assert.DoesNotContain(layout.Rules, r => r.Height > r.Width && r.X > Right("17%") && r.Right < At("26g").Origin.X);

        // Each column's heading over the Daily Value heading, in both groups, on one baseline.
        List<(FormattedText Text, Point Origin)> dv = [.. layout.Texts.Where(t => t.Text.Text == "% DV*")];
        Assert.Equal(4, dv.Count);
        Assert.All(dv, t => Assert.Equal(Baseline(dv[0]), Baseline(t), 3));
        Assert.Equal(2, layout.Texts.Count(t => t.Text.Text == "Per serving"));

        // The vitamins and minerals in the same columns, shared between the groups, as the sample shares them.
        Assert.True(Right("Calcium") < lines[1].X && At("Iron").Origin.X > lines[1].Right);
        Assert.True(At("70mg").Origin.X > Right("Calcium") && Right("140mg") < lines[1].X);

        // Bold is (d)(1)(iv)'s, and the bases', as the tabular samples set them.
        foreach (string text in new[] { "Calories", "170", "per serving", "Per serving", "% DV*", "Total Fat", "17%", "34%" })
        {
            Assert.True(IsBold(layout.Texts.First(t => t.Text.Text == text).Text), $"\"{text}\" is bold");
        }

        foreach (string text in new[] { "13g", "Vitamin D", "70mg", "12%" })
        {
            Assert.False(IsBold(layout.Texts.First(t => t.Text.Text == text).Text), $"\"{text}\" is not bold");
        }

        ZoneOutcome narrow = Outcome(Render(Element(width: "6.4in", height: "2.6in"), TabularDual(), 203, "7in", "3in"));
        Assert.Equal(ZoneStatus.Refused, narrow.Status);
        Assert.Contains("the tabular panel needs", narrow.Detail, StringComparison.Ordinal);
        Assert.Contains("make the element wider", narrow.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void AnAggregatePanelSetsEachFoodInAColumnUnderItsNameBesideTheHeading()
    {
        // 101.9(d)(13)(ii)'s sample, three foods. In Arial at the 1/16" floor it needs about 3.9" of width.
        var box = new Rect(10, 10, 4.2 * 96, 6 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(Aggregate()));
        NothingOverlaps(layout);
        (FormattedText Text, Point Origin) At(string text) => Find(layout, text);
        Rect Ink(string text) => At(text).Text.BuildGeometry(At(text).Origin).Bounds;
        double Right(string text) => At(text).Origin.X + At(text).Text.Width;
        double Baseline(string text) => At(text).Origin.Y + At(text).Text.Baseline;

        // A vertical line before each food's column, from the panel's top beside the heading to its last mineral.
        List<Rect> lines = ColumnLines(layout, box);
        Assert.Equal(3, lines.Count);
        Assert.All(lines, line => Assert.True(line.Y <= Ink("Nutrition Facts").Top && line.X > Ink("Nutrition Facts").Right, $"the line at {line} starts beside the heading"));
        Assert.All(lines, line => Assert.True(line.Bottom >= Ink("Potassium").Bottom, $"the line at {line} reaches the last mineral"));
        double ColumnRight(int i) => i + 1 < lines.Count ? lines[i + 1].X : box.Right;
        bool In(string text, int i) => layout.Texts.Any(t => t.Text.Text == text && t.Origin.X > lines[i].Right && t.Origin.X + t.Text.Width < ColumnRight(i));

        // Each food's name beside the heading, set right and wrapped to its column, the last lines on the heading's baseline.
        Assert.True(In("Roasted", 0) && In("Almonds", 0) && In("Salted", 1) && In("Cashews", 1) && In("Trail Mix", 2));
        foreach (string last in new[] { "Almonds", "Cashews", "Trail Mix" })
        {
            Assert.Equal(Baseline("Nutrition Facts"), Baseline(last), 3);
        }

        Assert.True(Baseline("Roasted") < Baseline("Almonds"));
        Assert.Equal(Right("Almonds"), Right("Roasted"), 3);

        // The servings and the serving size: the panel's on the left, "1/4 cup" set right of the names; each food's in its column.
        foreach ((string text, int column) in new[] { ("about 8", 0), ("(30g)", 0), ("170", 0), ("about 6", 1), ("(28g)", 1), ("340", 1), ("about 4", 2), ("(35g)", 2), ("150", 2) })
        {
            Assert.True(In(text, column), $"\"{text}\" is in column {column}");
        }

        Assert.Equal(Baseline("Servings per container"), Baseline("about 8"), 3);
        Assert.Equal(Baseline("Serving size"), Baseline("(35g)"), 3);
        Assert.Equal(Baseline("Serving size"), Baseline("1/4 cup"), 3);
        Assert.True(Right("1/4 cup") < lines[0].X);

        // "Amount per serving" over "Calories", which stands on its figures' baseline, as the sample sets it.
        Assert.True(Baseline("Amount per serving") < Baseline("Calories"));
        Assert.Equal(Baseline("Calories"), Baseline("170"), 3);
        Assert.Equal(Baseline("Calories"), Baseline("150"), 3);
        Assert.Equal(3, layout.Texts.Count(t => t.Text.Text == "% DV*"));

        // The vitamins and minerals in the same columns, and the footnote beneath them across the panel.
        Assert.True(Right("Potassium") < lines[0].X && In("210mg", 0) && In("420mg", 1));
        (FormattedText Text, Point Origin) note = layout.Texts.Single(t => t.Text.Text.StartsWith("*The % Daily Value", StringComparison.Ordinal));
        Assert.True(note.Origin.Y > lines[0].Bottom && note.Origin.X < lines[0].X && note.Origin.X + note.Text.Width > lines[2].X);

        // Bold is (d)(1)(iv)'s and (d)(3)(ii)'s: each food's weight with the serving size; its name and amounts not.
        foreach (string text in new[] { "Nutrition Facts", "Serving size", "1/4 cup", "(30g)", "Amount per serving", "Calories", "170", "% DV*", "Total Fat", "17%" })
        {
            Assert.True(IsBold(layout.Texts.First(t => t.Text.Text == text).Text), $"\"{text}\" is bold");
        }

        foreach (string text in new[] { "Roasted", "Trail Mix", "Servings per container", "about 8", "13g", "Saturated Fat", "Vitamin D", "12%" })
        {
            Assert.False(IsBold(layout.Texts.First(t => t.Text.Text == text).Text), $"\"{text}\" is not bold");
        }

        ZoneOutcome outcome = Outcome(Render(Element(width: "4.2in", height: "5.6in"), Aggregate(), 203, "4.6in", "6in"));
        Assert.True(outcome.Status == ZoneStatus.Drawn, $"{outcome.Status}: {outcome.Detail}");
        Assert.EndsWith("in 3 columns (Roasted Almonds, Salted Cashews, Trail Mix)", outcome.Text, StringComparison.Ordinal);

        ZoneOutcome narrow = Outcome(Render(Element(width: "3.2in"), Aggregate(), 203));
        Assert.Equal(ZoneStatus.Refused, narrow.Status);
        Assert.Contains("a line across the names and 3 foods' columns needs", narrow.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void WhereTheFoodsServingSizesDoNotFitTheyAndTheLabelGoToEightPoint()
    {
        // Each food's whole serving size in its column, none shared: at 10 point they set the columns' width.
        NutritionPanel panel = Read(Changed(Aggregate(), p =>
        {
            p["servingSize"]!.AsObject().Remove("amount");
            p["columns"]![0]!["servingSize"]!["amount"] = "1/4 cup (30g)";
            p["columns"]![1]!["servingSize"]!["amount"] = "1/4 cup (28g)";
            p["columns"]![2]!["servingSize"]!["amount"] = "1/3 cup (35g)";
        }));
        (FaceMetrics regular, FaceMetrics bold) = Arial2();
        double Height(PanelDrawer.Layout layout, string text) => layout.Texts.First(t => t.Text.Text == text).Text.Height;

        PanelDrawer.Layout wide = Lay(new Rect(0, 0, 6 * 96, 6 * 96), 203, panel);
        PanelDrawer.Layout? narrowest = null;
        for (double inches = 6; inches > 3; inches -= 0.02)
        {
            (PanelDrawer.Layout? layout, _) = PanelDrawer.Lay(panel, regular, bold, new Rect(0, 0, inches * 96, 6 * 96), 203, RulePack.UsFda.NutritionFacts.AppendixB);
            if (layout is null)
            {
                break;
            }

            narrowest = layout;
        }

        // 101.9(d)(3)(ii): "If the 'Serving size' declaration does not fit ... no smaller than 8 point", its label with it.
        Assert.NotNull(narrowest);
        Assert.True(Height(narrowest, "1/4 cup (30g)") < Height(wide, "1/4 cup (30g)"));
        Assert.Equal(Height(narrowest, "1/4 cup (30g)"), Height(narrowest, "Serving size"), 3);
        Assert.Equal(Height(wide, "1/4 cup (30g)"), Height(wide, "Serving size"), 3);
    }

    /// <summary>
    /// The sample in the side-by-side display, worded as (d)(12)'s side-by-side sample is: "Vit. D"
    /// and "Potas.", which (j)(13)(ii)(B) allows there too.
    /// </summary>
    private static string SideBySide() => Changed(p =>
    {
        p["display"] = PanelDisplays.SideBySide;
        p["vitaminsAndMinerals"]![0]!["name"] = "Vit. D";
        p["vitaminsAndMinerals"]![3]!["name"] = "Potas.";
    });

    [Fact]
    public void TheSideBySideDisplaySetsTheVitaminsAndMineralsTwoToALine()
    {
        // (d)(12)'s side-by-side sample. In Arial at the 1/16" floor it needs about 2.0" of width, as the standard display does.
        var box = new Rect(10, 10, 2.8 * 96, 6 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(SideBySide()));
        NothingOverlaps(layout);
        (FormattedText Text, Point Origin) At(string text) => Find(layout, text);
        double Right(string text) => At(text).Origin.X + At(text).Text.Width;
        double Baseline(string text) => At(text).Origin.Y + At(text).Text.Baseline;

        // (d)(8): "vitamin D and calcium ... on the first line and iron and potassium ... on the second".
        Assert.Equal(Baseline("Vit. D 0mcg 0%"), Baseline("Calcium 70mg 6%"), 3);
        Assert.Equal(Baseline("Iron 1.1mg 6%"), Baseline("Potas. 210mg 4%"), 3);
        Assert.True(Baseline("Iron 1.1mg 6%") > Baseline("Vit. D 0mcg 0%"));

        // The first of each pair set left, the second set right, a bullet between them at one place on both lines.
        Assert.Equal(At("Total Fat 13g").Origin.X, At("Vit. D 0mcg 0%").Origin.X, 3);
        Assert.Equal(At("Total Fat 13g").Origin.X, At("Iron 1.1mg 6%").Origin.X, 3);
        Assert.Equal(Right("17%"), Right("Calcium 70mg 6%"), 3);
        Assert.Equal(Right("17%"), Right("Potas. 210mg 4%"), 3);
        List<(FormattedText Text, Point Origin)> bullets = [.. layout.Texts.Where(t => t.Text.Text == "\u2022")];
        Assert.Equal(2, bullets.Count);
        Assert.Equal(bullets[0].Origin.X, bullets[1].Origin.X, 3);
        Assert.True(bullets[0].Origin.X > Right("Vit. D 0mcg 0%") && bullets[0].Origin.X + bullets[0].Text.Width < At("Calcium 70mg 6%").Origin.X);
        Assert.All(new[] { "Vit. D 0mcg 0%", "Calcium 70mg 6%" }, text => Assert.False(IsBold(At(text).Text), $"\"{text}\" is not bold"));

        // Two lines fewer than the standard display, the rest as it is.
        PanelDrawer.Layout standard = Lay(box, 203, Read(Changed(SideBySide(), p => p["display"] = PanelDisplays.Standard)));
        Assert.True(layout.Height < standard.Height - (2 * 8 * 96 / 72.0), $"{layout.Height / 96:0.00}\" against {standard.Height / 96:0.00}\"");
        Assert.Equal(standard.Texts.Count(t => t.Text.Text.StartsWith("*The % Daily Value", StringComparison.Ordinal)), layout.Texts.Count(t => t.Text.Text.StartsWith("*The % Daily Value", StringComparison.Ordinal)));

        // An odd one out goes alone on the last line, with no bullet.
        PanelDrawer.Layout five = Lay(box, 203, Read(Changed(SideBySide(), p => p["vitaminsAndMinerals"]!.AsArray().Add(new JsonObject { ["name"] = "Thiamin", ["dailyValue"] = "15%" }))));
        NothingOverlaps(five);
        Assert.Equal(2, five.Texts.Count(t => t.Text.Text == "\u2022"));
        (FormattedText Text, Point Origin) thiamin = Find(five, "Thiamin 15%");
        Assert.Equal(Find(five, "Iron 1.1mg 6%").Origin.X, thiamin.Origin.X, 3);
        Assert.True(thiamin.Origin.Y > Find(five, "Iron 1.1mg 6%").Origin.Y);

        // Without the abbreviations the pairs are the widest lines: in Arial about 2.45" with the box.
        string unabbreviated = Changed(SideBySide(), p =>
        {
            p["vitaminsAndMinerals"]![0]!["name"] = "Vitamin D";
            p["vitaminsAndMinerals"]![3]!["name"] = "Potassium";
        });
        ZoneOutcome wide = Outcome(Render(Element(width: "2.5in"), unabbreviated, 203));
        Assert.True(wide.Status == ZoneStatus.Drawn, $"{wide.Status}: {wide.Detail}");
        ZoneOutcome narrow = Outcome(Render(Element(width: "2.4in"), unabbreviated, 203));
        Assert.Equal(ZoneStatus.Refused, narrow.Status);
        Assert.Contains("the vitamins and minerals two to a line needs", narrow.Detail, StringComparison.Ordinal);
    }

    /// <summary>
    /// The samples for voluntary provisions, for infants through 12 months and for children 1
    /// through 3 years are the standard vertical display; what differs is what each says, which is
    /// the panel's: here an infants' panel without its footnote, as (j)(5)(ii)(A) has it.
    /// </summary>
    [Theory]
    [InlineData(PanelDisplays.VoluntaryElements)]
    [InlineData(PanelDisplays.Infants)]
    [InlineData(PanelDisplays.Children)]
    public void TheStandardDisplaysOtherSamplesAreDrawnAsItIs(string display)
    {
        string panel = Changed(p =>
        {
            p["display"] = display;
            if (display == PanelDisplays.Infants)
            {
                p.Remove("footnote");
                p["dailyValueHeading"] = "% Daily Value";
            }
        });
        var box = new Rect(10, 10, 2.8 * 96, 6 * 96);
        PanelDrawer.Layout drawn = Lay(box, 203, Read(panel));
        PanelDrawer.Layout standard = Lay(box, 203, Read(Changed(panel, p => p["display"] = PanelDisplays.Standard)));
        Assert.Equal(standard.Texts.Select(t => (t.Text.Text, t.Origin)), drawn.Texts.Select(t => (t.Text.Text, t.Origin)));
        Assert.Equal(standard.Rules, drawn.Rules);
        Assert.Equal(standard.Height, drawn.Height, 3);
    }

    [Fact]
    public void WithoutAFootnoteThePanelEndsAtItsLastMineralWithNoBarBelow()
    {
        // 101.9(j)(5)(ii)(B)'s sample: the box closes under Potassium.
        var box = new Rect(10, 10, 2.8 * 96, 6 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(Changed(p =>
        {
            p["display"] = PanelDisplays.Infants;
            p.Remove("footnote");
        })));
        NothingOverlaps(layout);
        (FormattedText Text, Point Origin) last = layout.Texts.Single(t => t.Text.Text.StartsWith("Potassium", StringComparison.Ordinal));
        Rect potassium = last.Text.BuildGeometry(last.Origin).Bounds;
        Assert.DoesNotContain(layout.Rules, r => r.Width > r.Height && r.Y > potassium.Bottom && r.Bottom < box.Y + layout.Height - 2);
    }

    [Fact]
    public void TheCaloriesPerGramWrapUnderTheFootnoteAfterAHairline()
    {
        // (d)(12)'s sample with voluntary provisions: "Calories per gram:" over "Fat 9 • Carbohydrate 4 • Protein 4".
        const string perGram = "Calories per gram: Fat 9 \u2022 Carbohydrate 4 \u2022 Protein 4";
        var box = new Rect(10, 10, 2.2 * 96, 7 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(Changed(p =>
        {
            p["display"] = PanelDisplays.VoluntaryElements;
            p["nutrients"]!.AsArray().Insert(3, new JsonObject { ["name"] = "Polyunsaturated Fat", ["amount"] = "3g", ["level"] = 1 });
            p["vitaminsAndMinerals"]!.AsArray().Add(new JsonObject { ["name"] = "Thiamin", ["amount"] = "0.1mg", ["dailyValue"] = "8%" });
            p["caloriesPerGram"] = perGram;
        })));
        NothingOverlaps(layout);
        (FormattedText Text, Point Origin) text = Find(layout, perGram);
        (FormattedText Text, Point Origin) note = layout.Texts.Single(t => t.Text.Text.StartsWith("*The % Daily Value", StringComparison.Ordinal));
        Rect ink = text.Text.BuildGeometry(text.Origin).Bounds;
        Rect noteInk = note.Text.BuildGeometry(note.Origin).Bounds;

        // More than one line, where one line was refused before, inside the panel, beneath the footnote with a hairline between them.
        Assert.True(text.Text.Height > 1.5 * Find(layout, "Polyunsaturated Fat 3g").Text.Height, "the calories per gram wrap");
        Assert.True(ink.Left >= box.X && ink.Right <= box.Right && ink.Bottom <= box.Y + layout.Height);
        Assert.Contains(layout.Rules, r => r.Width > r.Height && Math.Round(r.Height * 203 / 96) == 1 && r.Y > noteInk.Bottom && r.Bottom < ink.Top);
        Assert.False(IsBold(Find(layout, "Polyunsaturated Fat 3g").Text), "an indented voluntary nutrient is not bold");
    }

    /// <summary>The panel with its calories per gram in columns, fat's figure made two digits so their alignment shows.</summary>
    private static string PerGramInColumns(string panel) => Changed(panel, p =>
    {
        p["caloriesPerGram"] = "Calories per gram:";
        p["caloriesPerGramLines"] = new JsonArray(
            new JsonObject { ["label"] = "Fat", ["amount"] = "10" },
            new JsonObject { ["label"] = "Carbohydrate", ["amount"] = "4" },
            new JsonObject { ["label"] = "Protein", ["amount"] = "4" });
    });

    private static string PanelIn(string display) => display switch
    {
        PanelDisplays.Tabular => Tabular(),
        PanelDisplays.Simplified => Simplified(),
        PanelDisplays.SideBySide => SideBySide(),
        PanelDisplays.DualColumn => Dual(),
        PanelDisplays.TabularDualColumn => TabularDual(),
        PanelDisplays.Aggregate => Aggregate(),
        PanelDisplays.LinearSmallPackages => Linear(),
        _ => Changed(p => p["display"] = display),
    };

    [Theory]
    [InlineData(PanelDisplays.Standard, 2.8)]
    [InlineData(PanelDisplays.VoluntaryElements, 2.8)]
    [InlineData(PanelDisplays.SideBySide, 2.8)]
    [InlineData(PanelDisplays.Simplified, 2.8)]
    [InlineData(PanelDisplays.DualColumn, 4)]
    [InlineData(PanelDisplays.Aggregate, 4.5)]
    [InlineData(PanelDisplays.Tabular, 7)]
    [InlineData(PanelDisplays.TabularDualColumn, 9)]
    public void TheCaloriesPerGramInColumnsAreALineEachUnderTheirHeading(string display, double inches)
    {
        // 101.9(d)(10): "vertically in columns", under a hairline.
        var box = new Rect(10, 10, inches * 96, 8 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(PerGramInColumns(PanelIn(display))));
        NothingOverlaps(layout);

        int at = layout.Texts.ToList().FindIndex(t => t.Text.Text == "Calories per gram:");
        (string Text, Rect Ink, Point Origin)[] drawn =
            [.. layout.Texts.Skip(at).Take(7).Select(t => (t.Text.Text, t.Text.BuildGeometry(t.Origin).Bounds, t.Origin))];
        Assert.Equal(["Calories per gram:", "Fat", "10", "Carbohydrate", "4", "Protein", "4"], drawn.Select(t => t.Text));

        // The names under the heading, in one column; the figures in the next, their right edges together.
        Assert.All(new[] { 1, 3, 5 }, i => Assert.Equal(drawn[0].Origin.X, drawn[i].Origin.X, 6));
        double[] rights = [.. new[] { 2, 4, 6 }.Select(i => layout.Texts[at + i].Origin.X + layout.Texts[at + i].Text.Width)];
        Assert.All(rights, right => Assert.Equal(rights[0], right, 6));
        Assert.True(drawn[2].Ink.Left > drawn[3].Ink.Right, "the figures' column clears the longest name");

        // A line each, a name level with its figure.
        foreach (int i in new[] { 1, 3, 5 })
        {
            Assert.Equal(drawn[i].Origin.Y, drawn[i + 1].Origin.Y, 6);
            Assert.True(drawn[i].Ink.Top > drawn[i == 1 ? 0 : i - 2].Ink.Bottom, $"{drawn[i].Text} is on a line of its own");
        }

        Assert.True(drawn[6].Ink.Bottom < box.Y + layout.Height, "the last line is inside the box");
        Assert.Contains(layout.Rules, r => r.Width > r.Height && Math.Round(r.Height * 203 / 96) == 1 && r.Bottom < drawn[0].Ink.Top && r.Y > drawn[0].Ink.Top - 12);
    }

    [Fact]
    public void TheCaloriesPerGramInColumnsAreRefusedWhereTheyCannotBeDrawnOrRead()
    {
        Assert.Contains("which the linear display does not print", Read(PerGramInColumns(Linear())).Problem(), StringComparison.Ordinal);
        Assert.Contains("no caloriesPerGram to say what they are", Read(Changed(PerGramInColumns(Sample().ToJson()), p => p.Remove("caloriesPerGram"))).Problem(), StringComparison.Ordinal);
        Assert.Contains("no caloriesPerGramLines[1].amount", Read(Changed(PerGramInColumns(Sample().ToJson()), p => p["caloriesPerGramLines"]![1]!.AsObject().Remove("amount"))).Problem(), StringComparison.Ordinal);
        Assert.Contains("no caloriesPerGramLines[2].label", Read(Changed(PerGramInColumns(Sample().ToJson()), p => p["caloriesPerGramLines"]![2] = null)).Problem(), StringComparison.Ordinal);

        (FaceMetrics regular, FaceMetrics bold) = Arial2();
        string wide = Changed(PerGramInColumns(Sample().ToJson()), p => p["caloriesPerGramLines"]![0]!["label"] = "Fat, of which the medium-chain triglycerides are most of it, by weight");
        (PanelDrawer.Layout? layout, string? refusal) =
            PanelDrawer.Lay(Read(wide), regular, bold, new Rect(10, 10, 2.8 * 96, 8 * 96), 203, RulePack.UsFda.NutritionFacts.AppendixB);
        Assert.Null(layout);
        Assert.Contains("The calories per gram in columns needs", refusal, StringComparison.Ordinal);
    }

    [Fact]
    public void ALineTooWideWrapsWithItsDailyValueOnTheFirstLineAndTheRestAStepIn()
    {
        // (d)(12)'s sample with voluntary provisions: "Folate 200mcg DFE  50%" over
        // "(120mcg folic acid)", which starts where "Saturated Fat" does.
        string folate = Changed(p =>
        {
            p["display"] = PanelDisplays.VoluntaryElements;
            p["vitaminsAndMinerals"]!.AsArray().Add(new JsonObject { ["name"] = "Folate", ["amount"] = "200mcg DFE (120mcg folic acid)", ["dailyValue"] = "50%" });
            p["vitaminsAndMinerals"]!.AsArray().Add(new JsonObject { ["name"] = "Zinc", ["amount"] = "3mg", ["dailyValue"] = "25%" });
        });
        var box = new Rect(10, 10, 2.2 * 96, 7 * 96);
        PanelDrawer.Layout layout = Lay(box, 203, Read(folate));
        NothingOverlaps(layout);

        List<(FormattedText Text, Point Origin)> texts = [.. layout.Texts];
        int start = texts.FindIndex(t => t.Text.Text.StartsWith("Folate", StringComparison.Ordinal));
        int zinc = texts.FindIndex(t => t.Text.Text.StartsWith("Zinc", StringComparison.Ordinal));
        (FormattedText Text, Point Origin) dv = texts[start + 1];
        List<(FormattedText Text, Point Origin)> lines = [texts[start], .. texts[(start + 2)..zinc]];
        Assert.Equal(["Folate 200mcg DFE", "(120mcg folic acid)"], lines.Select(l => l.Text.Text));

        // The daily value on the first line's baseline, at the right; the rest a step in, as "Saturated Fat" is.
        Assert.Equal("50%", dv.Text.Text);
        Assert.Equal(lines[0].Origin.Y + lines[0].Text.Baseline, dv.Origin.Y + dv.Text.Baseline, 3);
        Assert.Equal(Find(layout, "17%").Origin.X + Find(layout, "17%").Text.Width, dv.Origin.X + dv.Text.Width, 1);
        Assert.All(lines.Skip(1), l => Assert.Equal(Find(layout, "Saturated Fat 1.5g").Origin.X, l.Origin.X, 3));
        Assert.All(lines, l => Assert.True(l.Text.BuildGeometry(l.Origin).Bounds.Right <= box.Right));

        // No hairline between the lines; one between the last and Zinc.
        Rect first = lines[0].Text.BuildGeometry(lines[0].Origin).Bounds;
        Rect last = lines[^1].Text.BuildGeometry(lines[^1].Origin).Bounds;
        Rect zincInk = texts[zinc].Text.BuildGeometry(texts[zinc].Origin).Bounds;
        Assert.DoesNotContain(layout.Rules, r => r.Width > r.Height && r.Y > first.Top && r.Bottom < last.Bottom);
        Assert.Contains(layout.Rules, r => r.Width > r.Height && r.Y > last.Bottom && r.Bottom < zincInk.Top);

        // A word too wide for its line cannot wrap: refused, with the width that fits it.
        string word = Changed(folate, p => p["vitaminsAndMinerals"]![4]!["amount"] = "200mcgDFE(120mcgfolicacid)(120mcgfolicacid)");
        ZoneOutcome narrow = Outcome(Render(Element(width: "2.2in"), word, 203));
        Assert.Equal(ZoneStatus.Refused, narrow.Status);
        Match needs = Regex.Match(narrow.Detail!, "wrapped, needs ([0-9.]+)\" of width at [0-9.]+ pt, and the panel has ([0-9.]+)\"");
        Assert.True(needs.Success, narrow.Detail);
        double more = double.Parse(needs.Groups[1].Value, CultureInfo.InvariantCulture) - double.Parse(needs.Groups[2].Value, CultureInfo.InvariantCulture);
        ZoneOutcome enough = Outcome(Render(Element(width: $"{(2.2 + more + 0.005).ToString("0.000", CultureInfo.InvariantCulture)}in"), word, 203));
        Assert.True(enough.Status == ZoneStatus.Drawn, $"{enough.Status}: {enough.Detail}");
        ZoneOutcome short1 = Outcome(Render(Element(width: $"{(2.2 + more - 0.02).ToString("0.000", CultureInfo.InvariantCulture)}in"), word, 203));
        Assert.Equal(ZoneStatus.Refused, short1.Status);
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
