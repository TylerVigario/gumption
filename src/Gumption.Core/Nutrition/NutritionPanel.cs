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

    /// <summary>"Serving size", and "2/3 cup (55g)" to its right.</summary>
    public PanelPair? ServingSize { get; init; }

    /// <summary>
    /// "Amount per serving"; in a tabular display, the columns' heading, such as
    /// "Amount/serving"; in the linear display, before "Calories", such as "Amount per serving:".
    /// </summary>
    public string? AmountPerServing { get; init; }

    /// <summary>"Calories", and "230" to its right; in a tabular display, "per serving" under "Calories".</summary>
    public PanelCalories? Calories { get; init; }

    /// <summary>
    /// "% Daily Value*", or another heading 101.9(d)(6) allows; none in the linear display,
    /// whose daily values each say "DV".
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
            return "the panel has a calories.basis, which only a tabular display prints; the other displays say it in amountPerServing";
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

        var parts = new List<(string Name, string? Text, bool Required)>
        {
            ("heading", Heading, true),
            ("servings", Servings, false),
            ("servingSize.label", ServingSize?.Label, true),
            ("servingSize.amount", ServingSize?.Amount, true),
            ("amountPerServing", AmountPerServing, true),
            ("calories.label", Calories?.Label, true),
            ("calories.basis", Calories?.Basis, false),
            ("calories.amount", Calories?.Amount, true),
            ("dailyValueHeading", DailyValueHeading, !linear),
            ("notSignificantSource", NotSignificantSource, false),
            ("footnote", Footnote, false),
            ("caloriesPerGram", CaloriesPerGram, false),
        };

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

    /// <summary>The simplified format, 21 CFR 101.9(f), drawn as the standard vertical display is.</summary>
    public const string Simplified = "US_FDA_NFP_2020_SIMPLIFIED";

    /// <summary>The tabular display, 21 CFR 101.9(d)(11)(iii), where there is not about 3" of height.</summary>
    public const string Tabular = "US_FDA_NFP_2020_TABULAR";

    /// <summary>The tabular display for small packages, 21 CFR 101.9(j)(13)(ii)(A)(1).</summary>
    public const string TabularSmallPackages = "US_FDA_NFP_2020_TABULAR_SMALL_PACKAGES";

    /// <summary>The linear display for small packages, 21 CFR 101.9(j)(13)(ii)(A)(2): the panel as one paragraph.</summary>
    public const string LinearSmallPackages = "US_FDA_NFP_2020_LINEAR_SMALL_PACKAGES";

    public static IReadOnlyList<string> All { get; } = [Standard, Simplified, Tabular, TabularSmallPackages, LinearSmallPackages];

    /// <summary>Whether the display sets the heading, serving size and calories to the left of two columns of nutrients.</summary>
    public static bool IsTabular(string display) => display is Tabular or TabularSmallPackages;
}

/// <summary>A nutrient's line: "Total Fat 8g" and its percent Daily Value, "10%".</summary>
public sealed class PanelRow
{
    /// <summary>The deepest indent: Added Sugars, under Total Sugars, under Total Carbohydrate.</summary>
    public const int DeepestLevel = 2;

    /// <summary>"Total Fat", or "Includes 10g Added Sugars", whose amount is in its name.</summary>
    public string? Name { get; init; }

    /// <summary>"8g", printed after the name; none where the name holds it.</summary>
    public string? Amount { get; init; }

    /// <summary>
    /// "10%", in the column under the Daily Value heading; in the linear display "10% DV", in
    /// parentheses after the amount; none where there is no Daily Value.
    /// </summary>
    public string? DailyValue { get; init; }

    /// <summary>
    /// 0 for a nutrient that is not indented, whose name is bold (101.9(d)(1)(iv)); 1 for one
    /// under it, such as Saturated Fat; 2 for Added Sugars, under Total Sugars.
    /// </summary>
    public int Level { get; init; }
}
