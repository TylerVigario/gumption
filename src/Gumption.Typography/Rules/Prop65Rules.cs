namespace Gumption.Typography.Rules;

/// <summary>
/// The <c>us-ca-prop65</c> pack: the safe-harbor warnings of California's Proposition 65 for a
/// food's label (D37). Data with a citation on every value, as <see cref="RulePack"/> is, and
/// tests pin each to it. In a text, <c>[name of ...]</c> stands for the chemicals' names.
/// </summary>
public sealed class Prop65Rules
{
    private static readonly Lazy<Prop65Rules> Shipped = new(() => RulePack.LoadAs<Prop65Rules>("us-ca-prop65"));

    public static Prop65Rules Food => Shipped.Value;

    public required string Pack { get; init; }

    public required string Version { get; init; }

    /// <summary>When the values were last read against the regulation.</summary>
    public required string Read { get; init; }

    public required string Scope { get; init; }

    /// <summary>What a warning opens with, in capitals and bold.</summary>
    public required Cited<IReadOnlyList<string>> SignalWords { get; init; }

    public required Cited<IReadOnlyList<string>> Full { get; init; }

    public required Cited<IReadOnlyList<string>> ShortForm { get; init; }

    public required Cited<IReadOnlyList<string>> Acrylamide { get; init; }

    /// <summary>The least type size of the short form. The full form has none.</summary>
    public required Cited<double> ShortFormMinimumPoints { get; init; }

    /// <summary><c>box</c>: how a label sets the warning off.</summary>
    public required Cited<string> SetOff { get; init; }

    public override string ToString() => $"{Pack} {Version}";
}
