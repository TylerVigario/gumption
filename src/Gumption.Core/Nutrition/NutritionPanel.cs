using System.Text.Json;
using System.Text.Json.Serialization;
using Gumption.Data;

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

    /// <summary>The standard vertical display, 21 CFR 101.9(d)(12), by GS1's code for it.</summary>
    public const string StandardDisplay = "US_FDA_NFP_2020_STANDARD";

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
    /// Which of FDA's displays the package may use, by GS1's code: <see cref="StandardDisplay"/>,
    /// or another such as <c>US_FDA_NFP_2020_TABULAR</c>. Decided with what the panel says,
    /// from the package's area, its claims and its exemptions, which a label cannot show.
    /// </summary>
    public string? Display { get; init; }

    /// <summary>"Nutrition Facts".</summary>
    public string? Heading { get; init; }

    /// <summary>"8 servings per container"; left out on a single-serving container, 101.9(d)(3)(i).</summary>
    public string? Servings { get; init; }

    /// <summary>"Serving size", and "2/3 cup (55g)" to its right.</summary>
    public PanelPair? ServingSize { get; init; }

    /// <summary>"Amount per serving".</summary>
    public string? AmountPerServing { get; init; }

    /// <summary>"Calories", and "230" to its right.</summary>
    public PanelPair? Calories { get; init; }

    /// <summary>"% Daily Value*", or another heading 101.9(d)(6) allows.</summary>
    public string? DailyValueHeading { get; init; }

    /// <summary>Total Fat to Protein, in the order they print.</summary>
    public List<PanelRow> Nutrients { get; init; } = [];

    /// <summary>Vitamin D, calcium, iron, potassium and any others, in the order they print.</summary>
    public List<PanelRow> VitaminsAndMinerals { get; init; } = [];

    /// <summary>The footnote, from its asterisk; left out where 101.9(d)(9) allows.</summary>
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

        if (!string.Equals(Display, StandardDisplay, StringComparison.Ordinal))
        {
            return $"the panel's display is \"{Display}\", which Gumption cannot draw yet; it draws {StandardDisplay}, the standard vertical display";
        }

        var parts = new List<(string Name, string? Text, bool Required)>
        {
            ("heading", Heading, true),
            ("servings", Servings, false),
            ("servingSize.label", ServingSize?.Label, true),
            ("servingSize.amount", ServingSize?.Amount, true),
            ("amountPerServing", AmountPerServing, true),
            ("calories.label", Calories?.Label, true),
            ("calories.amount", Calories?.Amount, true),
            ("dailyValueHeading", DailyValueHeading, true),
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
                return $"the panel's {name} is more than one line, or holds a control character; each part is one line, and the footnote wraps by itself";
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

/// <summary>A nutrient's line: "Total Fat 8g" and its percent Daily Value, "10%".</summary>
public sealed class PanelRow
{
    /// <summary>The deepest indent: Added Sugars, under Total Sugars, under Total Carbohydrate.</summary>
    public const int DeepestLevel = 2;

    /// <summary>"Total Fat", or "Includes 10g Added Sugars", whose amount is in its name.</summary>
    public string? Name { get; init; }

    /// <summary>"8g", printed after the name; none where the name holds it.</summary>
    public string? Amount { get; init; }

    /// <summary>"10%", in the column under the Daily Value heading; none where there is no Daily Value.</summary>
    public string? DailyValue { get; init; }

    /// <summary>
    /// 0 for a nutrient that is not indented, whose name is bold (101.9(d)(1)(iv)); 1 for one
    /// under it, such as Saturated Fat; 2 for Added Sugars, under Total Sugars.
    /// </summary>
    public int Level { get; init; }
}
