using System.IO;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gumption.Typography.Rules;

/// <summary>
/// A rule pack: the law for one jurisdiction, as versioned data with a citation on every
/// value, shipped inside the program. Not configuration: no file a site edits can
/// change it, and tests pin each value to its citation.
/// </summary>
/// <remarks>
/// The pack holds numbers and named kinds, never expressions to evaluate. How a face is
/// measured against the numbers is the program's business (<see cref="ComplianceRule"/>).
/// </remarks>
public sealed class RulePack
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static readonly Lazy<RulePack> UsFdaPack = new(() => Load("us-fda"));

    /// <summary>US FDA labeling, 21 CFR 101: how a label prints.</summary>
    public static RulePack UsFda => UsFdaPack.Value;

    public required string Pack { get; init; }

    public required string Version { get; init; }

    /// <summary>The text the values were read from, and its date.</summary>
    public required string Law { get; init; }

    /// <summary>When the values were last read against the law.</summary>
    public required string Read { get; init; }

    public required string Scope { get; init; }

    public required TypeSizeRules TypeSize { get; init; }

    public required NetQuantityRules NetQuantity { get; init; }

    /// <summary>How a Nutrition Facts panel is drawn: its type sizes, what is bold, and FDA's recommended rules.</summary>
    public required NutritionFactsRules NutritionFacts { get; init; }

    /// <summary>"us-fda 2": what a label records it was checked against.</summary>
    public override string ToString() => $"{Pack} {Version}";

    /// <summary>A pack shipped in this assembly. Throws if it is missing or does not match the model: a label is never checked against a pack that did not load.</summary>
    public static RulePack Load(string name) => LoadAs<RulePack>(name);

    /// <summary>A pack of any model, read as strictly.</summary>
    internal static T LoadAs<T>(string name)
    {
        string resource = $"Gumption.Typography.Rules.{name}.json";
        using Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"rule pack {name} is not in the program");
        return JsonSerializer.Deserialize<T>(stream, Json)
            ?? throw new InvalidOperationException($"rule pack {name} is empty");
    }
}

/// <summary>A value and where the law says it.</summary>
public sealed record Cited<T>(T Value, string Cite, string? Text = null);

public sealed class TypeSizeRules
{
    /// <summary>The floor for required statements, in inches.</summary>
    public required Cited<double> MinimumLetterHeightInches { get; init; }

    /// <summary>What is measured: <c>lowercase-o-else-capitals</c>.</summary>
    public required Cited<string> MeasuredOn { get; init; }

    public required Cited<double> MaximumHeightToWidthRatio { get; init; }
}

public sealed class NetQuantityRules
{
    public required PanelAreaTiers MinimumHeightByPanelArea { get; init; }

    /// <summary>Added to the tier's height when the statement is blown, embossed or molded rather than printed.</summary>
    public required Cited<double> NotPrintedAdditionInches { get; init; }

    /// <summary>From this many ounces, the pounds follow in parentheses.</summary>
    public required Cited<double> PoundsInParenthesesFromOunces { get; init; }

    /// <summary>From this many ounces, the statement is in pounds only.</summary>
    public required Cited<double> PoundsOnlyFromOunces { get; init; }

    /// <summary>The most decimal places a random package's pounds may carry.</summary>
    public required Cited<int> RandomPackageDecimalPlaces { get; init; }

    /// <summary>The most decimal places any number in the statement may carry.</summary>
    public required Cited<int> DecimalPlaces { get; init; }

    /// <summary>The denominators a common fraction may have, smallest first.</summary>
    public required Cited<int[]> FractionDenominators { get; init; }

    public required Cited<string> WeightTerm { get; init; }

    /// <summary>The term a count may follow; its use is optional (101.7(j)(3)), so whether it is printed is the design's.</summary>
    public required Cited<string> CountTerm { get; init; }

    public required Cited<Dictionary<string, string>> Abbreviations { get; init; }

    /// <summary>
    /// The net quantity's minimum letter height for a principal display panel of this
    /// area, in inches. Never below the general floor.
    /// </summary>
    public double MinimumHeightInches(double panelSquareInches, bool blownEmbossedOrMolded)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(panelSquareInches);
        PanelAreaTier tier = MinimumHeightByPanelArea.Tiers.First(t => t.UpToSquareInches is null || panelSquareInches <= t.UpToSquareInches);
        return tier.Inches + (blownEmbossedOrMolded ? NotPrintedAdditionInches.Value : 0);
    }
}

public sealed class PanelAreaTiers
{
    public required string Cite { get; init; }

    /// <summary>In increasing order of area; the last has no upper bound.</summary>
    public required List<PanelAreaTier> Tiers { get; init; }
}

/// <summary>Up to and including <see cref="UpToSquareInches"/>, or above every other tier when null.</summary>
public sealed record PanelAreaTier(double? UpToSquareInches, double Inches);

/// <summary>
/// How a Nutrition Facts panel is drawn. What it says -- its figures, rounding, wording and
/// which format the package may use -- is Larder's, and comes with the panel (D3).
/// </summary>
public sealed class NutritionFactsRules
{
    /// <summary>The text these values were read from, and its date.</summary>
    public required string Law { get; init; }

    public required string Read { get; init; }

    /// <summary><c>no-smaller-than-all-other-print-except-the-calories-amount</c>, in every display.</summary>
    public required Cited<string> HeadingSize { get; init; }

    public required Cited<double> ServingSizeIfItDoesNotFitPoints { get; init; }

    public required Cited<double> AmountPerServingPoints { get; init; }

    public required Cited<double> DailyValueHeadingPoints { get; init; }

    /// <summary>The dual-column displays' column headings, "Per serving" and "Per container", in place of "Amount per serving".</summary>
    public required Cited<double> ColumnHeadingPoints { get; init; }

    /// <summary>
    /// Each food's identity over its column in the aggregate display: 0, since 101.9 sets it no
    /// size, so it is the 1/16" floor's alone, as all the panel's type is at least.
    /// </summary>
    public required Cited<double> FoodIdentityPoints { get; init; }

    /// <summary>The nutrients, and the vitamins and minerals.</summary>
    public required Cited<double> NutrientPoints { get; init; }

    public required Cited<double> FootnotePoints { get; init; }

    public required Cited<double> CaloriesPerGramPoints { get; init; }

    /// <summary>"Not a significant source of ...", in the nutrients' size.</summary>
    public required Cited<double> NotSignificantSourcePoints { get; init; }

    /// <summary>The space between two lines of text.</summary>
    public required Cited<double> LeadingPoints { get; init; }

    /// <summary>The space between two lines of the nutrients, and of the vitamins and minerals.</summary>
    public required Cited<double> NutrientLeadingPoints { get; init; }

    /// <summary>What is printed bold, by its part of the panel; nothing else may be.</summary>
    public required Cited<string[]> Bold { get; init; }

    /// <summary>
    /// The displays Gumption draws, by GS1's code for each, with the sizes that differ between
    /// them. A panel in a display not here is refused.
    /// </summary>
    public required Dictionary<string, DisplayRules> Displays { get; init; }

    /// <summary>
    /// The rules, clearances and box FDA recommends. Not the law: 101.9(d)(1) gives a bar, a
    /// hairline or a box and no thickness, so a design names the graphics it is drawn with.
    /// </summary>
    public required PanelGraphicsRules AppendixB { get; init; }

    /// <summary>What a package with little room for labeling may have that others may not (D85).</summary>
    public required SmallPackageRules SmallPackages { get; init; }

    public bool IsBold(string part) => Bold.Value.Contains(part, StringComparer.Ordinal);
}

/// <summary>Which packages are small, by how much of them can carry labeling, and the short forms their panels may have.</summary>
public sealed class SmallPackageRules
{
    /// <summary>A package with this much or less may have the small displays where no other fits it, and the short forms.</summary>
    public required Cited<double> UpToSquareInches { get; init; }

    /// <summary>A package with less than this may have the small displays whatever fits it.</summary>
    public required Cited<double> SmallestUnderSquareInches { get; init; }

    /// <summary>The words, and the short form of each, as FDA's samples write it.</summary>
    public required Cited<Dictionary<string, string>> ShortForms { get; init; }
}

/// <summary>One display's type, where 21 CFR 101.9 sets it apart from the others. Every size is a minimum, in points.</summary>
public sealed class DisplayRules
{
    public required string Cite { get; init; }

    /// <summary><c>full-width-unless-impractical</c>, or <c>any</c> where 101.9(d)(2) excepts the display.</summary>
    public required Cited<string> HeadingWidth { get; init; }

    public required Cited<double> ServingsPerContainerPoints { get; init; }

    public required Cited<double> ServingSizePoints { get; init; }

    public required Cited<double> CaloriesPoints { get; init; }

    public required Cited<double> CaloriesAmountPoints { get; init; }

    public bool FullWidthHeading => string.Equals(HeadingWidth.Value, "full-width-unless-impractical", StringComparison.Ordinal);
}

/// <summary>A panel's rules and spacing, in points.</summary>
public sealed class PanelGraphicsRules
{
    public required string Cite { get; init; }

    public required Cited<double> HairlinePoints { get; init; }

    public required Cited<double> ThickBarPoints { get; init; }

    public required Cited<double> ThinBarPoints { get; init; }

    public required Cited<double> FootnoteBarPoints { get; init; }

    public required Cited<double> RuleClearancePoints { get; init; }

    public required Cited<double> FootnoteRuleClearancePoints { get; init; }

    public required Cited<double> BoxPoints { get; init; }

    public required Cited<double> BoxClearancePoints { get; init; }

    /// <summary>Each level of indent, in ems of the nutrient type.</summary>
    public required Cited<double> IndentEms { get; init; }

    /// <summary>The tabular displays' bars, under the column headings and above the vitamins and minerals.</summary>
    public required Cited<double> TabularBarPoints { get; init; }

    /// <summary>
    /// The space between the tabular displays' columns, in ems of the nutrient type; and between
    /// the calories per gram's, in ems of theirs.
    /// </summary>
    public required Cited<double> ColumnGapEms { get; init; }

    /// <summary>The vertical lines between a dual-column display's columns.</summary>
    public required Cited<double> ColumnLinePoints { get; init; }
}
