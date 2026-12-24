using System.Globalization;
using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Fields;

namespace Gumption.Data;

/// <summary>A rule that could not give its value for one product.</summary>
/// <param name="Rule">The rule's name: its tag, or <c>rules[n]</c>.</param>
/// <param name="Fields">The fields left without a value: what the item values may give instead.</param>
/// <param name="Reason">Why, naming the field and what was in it.</param>
/// <param name="Instead">Other fields the item values may give in place of <paramref name="Fields"/>: the count, for a rule that reads a weight or a count.</param>
public sealed record RuleMiss(string Rule, IReadOnlyList<string> Fields, string Reason, IReadOnlyList<string>? Instead = null);

/// <summary>A value a rule changed as it ran: the field, what it was then, and what the rule made it.</summary>
public sealed record RuleChange(string Rule, string Field, string Was, string Now);

/// <summary>What a station's rules did to one product.</summary>
public sealed class RuleOutcome
{
    /// <summary>The rules that refuse the product, unless the item values give what they could not.</summary>
    public List<RuleMiss> Misses { get; } = [];

    /// <summary>What to review: a rule that kept the fields when it failed, or a value at its source's length limit.</summary>
    public List<string> Notes { get; } = [];

    /// <summary>Each field a rule wrote, and the rule.</summary>
    public Dictionary<string, string> Written { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each field a rule changed, and its value before the rules.</summary>
    public Dictionary<string, string> Before { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Each value a rule changed, in the order the rules ran: what each did, where a later one may have changed it again.</summary>
    public List<RuleChange> Changes { get; } = [];
}

/// <summary>
/// A station's item rules (<see cref="ItemRule"/>), with their patterns built once, to run
/// on each product's fields (D17).
/// </summary>
public sealed partial class ItemRuleSet
{
    private readonly List<Compiled> _rules;

    private ItemRuleSet(List<Compiled> rules) => _rules = rules;

    public static ItemRuleSet Empty { get; } = new([]);

    public bool IsEmpty => _rules.Count == 0;

    /// <summary>
    /// The rules, with their patterns built as <see cref="SitePattern"/> builds them. Throws
    /// <see cref="ArgumentException"/> or <see cref="NotSupportedException"/> for a pattern the
    /// configuration's check refuses; a loaded configuration has none.
    /// </summary>
    public static ItemRuleSet Compile(IReadOnlyList<ItemRule> rules) =>
        rules.Count == 0
            ? Empty
            : new([.. rules.Select((r, i) => new Compiled(
                r,
                r.NameAt(i),
                r.Step is RuleStep.Extract or RuleStep.Replace
                    ? SitePattern.Create(r.Pattern ?? throw new ArgumentException($"rule {r.NameAt(i)} names no pattern"))
                    : null,
                [.. r.Where.Select(kv => (kv.Key, SitePattern.Create(kv.Value)))]))]);

    /// <summary>Run the rules, in order, on <paramref name="fields"/>, recording in <paramref name="sources"/> which rule wrote each.</summary>
    public RuleOutcome Apply(Dictionary<string, string> fields, Dictionary<string, string> sources)
    {
        var outcome = new RuleOutcome();
        foreach (Compiled c in _rules)
        {
            if (!c.Where.All(w => SitePattern.IsMatch(w.Pattern, Get(fields, w.Field), $"rule {c.Name}'s where on {w.Field}")))
            {
                continue;
            }

            ItemRule rule = c.Rule;
            string value = Get(fields, rule.From);
            string? reason = rule.Step switch
            {
                RuleStep.Quantity => Quantity(c, value, fields, sources, outcome),
                RuleStep.Extract => Extract(c, value, fields, sources, outcome),
                RuleStep.Replace => Set(c, rule.Target, c.Pattern!.Replace(value, rule.With ?? string.Empty), fields, sources, outcome),
                RuleStep.Trim => Set(c, rule.Target, value.Trim(), fields, sources, outcome),
                RuleStep.Lookup => rule.Table.TryGetValue(value.Trim(), out string? to)
                    ? Set(c, rule.Target, to, fields, sources, outcome)
                    : $"{rule.From} \"{value}\" is not in its table",
                _ => throw new ArgumentOutOfRangeException(nameof(fields), rule.Step, "an item rule step"),
            };

            if (reason is null)
            {
                continue;
            }

            if (rule.OnFailure == RuleFailure.Keep)
            {
                outcome.Notes.Add($"{c.Name}: {reason}; kept as it was");
            }
            else
            {
                outcome.Misses.Add(new RuleMiss(c.Name, Leaves(c), reason, rule.ReadsCounts ? [NetQuantity.CountField] : null));
            }
        }

        return outcome;
    }

    /// <summary>The fields a rule leaves without a value when it fails.</summary>
    private static IReadOnlyList<string> Leaves(Compiled c) => c.Rule.Step == RuleStep.Extract
        ? [.. c.Pattern!.GetGroupNames().Where(IsFieldGroup)]
        : [c.Rule.Target];

    /// <summary>The fields <paramref name="rule"/> writes a value of its own to, rather than changing one in place: what a station does not map to a column.</summary>
    public static IEnumerable<string> NewFields(ItemRule rule) => rule.Step switch
    {
        RuleStep.Quantity when rule.ReadsCounts => [rule.Target, NetQuantity.CountField],
        RuleStep.Quantity or RuleStep.Lookup => [rule.Target],
        RuleStep.Extract when rule.Pattern is { } p && SitePattern.Problem(p) is null => SitePattern.Create(p).GetGroupNames().Where(IsFieldGroup),
        _ => [],
    };

    /// <summary>Every field <paramref name="rule"/> may write.</summary>
    public static IEnumerable<string> Writes(ItemRule rule) => rule.Step switch
    {
        RuleStep.Quantity when !string.IsNullOrWhiteSpace(rule.Rest) => [.. NewFields(rule), rule.Rest],
        _ when NewFields(rule).Any() => NewFields(rule),
        _ => [rule.Target],
    };

    private static bool IsFieldGroup(string group) => !int.TryParse(group, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static string? Quantity(Compiled c, string value, Dictionary<string, string> fields, Dictionary<string, string> sources, RuleOutcome outcome)
    {
        ItemRule rule = c.Rule;
        string units = string.Join(" or ", rule.Units);
        bool counts = rule.ReadsCounts;
        string what = !counts ? "weight" : rule.Units.Any(ItemRule.QuantityUnits.ContainsKey) ? "weight or count" : "count";
        string trimmed = value.Trim();
        bool atLimit = rule.CutAt is { } limit && trimmed.Length >= limit;
        string cut = atLimit
            ? $"; it is {trimmed.Length} characters, the most its source keeps, so its end may have been cut off"
            : string.Empty;
        string give = counts
            ? $": give its {rule.Target} or {NetQuantity.CountField} in the item values"
            : $": give its {rule.Target} in the item values";

        if (rule.Units.Count == 0)
        {
            return $"the rule names no unit its {rule.From}s end in";
        }

        if (trimmed.Length == 0)
        {
            return $"{rule.From} is empty{give}";
        }

        Match m = QuantityAtEnd().Match(trimmed);
        if (!m.Success)
        {
            string why = PackAtEnd().IsMatch(trimmed) ? "ends in a pack or a fraction, which this rule does not read"
                : CommaAtEnd().IsMatch(trimmed) ? "ends in a number with a comma, which this rule does not read"
                : $"has no {what} in {units} at the end";
            return $"{rule.From} \"{trimmed}\" {why}{cut}{give}";
        }

        string rest = m.Groups["rest"].Value;
        if (PackBefore().IsMatch(rest))
        {
            return $"{rule.From} \"{trimmed}\" ends in a pack or a fraction, which this rule does not read{give}";
        }

        string unit = Regex.Replace(m.Groups["unit"].Value, @"\s+", " ").TrimEnd('.');
        bool isCount = ItemRule.CountUnits.Contains(unit);
        if (!isCount && WeightBefore().IsMatch(rest))
        {
            return $"{rule.From} \"{trimmed}\" ends in two weights, such as 1 lb 8 oz, which this rule does not read{give}";
        }

        // Where the rule reads counts, a count beside a weight is two quantities, and neither
        // is taken over the other. Where it reads none, a count before a weight is the name's.
        if (counts && (WeightBefore().IsMatch(rest) || CountBefore().IsMatch(rest)))
        {
            return $"{rule.From} \"{trimmed}\" ends in two quantities, such as 8 oz 4 ct, which this rule does not read{give}";
        }

        if (unit.StartsWith("fl", StringComparison.OrdinalIgnoreCase))
        {
            return $"{rule.From} \"{trimmed}\" ends in {unit}, a measure of volume, not of weight{give}";
        }

        string? named = rule.Units.FirstOrDefault(u => string.Equals(u, unit, StringComparison.OrdinalIgnoreCase));
        string number = m.Groups["number"].Value;

        // \d is a digit in any script, and a number is read only in 0 to 9: what a list
        // writes in another, such as a full-width 1, is said, not read as a guess.
        if (!number.All(ch => char.IsAsciiDigit(ch) || ch == '.'))
        {
            return $"{rule.From} \"{trimmed}\" ends in {number}, written in digits other than 0 to 9, which this rule does not read{give}";
        }

        if (isCount)
        {
            if (named is null)
            {
                return $"{rule.From} \"{trimmed}\" ends in a count in {unit}, and this rule reads {units}{give}";
            }

            if (!int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out int pieces) || pieces < 1)
            {
                return $"{rule.From} \"{trimmed}\" ends in a count of {number}, not a whole number of pieces{give}";
            }

            Set(c, NetQuantity.CountField, pieces.ToString(CultureInfo.InvariantCulture), fields, sources, outcome);
        }
        else
        {
            if (named is null || !ItemRule.QuantityUnits.TryGetValue(named, out decimal ouncesPer))
            {
                return $"{rule.From} \"{trimmed}\" ends in a weight in {unit}, and this rule reads {units}{give}";
            }

            if (!decimal.TryParse(number, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal weight)
                || weight > decimal.MaxValue / ouncesPer)
            {
                return $"{rule.From} \"{trimmed}\" ends in a weight of {number} {unit}, too large to read{give}";
            }

            if (weight <= 0)
            {
                return $"{rule.From} \"{trimmed}\" ends in a weight of 0{give}";
            }

            Set(c, rule.Target, Exact(weight * ouncesPer), fields, sources, outcome);
        }

        if (!string.IsNullOrWhiteSpace(rule.Rest))
        {
            Set(c, rule.Rest, rest.TrimEnd(' ', '-', ',', ':', '/'), fields, sources, outcome);
        }

        // A quantity run into the word before it, as a register short of room writes one,
        // is read, and listed to check, as one read from a name at its source's limit is.
        string quantity = isCount ? "count" : "weight";
        bool runIn = m.Groups["number"].Index > 0 && char.IsLetter(trimmed[m.Groups["number"].Index - 1]);
        var check = new List<string>();
        if (atLimit)
        {
            check.Add($"is {trimmed.Length} characters, the most its source keeps");
        }

        if (runIn)
        {
            check.Add($"runs its {quantity} into the word before it");
        }

        if (check.Count > 0)
        {
            outcome.Notes.Add($"{c.Name}: {rule.From} \"{trimmed}\" {string.Join(" and ", check)}; check its {quantity}, {number} {unit}, is the whole of it");
        }

        return null;
    }

    private static string? Extract(Compiled c, string value, Dictionary<string, string> fields, Dictionary<string, string> sources, RuleOutcome outcome)
    {
        Match m = c.Pattern!.Match(value);
        if (!m.Success)
        {
            return $"{c.Rule.From} \"{value}\" does not match {c.Rule.Pattern}";
        }

        foreach (string group in c.Pattern.GetGroupNames().Where(IsFieldGroup))
        {
            if (m.Groups[group].Success)
            {
                Set(c, group, m.Groups[group].Value.Trim(), fields, sources, outcome);
            }
        }

        return null;
    }

    private static string? Set(Compiled c, string field, string value, Dictionary<string, string> fields, Dictionary<string, string> sources, RuleOutcome outcome)
    {
        string before = Get(fields, field);
        if (!outcome.Before.ContainsKey(field) && before != value)
        {
            outcome.Before[field] = before;
        }

        if (before != value)
        {
            outcome.Changes.Add(new RuleChange(c.Name, field, before, value));
        }

        fields[field] = value;
        sources[field] = $"rule {c.Name}";
        outcome.Written[field] = c.Name;
        return null;
    }

    private static string Get(Dictionary<string, string> fields, string field) =>
        fields.TryGetValue(field, out string? v) ? v : string.Empty;

    /// <summary>A decimal as written, exactly, with no trailing zeros.</summary>
    private static string Exact(decimal value) =>
        (value / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// A weight or a count ending the value: a number with a space or nothing before it, or
    /// run into a letter other than x (<c>Pistachios14oz</c>, <c>Sticks6Ct</c>, as a register
    /// short of room writes it; an x may be a pack, <c>x8oz</c>), then a unit, then perhaps a
    /// full stop. A number run into a word starts with a digit. Gumption's own pattern, on a
    /// value a list's cell holds. The count words are <see cref="ItemRule.CountUnits"/>.
    /// </summary>
    [GeneratedRegex(@"^(?<rest>.*?)\s*(?:(?<!\S)(?<number>\d+(?:\.\d+)?|\.\d+)|(?<=[\p{L}-[xX]])(?<number>\d+(?:\.\d+)?))\s*(?<unit>fl\.?\s*oz|floz|oz|lbs|lb|#|count|cnt|ct|pcs|pc)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex QuantityAtEnd();

    /// <summary>A count ending what is left before the last, such as the "4 ct" of "4 ct 8 oz".</summary>
    [GeneratedRegex(@"\d\s*(?:count|cnt|ct|pcs|pc)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CountBefore();

    /// <summary>A weight ending what is left before the last, such as the "1 lb" of "1 lb 8 oz" or the "1lb" of "1lb8oz".</summary>
    [GeneratedRegex(@"\d\s*(?:fl\.?\s*oz|floz|oz|lbs|lb|#)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WeightBefore();

    /// <summary>A pack or a fraction ending the value, such as "2/8oz", "2x8oz" or "1/2 lb".</summary>
    [GeneratedRegex(@"\d\s*[/x×*]\s*(?:\d+(?:\.\d+)?|\.\d+)\s*(?:fl\.?\s*oz|floz|oz|lbs|lb|#)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PackAtEnd();

    /// <summary>What comes before a weight that makes it one of a pack, such as the "2 x" of "2 x 8oz".</summary>
    [GeneratedRegex(@"\d\s*[/x×*]$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex PackBefore();

    /// <summary>A number with a comma ending the value, such as "1,000oz" or "1,5 lb".</summary>
    [GeneratedRegex(@"\d,\d+\s*(?:oz|lbs|lb|#)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex CommaAtEnd();

    private sealed record Compiled(ItemRule Rule, string Name, Regex? Pattern, List<(string Field, Regex Pattern)> Where);
}
