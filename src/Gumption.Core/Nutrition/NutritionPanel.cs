using System.Text.Json;
using System.Text.Json.Serialization;
using Gumption.Data;
using Gumption.Typography.Rules;

namespace Gumption.Nutrition;

/// <summary>
/// A finished Nutrition Facts panel: every word and figure as it prints, already rounded, in
/// the order it prints. The one contract between whatever decides what a panel says, Larder
/// or a site's own figures, and Gumption, which draws it (D3, D22).
/// </summary>
/// <remarks>
/// <para>
/// <b>Text, not numbers.</b> A figure arrives as it prints: "&lt;1g", "about 8", "2/3 cup
/// (55g)". Gumption never rounds, works out a percent Daily Value or chooses a word, so it
/// cannot print a figure other than the one decided. Store scales that once kept nutrition
/// as numbers moved to text for the same reason: a number cannot hold "&lt;1g" or "Varies".
/// </para>
/// <para>
/// <b>Structure, not drawing.</b> The panel says which part each text is, and how far a
/// nutrient is indented. What is bold, the type sizes, rules and spacing follow from those by
/// 21 CFR 101.9(d), and are Gumption's (the <c>us-fda</c> pack).
/// </para>
/// <para>
/// <b>Strict.</b> A member this version does not know is refused, not ignored: a panel may
/// carry something Gumption would otherwise leave off the label in silence.
/// </para>
/// </remarks>
public sealed class NutritionPanel
{
    /// <summary>What this version of Gumption reads.</summary>
    public const string CurrentFormat = "gumption.nutrition-panel/1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true,
    };

    /// <summary><see cref="CurrentFormat"/>: which version of this contract the panel is written in.</summary>
    public string? Format { get; init; }

    /// <summary>
    /// Which of FDA's displays the package may use, by GS1's code: one of <see cref="PanelDisplays"/>.
    /// Decided with what the panel says, from the package's area, its claims and its
    /// exemptions, which a label cannot show.
    /// </summary>
    public string? Display { get; init; }

    /// <summary>"Nutrition Facts".</summary>
    public string? Heading { get; init; }

    /// <summary>"8 servings per container"; left out on a single-serving container, 101.9(d)(3)(i).</summary>
    public string? Servings { get; init; }

    /// <summary>
    /// "Serving size", and "2/3 cup (55g)" to its right; in an aggregate display the amount the
    /// foods share, "1 box", or none where each food's is in its column.
    /// </summary>
    public PanelPair? ServingSize { get; init; }

    /// <summary>
    /// "Amount per serving"; in a tabular display, the columns' heading, such as
    /// "Amount/serving"; in the linear display, before "Calories", such as "Amount per serving:";
    /// none in a dual-column display, whose columns' headings stand in its place (101.9(d)(4)),
    /// but for the aggregate display, whose columns' headings name the foods.
    /// </summary>
    public string? AmountPerServing { get; init; }

    /// <summary>
    /// "Calories", and "230" to its right; in a tabular display, "per serving" under "Calories";
    /// in a dual-column display, the label alone, each column having its own figure.
    /// </summary>
    public PanelCalories? Calories { get; init; }

    /// <summary>
    /// A dual-column display's columns, in the order they print, left to right: what each is per
    /// and its calories (101.9(e)(1)); in the aggregate display, each food and its serving
    /// (101.9(d)(13)(ii)). None in the other displays.
    /// </summary>
    public List<PanelColumn>? Columns { get; init; }

    /// <summary>
    /// "% Daily Value*", or another heading 101.9(d)(6) allows, such as "% DV*"; over each
    /// column in a dual-column display; none in the linear display, whose daily values each say "DV".
    /// </summary>
    public string? DailyValueHeading { get; init; }

    /// <summary>Total Fat to Protein, in the order they print.</summary>
    public List<PanelRow> Nutrients { get; init; } = [];

    /// <summary>Vitamin D, calcium, iron, potassium and any others, in the order they print.</summary>
    public List<PanelRow> VitaminsAndMinerals { get; init; } = [];

    /// <summary>
    /// "Not a significant source of ...", where 101.9(c)(6) or (f)(4) calls for it: printed at
    /// the bottom of the nutrients, before the footnote; optional.
    /// </summary>
    public string? NotSignificantSource { get; init; }

    /// <summary>The footnote, from its asterisk; left out where 101.9(d)(9) allows, or "*% DV = % Daily Value" where (f)(5) asks for it.</summary>
    public string? Footnote { get; init; }

    /// <summary>"Calories per gram: Fat 9, Carbohydrate 4, Protein 4", 101.9(d)(10); optional.</summary>
    public string? CaloriesPerGram { get; init; }

    /// <summary>
    /// The calories per gram "vertically in columns", as 101.9(d)(10) also allows: "Fat" and
    /// "9", then the others, a line each under <see cref="CaloriesPerGram"/>, which is then
    /// their heading, "Calories per gram:"; optional.
    /// </summary>
    public List<PanelPair>? CaloriesPerGramLines { get; init; }

    /// <summary>Reads a panel, or says why it cannot be read.</summary>
    public static NutritionPanel? Parse(string json, out string? problem)
    {
        try
        {
            NutritionPanel? panel = JsonSerializer.Deserialize<NutritionPanel>(json, Json);
            problem = panel is null ? "the panel is empty" : null;
            return panel;
        }
        catch (JsonException ex)
        {
            problem = $"the panel cannot be read: {ex.Message}";
            return null;
        }
    }

    /// <summary>The panel as JSON: for tests, and for a site writing its own.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>
    /// Why the panel cannot be drawn as it is, or null. Checks that each part the display
    /// prints is there and is one line of readable text. What the parts say, and which
    /// nutrients appear, is not Gumption's to check.
    /// </summary>
    public string? Problem()
    {
        if (!string.Equals(Format, CurrentFormat, StringComparison.Ordinal))
        {
            return $"the panel is in format \"{Format}\"; this Gumption reads \"{CurrentFormat}\"";
        }

        if (Display is null || !RulePack.UsFda.NutritionFacts.Displays.ContainsKey(Display))
        {
            return $"the panel's display is \"{Display}\", which Gumption cannot draw yet; it draws {string.Join(", ", PanelDisplays.All)}";
        }

        if (Calories?.Basis is not null && !PanelDisplays.IsTabular(Display))
        {
            return Display == PanelDisplays.TabularDualColumn
                ? "the panel has a calories.basis; in the tabular dual-column display each column's prints under its own figure, as columns[i].calories.basis"
                : "the panel has a calories.basis, which only a tabular display prints; the other displays say it in amountPerServing";
        }

        if (Display == PanelDisplays.Infants && Footnote is not null)
        {
            return "the panel has a footnote, which a panel for infants through 12 months does not include (21 CFR 101.9(j)(5)(ii)(A))";
        }

        bool linear = Display == PanelDisplays.LinearSmallPackages;
        if (linear && DailyValueHeading is not null)
        {
            return "the panel has a dailyValueHeading, which the linear display does not print; each daily value says \"DV\" in its own text, as in \"4% DV\"";
        }

        if (linear && LinearNestingProblem() is { } nesting)
        {
            return nesting;
        }

        if (CaloriesPerGramLines is { Count: > 0 })
        {
            if (linear)
            {
                return "the panel has caloriesPerGramLines, which the linear display does not print, being text and not columns; put them in caloriesPerGram, as in \"Calories per gram: Fat 9, Carbohydrate 4, Protein 4\"";
            }

            if (string.IsNullOrWhiteSpace(CaloriesPerGram))
            {
                return "the panel has caloriesPerGramLines and no caloriesPerGram to say what they are, as in \"Calories per gram:\"";
            }
        }

        bool dual = PanelDisplays.IsDual(Display);
        if (ColumnsProblem(dual) is { } columns)
        {
            return columns;
        }

        bool aggregate = Display == PanelDisplays.Aggregate;
        var parts = new List<(string Name, string? Text, bool Required)>
        {
            ("heading", Heading, true),
            ("servings", Servings, false),
            ("servingSize.label", ServingSize?.Label, true),
            ("servingSize.amount", ServingSize?.Amount, !aggregate),
            ("amountPerServing", AmountPerServing, !dual || aggregate),
            ("calories.label", Calories?.Label, true),
            ("calories.basis", Calories?.Basis, false),
            ("calories.amount", Calories?.Amount, !dual),
            ("dailyValueHeading", DailyValueHeading, !linear),
            ("notSignificantSource", NotSignificantSource, false),
            ("footnote", Footnote, false),
            ("caloriesPerGram", CaloriesPerGram, false),
        };

        for (int i = 0; i < (CaloriesPerGramLines?.Count ?? 0); i++)
        {
            parts.Add(($"caloriesPerGramLines[{i}].label", CaloriesPerGramLines![i]?.Label, true));
            parts.Add(($"caloriesPerGramLines[{i}].amount", CaloriesPerGramLines[i]?.Amount, true));
        }

        for (int i = 0; i < (Columns?.Count ?? 0); i++)
        {
            parts.Add(($"columns[{i}].heading", Columns![i].Heading, true));
            parts.Add(($"columns[{i}].calories.amount", Columns[i].Calories?.Amount, true));
            parts.Add(($"columns[{i}].calories.basis", Columns[i].Calories?.Basis, false));
            parts.Add(($"columns[{i}].servings", Columns[i].Servings, false));
            parts.Add(($"columns[{i}].servingSize.amount", Columns[i].ServingSize?.Amount, aggregate && ServingSize?.Amount is null));
        }

        if (Nutrients.Count == 0)
        {
            return "the panel has no nutrients";
        }

        for (int i = 0; i < Nutrients.Count; i++)
        {
            PanelRow row = Nutrients[i];
            if (row.Level is < 0 or > PanelRow.DeepestLevel)
            {
                return $"nutrients[{i}] is indented {row.Level} levels; a nutrient is indented 0, 1 or 2";
            }

            parts.Add(($"nutrients[{i}].name", row.Name, true));
            parts.Add(($"nutrients[{i}].amount", row.Amount, false));
            parts.Add(($"nutrients[{i}].dailyValue", row.DailyValue, false));
            AddValues($"nutrients[{i}]", row);
        }

        for (int i = 0; i < VitaminsAndMinerals.Count; i++)
        {
            PanelRow row = VitaminsAndMinerals[i];
            if (row.Level != 0)
            {
                return $"vitaminsAndMinerals[{i}] is indented; vitamins and minerals are not";
            }

            parts.Add(($"vitaminsAndMinerals[{i}].name", row.Name, true));
            parts.Add(($"vitaminsAndMinerals[{i}].amount", row.Amount, false));
            parts.Add(($"vitaminsAndMinerals[{i}].dailyValue", row.DailyValue, false));
            AddValues($"vitaminsAndMinerals[{i}]", row);
        }

        foreach ((string name, string? text, bool required) in parts)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                if (required)
                {
                    return $"the panel has no {name}";
                }

                continue;
            }

            if (text.Contains(TextEncodings.Unreadable))
            {
                return $"the panel's {name} has a character that could not be read: \"{text}\"";
            }

            if (text.Any(char.IsControl))
            {
                return $"the panel's {name} is more than one line, or holds a control character; each part is one line, and a long one wraps by itself";
            }
        }

        return null;

        void AddValues(string line, PanelRow row)
        {
            for (int j = 0; j < (row.Values?.Count ?? 0); j++)
            {
                parts.Add(($"{line}.values[{j}].amount", row.Values![j].Amount, false));
                parts.Add(($"{line}.values[{j}].dailyValue", row.Values[j].DailyValue, false));
            }
        }
    }

    /// <summary>
    /// A dual-column display has two or more columns, each with its heading and its calories, and
    /// on every line one value for each column, in their order; no other display has either. The
    /// columns arrive lined up, as they print: Gumption does not join one column's lines to
    /// another's, which would mean matching nutrients by their printed names. Only the aggregate
    /// display gives a column servings and a serving size of its own.
    /// </summary>
    private string? ColumnsProblem(bool dual)
    {
        List<(string Name, PanelRow Row)> lines =
            [.. Nutrients.Select((row, i) => ($"nutrients[{i}]", row)), .. VitaminsAndMinerals.Select((row, i) => ($"vitaminsAndMinerals[{i}]", row))];
        if (!dual)
        {
            if (Columns is not null)
            {
                return "the panel has columns, which only a dual-column display prints";
            }

            foreach ((string name, PanelRow row) in lines)
            {
                if (row.Values is not null)
                {
                    return $"{name} has values, which only a dual-column display prints; in this display a line's amount and dailyValue are its own";
                }
            }

            return null;
        }

        int count = Columns?.Count ?? 0;
        string plural = count == 1 ? string.Empty : "s";
        if (count < 2 && Display == PanelDisplays.Aggregate)
        {
            return $"the panel's display is aggregate and it has {count} column{plural}; it needs one for each food, two or more, " +
                "each with the food's name and calories, as in { \"heading\": \"Roasted Almonds\", \"servingSize\": { \"amount\": \"(30g)\" }, \"calories\": { \"amount\": \"170\" } }";
        }

        if (count < 2)
        {
            return $"the panel's display is dual-column and it has {count} column{plural}; it needs two or more, " +
                "each with its heading and calories, as in { \"heading\": \"Per serving\", \"calories\": { \"amount\": \"220\" } }";
        }

        bool aggregate = Display == PanelDisplays.Aggregate;
        if (AmountPerServing is not null && !aggregate)
        {
            return "the panel has an amountPerServing, which the dual-column displays do not print: each column's heading says what its figures are per, in its place (21 CFR 101.9(d)(4))";
        }

        if (Calories?.Amount is not null)
        {
            return "the panel has a calories.amount; in a dual-column display each column has its own, in columns[i].calories.amount";
        }

        for (int i = 0; i < count; i++)
        {
            if (Columns![i] is null)
            {
                return $"columns[{i}] is null";
            }

            if (Columns[i].Calories?.Label is not null)
            {
                return $"columns[{i}].calories has a label; \"Calories\" prints once, from calories.label";
            }

            if (Columns[i].Calories?.Basis is not null && Display != PanelDisplays.TabularDualColumn)
            {
                return $"columns[{i}].calories has a basis, which only the tabular dual-column display prints, under the column's figure";
            }

            if (!aggregate && (Columns[i].Servings is not null || Columns[i].ServingSize is not null))
            {
                return $"columns[{i}] has servings or a servingSize, which only the aggregate display prints, for each food in its column";
            }

            if (Columns[i].ServingSize?.Label is not null)
            {
                return $"columns[{i}].servingSize has a label; \"Serving size\" prints once, from servingSize.label";
            }
        }

        foreach ((string name, PanelRow row) in lines)
        {
            if (row.Amount is not null || row.DailyValue is not null)
            {
                return $"{name} has an amount or a dailyValue of its own; in a dual-column display each column's is in the line's values";
            }

            if ((row.Values?.Count ?? 0) != count)
            {
                return $"{name} has {row.Values?.Count ?? 0} values and the panel has {count} columns; a line has one for each column, in their order, {{}} where it has nothing";
            }

            if (row.Values!.Any(value => value is null))
            {
                return $"{name} has a null value; a column with nothing on the line is {{}}";
            }
        }

        return null;
    }

    /// <summary>
    /// The linear display prints a nutrient at level 2 in the parentheses of the one before it,
    /// "Total Sugars 2g (Incl. 2g Added Sugars, 4% DV)", as its sample does: so that one must
    /// be there, have no daily value of its own, and hold no other.
    /// </summary>
    private string? LinearNestingProblem()
    {
        for (int i = 0; i < Nutrients.Count; i++)
        {
            if (Nutrients[i].Level != PanelRow.DeepestLevel)
            {
                continue;
            }

            if (i == 0 || Nutrients[i - 1].Level == PanelRow.DeepestLevel)
            {
                return $"nutrients[{i}] is at level 2 with no nutrient above it to print inside; the linear display prints it in the parentheses of the nutrient before it, as in \"Total Sugars 2g (Incl. 2g Added Sugars, 4% DV)\"";
            }

            if (!string.IsNullOrWhiteSpace(Nutrients[i - 1].DailyValue))
            {
                return $"nutrients[{i}] is at level 2 under nutrients[{i - 1}], which has a daily value; the linear display prints a level 2 nutrient in the parentheses of the one before it, where that one's daily value would go";
            }
        }

        return null;
    }
}

/// <summary>A label and the figure printed to its right: "Serving size" and "2/3 cup (55g)".</summary>
public sealed class PanelPair
{
    public string? Label { get; init; }

    public string? Amount { get; init; }
}

/// <summary>
/// One of a dual-column display's columns: its heading, what its figures are per ("Per serving",
/// "Per container", "Per 1/4 cup dry mix"), and its calories, the figure alone. In the aggregate
/// display the heading is the food's identity, "Roasted Almonds", and the column may have the
/// food's servings and serving size.
/// </summary>
public sealed class PanelColumn
{
    public string? Heading { get; init; }

    /// <summary>In the aggregate display, the food's "about 4 servings per container", printed in its column on the panel's servings line; optional.</summary>
    public string? Servings { get; init; }

    /// <summary>
    /// In the aggregate display, the food's serving size, the amount alone, "(35g)" or
    /// "1/4 cup (30g)", printed in its column on the panel's serving size line; "Serving size"
    /// being the panel's. Required where the panel's serving size has no amount.
    /// </summary>
    public PanelPair? ServingSize { get; init; }

    /// <summary>
    /// The column's calories, "220", printed under its heading: the amount alone, "Calories" being
    /// the panel's; in the tabular dual-column display with its basis, "per serving", under it.
    /// </summary>
    public PanelCalories? Calories { get; init; }
}

/// <summary>"Calories" and its figure, "230"; in a tabular display, with "per serving" under "Calories".</summary>
public sealed class PanelCalories
{
    public string? Label { get; init; }

    /// <summary>"per serving", printed under the label in a tabular display, as its samples do; none in the others.</summary>
    public string? Basis { get; init; }

    public string? Amount { get; init; }
}

/// <summary>
/// The displays Gumption draws, by GS1's code for each: the same codes a GS1 data pool uses
/// to say which panel a product carries. The rule pack holds each one's sizes.
/// </summary>
public static class PanelDisplays
{
    /// <summary>The standard vertical display, 21 CFR 101.9(d)(12).</summary>
    public const string Standard = "US_FDA_NFP_2020_STANDARD";

    /// <summary>
    /// The standard vertical display with its vitamins and minerals two to a line, listed
    /// "horizontally in two columns" as 21 CFR 101.9(d)(8) allows and the side-by-side sample of
    /// (d)(12) sets them.
    /// </summary>
    public const string SideBySide = "US_FDA_NFP_2020_STANDARD_SIDE_BY_SIDE";

    /// <summary>
    /// The standard vertical display with voluntary nutrients, vitamins and minerals, and the
    /// calories per gram, as the sample of 21 CFR 101.9(d)(12) with voluntary provisions sets them.
    /// </summary>
    public const string VoluntaryElements = "US_FDA_NFP_2020_STANDARD_VOLUNTARY_ELEMENTS";

    /// <summary>
    /// The standard vertical display for foods for infants through 12 months, 21 CFR
    /// 101.9(j)(5)(ii): fewer daily values, which are the panel's, and no footnote.
    /// </summary>
    public const string Infants = "US_FDA_NFP_2020_STANDARD_INFANTS_TO_12_MONTHS";

    /// <summary>
    /// The standard vertical display for foods for children 1 through 3 years, 21 CFR
    /// 101.9(j)(5)(iii), whose footnote says "1,000 calories".
    /// </summary>
    public const string Children = "US_FDA_NFP_2020_STANDARD_CHILDREN_1_3_YEARS";

    /// <summary>The simplified format, 21 CFR 101.9(f), drawn as the standard vertical display is.</summary>
    public const string Simplified = "US_FDA_NFP_2020_SIMPLIFIED";

    /// <summary>The tabular display, 21 CFR 101.9(d)(11)(iii), where there is not about 3" of height.</summary>
    public const string Tabular = "US_FDA_NFP_2020_TABULAR";

    /// <summary>The tabular display for small packages, 21 CFR 101.9(j)(13)(ii)(A)(1).</summary>
    public const string TabularSmallPackages = "US_FDA_NFP_2020_TABULAR_SMALL_PACKAGES";

    /// <summary>The linear display for small packages, 21 CFR 101.9(j)(13)(ii)(A)(2): the panel as one paragraph.</summary>
    public const string LinearSmallPackages = "US_FDA_NFP_2020_LINEAR_SMALL_PACKAGES";

    /// <summary>Dual columns per serving and per container, or per serving and per unit, 21 CFR 101.9(e)(6)(i).</summary>
    public const string DualColumn = "US_FDA_NFP_2020_DUAL_COLUMN";

    /// <summary>The same dual columns in the tabular display, 21 CFR 101.9(e)(6)(ii).</summary>
    public const string TabularDualColumn = "US_FDA_NFP_2020_TABULAR_DUAL_COLUMN";

    /// <summary>
    /// Dual columns for two or more forms of the same food, such as "as packaged" and "as
    /// prepared", combinations of food, different units or two groups with RDIs, 21 CFR 101.9(e)(5).
    /// </summary>
    public const string DualColumnTwoForms = "US_FDA_NFP_2020_DUAL_COLUMN_TWO_FORMS";

    /// <summary>
    /// One panel for two or more separately packaged foods, or packages used interchangeably,
    /// each food in a column of its own under its name, 21 CFR 101.9(d)(13).
    /// </summary>
    public const string Aggregate = "US_FDA_NFP_2020_AGGREGATE";

    public static IReadOnlyList<string> All { get; } =
        [Standard, SideBySide, VoluntaryElements, Infants, Children, Simplified, Tabular, TabularSmallPackages, LinearSmallPackages, DualColumn, DualColumnTwoForms, TabularDualColumn, Aggregate];

    /// <summary>
    /// Whether the display sets the heading, serving size and calories to the left of two columns
    /// of nutrients, "per serving" under "Calories"; the tabular dual columns set each column's
    /// basis under its own figure.
    /// </summary>
    public static bool IsTabular(string display) => display is Tabular or TabularSmallPackages;

    /// <summary>What a display is called, in words: "the tabular display".</summary>
    public static string NameOf(string display) => display switch
    {
        Standard or VoluntaryElements or Infants or Children => "the standard vertical display",
        SideBySide => "the side-by-side display",
        Simplified => "the simplified display",
        Tabular => "the tabular display",
        TabularSmallPackages => "the tabular display for small packages",
        LinearSmallPackages => "the linear display",
        DualColumn or DualColumnTwoForms => "the dual-column display",
        TabularDualColumn => "the tabular dual-column display",
        Aggregate => "the aggregate display",
        _ => display,
    };

    /// <summary>Whether the display sets each line's figures in two or more columns, one for each of <see cref="NutritionPanel.Columns"/>.</summary>
    public static bool IsDual(string display) => display is DualColumn or DualColumnTwoForms or TabularDualColumn or Aggregate;
}

/// <summary>A nutrient's line: "Total Fat 8g" and its percent Daily Value, "10%".</summary>
public sealed class PanelRow
{
    /// <summary>The deepest indent: Added Sugars, under Total Sugars, under Total Carbohydrate.</summary>
    public const int DeepestLevel = 2;

    /// <summary>
    /// "Total Fat", or "Includes 10g Added Sugars", whose amount is in its name; in a
    /// dual-column display "Incl. Added Sugars", its amounts being in its values.
    /// </summary>
    public string? Name { get; init; }

    /// <summary>"8g", printed after the name; none where the name holds it, or in a dual-column display.</summary>
    public string? Amount { get; init; }

    /// <summary>
    /// "10%", in the column under the Daily Value heading; in the linear display "10% DV", in
    /// parentheses after the amount; none where there is no Daily Value, or in a dual-column display.
    /// </summary>
    public string? DailyValue { get; init; }

    /// <summary>
    /// 0 for a nutrient that is not indented, whose name is bold (101.9(d)(1)(iv)); 1 for one
    /// under it, such as Saturated Fat; 2 for Added Sugars, under Total Sugars.
    /// </summary>
    public int Level { get; init; }

    /// <summary>
    /// In a dual-column display, the line's amount and daily value in each column, in the
    /// columns' order, in place of its own; none in the other displays.
    /// </summary>
    public List<PanelValue>? Values { get; init; }
}

/// <summary>A line's figures in one column of a dual-column display: "5g", set left, and "6%", set right.</summary>
public sealed class PanelValue
{
    public string? Amount { get; init; }

    public string? DailyValue { get; init; }
}
