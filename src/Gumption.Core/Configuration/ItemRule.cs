namespace Gumption.Configuration;

/// <summary>What an item rule does to a product's fields (<see cref="ItemRule"/>).</summary>
public enum RuleStep
{
    /// <summary>Reads a weight off the end of a field, such as "Raw Almonds 28oz", into ounces.</summary>
    Quantity,

    /// <summary>Matches a pattern; each named group becomes the field it names.</summary>
    Extract,

    /// <summary>Replaces what a pattern matches.</summary>
    Replace,

    /// <summary>Takes the spaces off a value's ends.</summary>
    Trim,

    /// <summary>Gives a value from a table: the field's value, to the value it stands for.</summary>
    Lookup,
}

/// <summary>What a rule does when it cannot give its value.</summary>
public enum RuleFailure
{
    /// <summary>The product is held: no label prints, and the hold names the rule, its field and what was there.</summary>
    Refuse,

    /// <summary>The fields keep what they had, and the product is flagged for review. Not allowed for a rule that writes a statement the law requires (<see cref="ItemRule.Regulated"/>).</summary>
    Keep,
}

/// <summary>
/// One step of a station's item rules: a change to a product's fields after the list's
/// columns are mapped to them, the same whether the list is a file or a database (D17).
/// </summary>
/// <remarks>
/// <para>
/// Rules are data, not a script: each is one of a fixed set of steps, checked when the
/// configuration loads, run in order, and named by its <see cref="Tag"/> wherever it
/// refuses. A shared site sends its rules to every station that follows it, so a step can
/// do no more than change a product's fields, and its patterns run as
/// <see cref="SitePattern"/> builds them.
/// </para>
/// <para>
/// A rule that cannot give its value refuses the product unless it says otherwise, and one
/// that writes a statement the law requires cannot say otherwise: a guessed weight is never
/// printed.
/// </para>
/// </remarks>
public sealed class ItemRule
{
    /// <summary>
    /// The fields whose wrong or missing value makes a label unlawful, rather than only
    /// wrong: a rule writing one cannot <see cref="RuleFailure.Keep"/> on failure.
    /// </summary>
    public static readonly IReadOnlySet<string> Regulated =
        new HashSet<string>(["fixedWeight", "count", "uom", "ingredients", "allergens", "warnings"], StringComparer.OrdinalIgnoreCase);

    /// <summary>The weight units a <see cref="RuleStep.Quantity"/> step can read, and how many ounces each is.</summary>
    public static readonly IReadOnlyDictionary<string, decimal> QuantityUnits =
        new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase) { ["oz"] = 1m, ["lb"] = 16m, ["lbs"] = 16m, ["#"] = 16m };

    /// <summary>
    /// The words a <see cref="RuleStep.Quantity"/> step can read a count in, as lists write
    /// them: "6Ct", "3 Count", "12 pcs". Not "pk" or "pack", which name packs of several
    /// units, each with its own quantity.
    /// </summary>
    public static readonly IReadOnlySet<string> CountUnits = new HashSet<string>(CountWords, StringComparer.OrdinalIgnoreCase);

    /// <summary>Every unit a <see cref="RuleStep.Quantity"/> step can read: the weights, then the counts.</summary>
    public static IReadOnlyList<string> AllUnits { get; } = [.. QuantityUnits.Keys, .. CountWords];

    private static string[] CountWords => ["ct", "cnt", "count", "pc", "pcs"];

    /// <summary>What the rule does; always written, and required.</summary>
    public required RuleStep Step { get; set; }

    /// <summary>The name a refusal or a note gives the rule; <c>rules[n]</c> when none is given.</summary>
    public string? Tag { get; set; }

    /// <summary>The field the rule reads: a field the columns map, a column of the list by its header, or a field an earlier rule wrote.</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>
    /// The field the rule writes: for <see cref="RuleStep.Quantity"/>, the ounces, by default
    /// <c>fixedWeight</c>, which the net quantity statement reads; for
    /// <see cref="RuleStep.Lookup"/>, required; for <see cref="RuleStep.Replace"/> and
    /// <see cref="RuleStep.Trim"/>, <see cref="From"/> unless named.
    /// </summary>
    public string? Into { get; set; }

    /// <summary>
    /// <see cref="RuleStep.Quantity"/>: the field to write <see cref="From"/> into without its
    /// weight, such as <c>name</c>, so the name does not print the weight again. Null leaves it.
    /// </summary>
    public string? Rest { get; set; }

    /// <summary>
    /// <see cref="RuleStep.Quantity"/>: the units the names use, of <see cref="AllUnits"/>. No
    /// default: a site says which its names use. A weight goes to <see cref="Target"/>, a
    /// count to <c>count</c>.
    /// </summary>
    public List<string> Units { get; set; } = [];

    /// <summary>Whether this <see cref="RuleStep.Quantity"/> step reads a count as well as, or instead of, a weight.</summary>
    public bool ReadsCounts => Step == RuleStep.Quantity && Units.Any(CountUnits.Contains);

    /// <summary>
    /// <see cref="RuleStep.Quantity"/>: how long the source lets <see cref="From"/> be, such as
    /// a register's 30-character names. A value that long may have lost its end, so a weight
    /// found in one is flagged to check, and a refusal says the end may have been cut.
    /// </summary>
    public int? CutAt { get; set; }

    /// <summary><see cref="RuleStep.Extract"/> and <see cref="RuleStep.Replace"/>: the regular expression.</summary>
    public string? Pattern { get; set; }

    /// <summary><see cref="RuleStep.Replace"/>: what replaces each match; <c>$1</c> or <c>${name}</c> name a group. Empty by default.</summary>
    public string? With { get; set; }

    /// <summary><see cref="RuleStep.Lookup"/>: each value, matched without regard to case, and what it stands for.</summary>
    public Dictionary<string, string> Table { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Which products the rule is for: field to a regular expression its value must match, all of them. Empty for every product.</summary>
    public Dictionary<string, string> Where { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    public RuleFailure OnFailure { get; set; } = RuleFailure.Refuse;

    /// <summary>What a refusal or a note calls the rule at <paramref name="index"/>.</summary>
    public string NameAt(int index) => string.IsNullOrWhiteSpace(Tag) ? $"rules[{index}]" : Tag;

    /// <summary>The field the rule writes its value to, as <see cref="Into"/> describes.</summary>
    public string Target => Step switch
    {
        RuleStep.Quantity => string.IsNullOrWhiteSpace(Into) ? "fixedWeight" : Into,
        RuleStep.Replace or RuleStep.Trim => string.IsNullOrWhiteSpace(Into) ? From : Into,
        _ => Into ?? string.Empty,
    };
}

/// <summary>
/// An example a station's rules must agree with: product fields given, and what the rules
/// must make of them, or that they must refuse it. Each is run when the configuration
/// loads, so a rule changed to read the examples differently is an error before it is
/// published, and the examples say to whoever reads the file what the rules are for.
/// </summary>
public sealed class RuleCase
{
    /// <summary>The fields, as the list's columns give them, such as <c>{ "name": "Smoked Almonds 7oz" }</c>.</summary>
    public Dictionary<string, string> Given { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The fields the rules must give, such as <c>{ "name": "Smoked Almonds", "fixedWeight": "7" }</c>.</summary>
    public Dictionary<string, string> Expect { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The rules must refuse the product.</summary>
    public bool Refused { get; set; }
}
