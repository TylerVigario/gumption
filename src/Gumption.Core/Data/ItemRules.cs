using System.Globalization;
using System.Text.RegularExpressions;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>A rule that could not give its value for one product.</summary>
/// <param name="Rule">The rule's name: its tag, or <c>rules[n]</c>.</param>
/// <param name="Fields">The fields left without a value: what the item values may give instead.</param>
/// <param name="Reason">Why, naming the field and what was in it.</param>
public sealed record RuleMiss(string Rule, IReadOnlyList<string> Fields, string Reason);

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
                outcome.Misses.Add(new RuleMiss(c.Name, Leaves(c), reason));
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
        RuleStep.Quantity or RuleStep.Lookup => [rule.Target],
        RuleStep.Extract when rule.Pattern is { } p && SitePattern.Problem(p) is null => SitePattern.Create(p).GetGroupNames().Where(IsFieldGroup),
        _ => [],
    };

    /// <summary>Every field <paramref name="rule"/> may write.</summary>
    public static IEnumerable<string> Writes(ItemRule rule) => rule.Step switch
    {
        RuleStep.Quantity when !string.IsNullOrWhiteSpace(rule.Rest) => [rule.Target, rule.Rest],
        _ when NewFields(rule).Any() => NewFields(rule),
        _ => [rule.Target],
    };

    private static bool IsFieldGroup(string group) => !int.TryParse(group, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    private static string? Quantity(Compiled c, string value, Dictionary<string, string> fields, Dictionary<string, string> sources, RuleOutcome outcome)
    {
        ItemRule rule = c.Rule;
        string units = string.Join(" or ", rule.Units);
        string trimmed = value.Trim();
        bool atLimit = rule.CutAt is { } limit && trimmed.Length >= limit;
        string cut = atLimit
            ? $"; it is {trimmed.Length} characters, the most its source keeps, so its end may have been cut off"
            : string.Empty;
        string give = $": give its {rule.Target} in the item values";

        if (rule.Units.Count == 0)
        {
            return $"the rule names no unit its {rule.From}s end in";
        }

        if (trimmed.Length == 0)
        {
            return $"{rule.From} is empty{give}";
        }

        Match m = WeightAtEnd().Match(trimmed);
        if (!m.Success)
        {
            string why = PackAtEnd().IsMatch(trimmed) ? "ends in a pack or a fraction, which this rule does not read"
                : CommaAtEnd().IsMatch(trimmed) ? "ends in a number with a comma, which this rule does not read"
                : $"has no weight in {units} at the end";
            return $"{rule.From} \"{trimmed}\" {why}{cut}{give}";
        }

        if (PackBefore().IsMatch(m.Groups["rest"].Value))
        {
            return $"{rule.From} \"{trimmed}\" ends in a pack or a fraction, which this rule does not read{give}";
        }

        if (WeightBefore().IsMatch(m.Groups["rest"].Value))
        {
            return $"{rule.From} \"{trimmed}\" ends in two weights, such as 1 lb 8 oz, which this rule does not read{give}";
        }

        string unit = Regex.Replace(m.Groups["unit"].Value, @"\s+", " ").TrimEnd('.');
        if (unit.StartsWith("fl", StringComparison.OrdinalIgnoreCase))
        {
            return $"{rule.From} \"{trimmed}\" ends in {unit}, a measure of volume, not of weight{give}";
        }

        string? named = rule.Units.FirstOrDefault(u => string.Equals(u, unit, StringComparison.OrdinalIgnoreCase));
        if (named is null || !ItemRule.QuantityUnits.TryGetValue(named, out decimal ouncesPer))
        {
            return $"{rule.From} \"{trimmed}\" ends in a weight in {unit}, and this rule reads {units}{give}";
        }

        decimal number = decimal.Parse(m.Groups["number"].Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        if (number <= 0)
        {
            return $"{rule.From} \"{trimmed}\" ends in a weight of 0{give}";
        }

        decimal ounces = number * ouncesPer;
        Set(c, rule.Target, Exact(ounces), fields, sources, outcome);
        if (!string.IsNullOrWhiteSpace(rule.Rest))
        {
            Set(c, rule.Rest, m.Groups["rest"].Value.TrimEnd(' ', '-', ',', ':', '/'), fields, sources, outcome);
        }

        // A weight run into the word before it, as a register short of room writes one,
        // is read, and listed to check, as one read from a name at its source's limit is.
        bool runIn = m.Groups["number"].Index > 0 && char.IsLetter(trimmed[m.Groups["number"].Index - 1]);
        var check = new List<string>();
        if (atLimit)
        {
            check.Add($"is {trimmed.Length} characters, the most its source keeps");
        }

        if (runIn)
        {
            check.Add("runs its weight into the word before it");
        }

        if (check.Count > 0)
        {
            outcome.Notes.Add($"{c.Name}: {rule.From} \"{trimmed}\" {string.Join(" and ", check)}; check its weight, {m.Groups["number"].Value} {unit}, is the whole of it");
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
    /// A weight ending the value: a number with a space or nothing before it, or run into a
    /// letter other than x (<c>Pistachios14oz</c>, as a register short of room writes it; an
    /// x may be a pack, <c>x8oz</c>), then a unit, then perhaps a full stop. A number run into
    /// a word starts with a digit. Gumption's own pattern, on a value a list's cell holds.
    /// </summary>
    [GeneratedRegex(@"^(?<rest>.*?)\s*(?:(?<!\S)(?<number>\d+(?:\.\d+)?|\.\d+)|(?<=[\p{L}-[xX]])(?<number>\d+(?:\.\d+)?))\s*(?<unit>fl\.?\s*oz|floz|oz|lbs|lb|#)\.?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WeightAtEnd();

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
