using System.Globalization;

namespace Gumption.Data;

/// <summary>What one package holds, as Larder has it: what matches a Nutrition Facts panel to an item (D85).</summary>
/// <param name="Kind">How it is told: by a set weight or measure, a weight taken as it is packed, or a count.</param>
public sealed record LarderContents(string Kind, LarderMeasure? Measure = null, int? Count = null)
{
    public const string FixedWeight = "fixed_weight";
    public const string RandomWeight = "random_weight";
    public const string Counted = "count";

    /// <summary>Nobody has said what a package holds.</summary>
    public const string Unknown = "unknown";

    /// <summary>Whether it says what a package holds, in a way this version knows.</summary>
    public bool IsSaid => Kind switch
    {
        FixedWeight => Measure is not null,
        RandomWeight => true,
        Counted => Count is not null,
        _ => false,
    };

    /// <summary>As it is said to staff: <c>8 oz</c>, <c>24 count (2 oz)</c>.</summary>
    public override string ToString() => Kind switch
    {
        FixedWeight => $"{Measure}",
        RandomWeight => "a weight taken as it is packed",
        Counted => string.Create(CultureInfo.InvariantCulture, $"{Count} count{(Measure is null ? string.Empty : $" ({Measure})")}"),
        _ => "nobody has said how much",
    };
}

/// <param name="Amount">An exact figure, as text.</param>
/// <param name="Unit"><c>g</c>, <c>kg</c>, <c>oz</c>, <c>lb</c>, <c>mL</c>, <c>L</c> or <c>fl oz</c>.</param>
public sealed record LarderMeasure(string Amount, string Unit)
{
    /// <summary>
    /// Whether a weight in ounces is this one: exactly, in ounces or pounds; and in grams, which
    /// are finer, as a packer may have turned the one into the other, rounded or cut off: 8 oz is
    /// 227 g or 226 g. Never, for a measure by volume.
    /// </summary>
    public bool IsOunces(decimal ounces)
    {
        if (!decimal.TryParse(Amount, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount))
        {
            return false;
        }

        switch (Unit)
        {
            case "oz":
                return amount == ounces;
            case "lb":
                return amount * 16m == ounces;
            case "g":
                return IsGrams(amount, amount.Scale);
            case "kg":
                return IsGrams(amount * 1000, Math.Max(0, amount.Scale - 3));
            default:
                return false;
        }

        bool IsGrams(decimal grams, int places)
        {
            decimal exact = ounces * Fields.NetQuantity.GramsPerOunce;
            return grams == Math.Round(exact, places, MidpointRounding.AwayFromZero) || grams == Math.Round(exact, places, MidpointRounding.ToZero);
        }
    }

    public override string ToString() => $"{Amount} {Unit}";
}

/// <summary>
/// The Nutrition Facts panel for one size of package (D85): its words and figures, or that the
/// food needs none, or why there is none yet.
/// </summary>
/// <param name="Contents">What the package it is for holds: the servings, and whether the container has a column, follow from it.</param>
/// <param name="Because">Which exemption it goes without one by.</param>
/// <param name="Says">Why it goes without one, in a sentence for staff.</param>
/// <param name="Contact">Where to ask for the nutrition information, which a small package without a panel prints (21 CFR 101.9(j)(13)(i)(A)).</param>
public sealed record LarderPanel(
    string State, LarderContents Contents, LarderNutritionFacts? Panel = null, string? Because = null, string? Says = null, string? Contact = null, LarderReason[]? Reasons = null)
    : LarderPart(State, Reasons)
{
    /// <summary>The exemption of a package with little room for labeling.</summary>
    public const string SmallPackage = "small_package";

    /// <summary>Whether somebody approved that the label goes without a panel.</summary>
    public bool IsNotNeeded => State == "not_needed";

    protected override string? Missing() => Panel is null ? "it is ready, and has no figures" : Panel.Problem();

    internal override string? Problem() =>
        IsNotNeeded && string.IsNullOrWhiteSpace(Says) ? "it says that none is needed, and not why"
        : base.Problem() is { } problem ? $"for a package of {Contents}: {problem}"
        : null;
}

/// <summary>
/// What a panel says: every word in full and every figure as it prints, and nothing of its
/// layout, which is Gumption's to choose (D85).
/// </summary>
/// <param name="Form"><c>standard</c>, or <c>simplified</c> for a food with next to nothing of most nutrients.</param>
/// <param name="Footnote">Null where the law asks for none.</param>
public sealed record LarderNutritionFacts(
    string Form,
    LarderPanelHeadings Headings,
    LarderServings? Servings,
    LarderServingSize? ServingSize,
    LarderPanelColumn[] Columns,
    LarderNutrient[] Nutrients,
    LarderNutrient[] VitaminsAndMinerals,
    LarderNotSignificant? NotSignificant,
    string? Footnote,
    LarderCaloriesPerGram? CaloriesPerGram = null)
{
    public const string Standard = "standard";
    public const string Simplified = "simplified";

    internal string? Problem() =>
        Columns.Length == 0 || Columns.Contains(null!) ? "its panel has no columns, or an empty one"
        : Nutrients.Length == 0 || Nutrients.Contains(null!) || VitaminsAndMinerals.Contains(null!) ? "its panel has no nutrients, or an empty one"
        : Nutrients.Concat(VitaminsAndMinerals).FirstOrDefault(n => n.Values.Length != Columns.Length) is { } uneven
            ? string.Create(CultureInfo.InvariantCulture, $"its {uneven.Name} has {uneven.Values.Length} figures for {Columns.Length} columns")
        : null;
}

/// <summary>The panel's fixed words, in full.</summary>
/// <param name="AmountPerServing">Null where the columns' headings stand in its place.</param>
public sealed record LarderPanelHeadings(string Title, string ServingSize, string? AmountPerServing, string Calories, string DailyValue);

/// <param name="Words">Such as <c>About 8 servings per container</c>.</param>
/// <param name="Number">The number by itself, as the words have it: <c>about 8</c>, or <c>varied</c>.</param>
public sealed record LarderServings(string Words, string Number);

/// <param name="Words">Such as <c>1/4 cup (30g)</c>.</param>
public sealed record LarderServingSize(string Words);

/// <param name="Per">What its figures are for, such as <c>serving</c> or <c>container</c>.</param>
/// <param name="Heading">Such as <c>Per container</c>; null on a panel of one column.</param>
/// <param name="Servings">Its own, where it is one food of several.</param>
public sealed record LarderPanelColumn(string Per, string? Heading, LarderFigure Calories, LarderServings? Servings = null, LarderServingSize? ServingSize = null)
{
    public const string Serving = "serving";
    public const string Container = "container";
    public const string Unit = "unit";
    public const string Food = "food";
}

/// <param name="Words">A figure as it prints.</param>
public sealed record LarderFigure(string Words);

/// <summary>One line of a panel, with a figure for each column and null where one has nothing.</summary>
/// <param name="Nutrient">Its code, such as <c>total_fat</c>.</param>
/// <param name="Lead">A word before the amount, which then comes before the name: <c>Includes 2g Added Sugars</c>.</param>
/// <param name="Level">How far it is indented; never, for a vitamin or a mineral.</param>
public sealed record LarderNutrient(string Nutrient, string Name, LarderValue?[] Values, string? Lead = null, int Level = 0);

/// <param name="Words">The amount as it prints.</param>
/// <param name="DailyValue">The percent Daily Value, without its sign; null where none prints.</param>
public sealed record LarderValue(string Words, int? DailyValue);

/// <param name="Words">The statement that names what is left out; null where the panel needs none.</param>
public sealed record LarderNotSignificant(string? Words);

public sealed record LarderCaloriesPerGram(string Heading, LarderCaloriesOf[] Amounts);

public sealed record LarderCaloriesOf(string Name, string Amount);
