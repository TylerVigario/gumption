namespace Gumption.Typography.Rules;

/// <summary>
/// The <c>us-food-allergens</c> pack: how a label names a food's major allergens (D36).
/// Data with a citation on every value, as <see cref="RulePack"/> is, and tests pin each to it.
/// </summary>
public sealed class AllergenRules
{
    private static readonly Lazy<AllergenRules> Shipped = new(() => RulePack.LoadAs<AllergenRules>("us-food-allergens"));

    public static AllergenRules Us => Shipped.Value;

    public required string Pack { get; init; }

    public required string Version { get; init; }

    /// <summary>When the values were last read against the law and FDA's guidance.</summary>
    public required string Read { get; init; }

    public required string Scope { get; init; }

    /// <summary><c>no-smaller-than-ingredients</c>: the statement's type against the ingredient list's.</summary>
    public required Cited<string> TypeSize { get; init; }

    /// <summary><c>all</c>: a statement names every major allergen in the food, even one the ingredients name.</summary>
    public required Cited<string> AllNamed { get; init; }

    /// <summary>What an ingredient list calls an oil that is no allergen: refined, bleached and deodorized.</summary>
    public required Cited<IReadOnlyList<string>> RefinedOil { get; init; }

    /// <summary>What it calls one that is an allergen still.</summary>
    public required Cited<IReadOnlyList<string>> UnrefinedOil { get; init; }

    /// <summary>The allergens whose oil is sold both ways, so one the list does not call either is asked about. Soybean oil is not among them: it is as a rule highly refined.</summary>
    public required Cited<IReadOnlyList<string>> OilToAskOf { get; init; }

    /// <summary>The groups that must be named by type or species.</summary>
    public required Cited<IReadOnlyList<string>> TypeNamed { get; init; }

    /// <summary>The word a statement begins with.</summary>
    public required Cited<string> FirstWord { get; init; }

    /// <summary>The allergens named as they are, apart from the groups.</summary>
    public required Cited<IReadOnlyList<NamedAllergen>> Allergens { get; init; }

    /// <summary>The nuts FDA counts as major allergens.</summary>
    public required Cited<IReadOnlyList<NamedAllergen>> TreeNuts { get; init; }

    /// <summary>The fish and shellfish FDA gives as examples: not every one there is.</summary>
    public required Cited<IReadOnlyList<NamedAllergen>> Seafood { get; init; }

    /// <summary>Nuts FDA no longer counts, which a "Contains" statement leaves to the ingredient list.</summary>
    public required Cited<IReadOnlyList<string>> NotMajor { get; init; }

    public override string ToString() => $"{Pack} {Version}";
}

/// <summary>One allergen, and the words that show it is in a food.</summary>
/// <param name="Name">What a label calls it.</param>
/// <param name="Words">Words that name it, in the singular.</param>
/// <param name="From">Ingredients made from it whose names do not say so.</param>
public sealed record NamedAllergen(string Name, IReadOnlyList<string> Words, IReadOnlyList<string> From)
{
    public override string ToString() => Name;
}
