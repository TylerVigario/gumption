namespace Gumption.Typography.Rules;

/// <summary>
/// The <c>us-state-date-labels</c> pack: the words each state's law sets beside a food's
/// quality or safety date (D24). Data with a citation on every value, as
/// <see cref="RulePack"/> is, and tests pin each to it.
/// </summary>
public sealed class DateLabelRules
{
    private static readonly Lazy<DateLabelRules> Shipped = new(() => RulePack.LoadAs<DateLabelRules>("us-state-date-labels"));

    public static DateLabelRules UsStates => Shipped.Value;

    public required string Pack { get; init; }

    public required string Version { get; init; }

    /// <summary>When the values were last read against the laws.</summary>
    public required string Read { get; init; }

    public required string Scope { get; init; }

    public required IReadOnlyList<StateDateLabels> States { get; init; }

    /// <summary>Everything a product may be that some state's law treats differently: "too small", "eggs", ...</summary>
    public IReadOnlyList<string> Exceptions => field ??=
        [.. States.SelectMany(s => s.ShortQualityFor.Value.Concat(s.ShortSafetyFor.Value).Concat(s.Exempt.Value)).Distinct(StringComparer.Ordinal)];

    /// <summary>The state of this id, whatever its case; null when the pack holds none.</summary>
    public StateDateLabels? Find(string id) => States.FirstOrDefault(s => s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    public override string ToString() => $"{Pack} {Version}";
}

/// <summary>One state's law on the words beside a date.</summary>
public sealed class StateDateLabels
{
    /// <summary>Its ISO 3166-2 code, such as <c>US-CA</c>.</summary>
    public required string Id { get; init; }

    public required string Name { get; init; }

    /// <summary>The text the values were read from.</summary>
    public required string Law { get; init; }

    /// <summary>The first day of manufacture the law refuses other words for.</summary>
    public required Cited<DateOnly> From { get; init; }

    /// <summary>The words for a date after which quality may fall off, letter case as the law writes them.</summary>
    public required Cited<IReadOnlyList<string>> Quality { get; init; }

    /// <summary>The words for a date the food should be eaten or frozen by.</summary>
    public required Cited<IReadOnlyList<string>> Safety { get; init; }

    /// <summary>What a product must be for "BB" to stand for the quality words.</summary>
    public required Cited<IReadOnlyList<string>> ShortQualityFor { get; init; }

    /// <summary>What a product must be for "UB" to stand for the safety words.</summary>
    public required Cited<IReadOnlyList<string>> ShortSafetyFor { get; init; }

    /// <summary><c>refused</c>: the phrase "sell by" may not be on the label.</summary>
    public required Cited<string> SellBy { get; init; }

    /// <summary>What a product may be that the law does not apply to.</summary>
    public required Cited<IReadOnlyList<string>> Exempt { get; init; }

    public override string ToString() => Name;
}
