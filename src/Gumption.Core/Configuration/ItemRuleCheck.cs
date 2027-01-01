using System.Globalization;
using Gumption.Data;

namespace Gumption.Configuration;

/// <summary>
/// The configuration's check of a station's item rules and their examples (D17): each
/// rule has what its step needs, its patterns are ones a station can run, no rule that
/// writes a statement the law requires keeps a value it could not find, and every example
/// comes out as it says.
/// </summary>
public static class ItemRuleCheck
{
    public static void Validate(ProductSourceSpec spec, string at, Action<string, string> error)
    {
        int before = 0;
        void Error(string where, string message)
        {
            before++;
            error(where, message);
        }

        var tags = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < spec.Rules.Count; i++)
        {
            ItemRule rule = spec.Rules[i];
            string where = $"{at}.rules[{i}]";
            int already = before;
            if (!string.IsNullOrWhiteSpace(rule.Tag) && !tags.Add(rule.Tag))
            {
                Error($"{where}.tag", $"\"{rule.Tag}\" names another rule too; each rule's tag is what its refusals name it by");
            }

            if (string.IsNullOrWhiteSpace(rule.From))
            {
                Error($"{where}.from", "names no field to read");
            }

            switch (rule.Step)
            {
                case RuleStep.Quantity:
                    if (rule.Units.Count == 0)
                    {
                        Error($"{where}.units", $"names no unit: say which the names use, of {string.Join(", ", ItemRule.AllUnits)}");
                    }

                    foreach (string unit in rule.Units.Where(u => !ItemRule.AllUnits.Contains(u, StringComparer.OrdinalIgnoreCase)))
                    {
                        Error($"{where}.units", $"\"{unit}\" is not a weight or count this step reads; it reads {string.Join(", ", ItemRule.AllUnits)}");
                    }

                    if (rule.CutAt is < 1)
                    {
                        Error($"{where}.cutAt", "is the most characters the source keeps, so 1 or more");
                    }

                    break;

                case RuleStep.Extract or RuleStep.Replace:
                    if (string.IsNullOrEmpty(rule.Pattern))
                    {
                        Error($"{where}.pattern", "names no pattern");
                    }
                    else if (SitePattern.Problem(rule.Pattern) is { } problem)
                    {
                        Error($"{where}.pattern", problem);
                    }
                    else if (rule.Step == RuleStep.Extract && !ItemRuleSet.NewFields(rule).Any())
                    {
                        Error($"{where}.pattern", "names no group: write (?<field>...) for each field it gives");
                    }

                    break;

                case RuleStep.Lookup:
                    if (rule.Table.Count == 0)
                    {
                        Error($"{where}.table", "is empty");
                    }

                    if (string.IsNullOrWhiteSpace(rule.Into))
                    {
                        Error($"{where}.into", "names no field to write");
                    }

                    break;
            }

            foreach ((string field, string pattern) in rule.Where)
            {
                if (SitePattern.Problem(pattern) is { } problem)
                {
                    Error($"{where}.where[{field}]", problem);
                }
            }

            if (before > already)
            {
                continue; // what it writes is not known until the rest is right
            }

            List<string> writes = [.. ItemRuleSet.Writes(rule)];
            if (writes.Any(f => f.Equals("itemNumber", StringComparison.OrdinalIgnoreCase)))
            {
                Error(where, "writes itemNumber, which is how the station, its offline copies and the print log know the item; no rule changes it");
            }

            if (writes.Any(f => f.Equals(ProductApprovals.Field, StringComparison.OrdinalIgnoreCase)))
            {
                Error(where, $"writes {ProductApprovals.Field}, which is read from its row as somebody wrote it; say what approved looks like there with \"approved\"");
            }

            if (rule.OnFailure == RuleFailure.Keep && writes.FirstOrDefault(ItemRule.Regulated.Contains) is { } regulated)
            {
                Error($"{where}.onFailure",
                    $"writes {regulated}, a statement the law requires, so it cannot keep what was there when it fails: a label whose {regulated} could not be found is refused, never printed with a guess. Leave onFailure out, or \"refuse\"");
            }
        }

        if (before > 0)
        {
            return; // the examples are run once the rules are right
        }

        ItemRuleSet set = ItemRuleSet.Compile(spec.Rules);
        for (int j = 0; j < spec.Cases.Count; j++)
        {
            if (Case(set, spec.Cases[j]) is { } wrong)
            {
                error($"{at}.cases[{j}]", wrong);
            }
        }
    }

    /// <summary>
    /// An example made from a product as the list gave it: the fields the rules read, with
    /// their values in the list, and what the rules give them now (<see cref="Expected"/>).
    /// A field the list leaves empty is left out, as the rules read a missing field as empty.
    /// Null when the rules cannot run as they stand, such as a pattern that is not valid.
    /// </summary>
    public static RuleCase? ExampleOf(IReadOnlyList<ItemRule> rules, Product product)
    {
        ItemRuleSet set;
        try
        {
            set = ItemRuleSet.Compile(rules);
        }
        catch (ArgumentException)
        {
            return null;
        }

        return Expected(set, rules, GivenOf(rules, product));
    }

    /// <summary>The fields <paramref name="rules"/> read, with their values as the list gave <paramref name="product"/>, those with one.</summary>
    public static Dictionary<string, string> GivenOf(IEnumerable<ItemRule> rules, Product product)
    {
        var given = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string field in rules.SelectMany(r => r.Where.Keys.Prepend(r.From)))
        {
            string value = product.Before.TryGetValue(field, out string? was) ? was : product.Get(field);
            if (value.Length > 0)
            {
                given[field] = value;
            }
        }

        return given;
    }

    /// <summary>
    /// An example of what the rules give <paramref name="given"/> now: that they refuse it, or
    /// every field any rule writes, as they leave it, an empty one too, so the example says
    /// what they must not give as well as what they must.
    /// </summary>
    public static RuleCase Expected(ItemRuleSet set, IEnumerable<ItemRule> rules, IReadOnlyDictionary<string, string> given)
    {
        var fields = new Dictionary<string, string>(given, StringComparer.OrdinalIgnoreCase);
        RuleOutcome outcome = set.Apply(fields, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        var example = new RuleCase { Given = new Dictionary<string, string>(given, StringComparer.OrdinalIgnoreCase) };
        if (outcome.Misses.Count > 0)
        {
            example.Refused = true;
            return example;
        }

        foreach (string field in rules.SelectMany(ItemRuleSet.Writes).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            example.Expect[field] = fields.TryGetValue(field, out string? value) ? value : string.Empty;
        }

        return example;
    }

    /// <summary>What the rules make of <paramref name="example"/> that it does not say, or null when they agree.</summary>
    public static string? Case(ItemRuleSet rules, RuleCase example)
    {
        var fields = new Dictionary<string, string>(example.Given, StringComparer.OrdinalIgnoreCase);
        RuleOutcome outcome = rules.Apply(fields, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        if (example.Refused)
        {
            return outcome.Misses.Count > 0
                ? null
                : $"is to be refused, and the rules give {Describe(fields, outcome.Written.Keys)}";
        }

        if (outcome.Misses.Count > 0)
        {
            return $"the rules refuse it: {outcome.Misses[0].Rule}: {outcome.Misses[0].Reason}";
        }

        foreach ((string field, string expected) in example.Expect)
        {
            string got = fields.TryGetValue(field, out string? v) ? v : string.Empty;
            if (!Same(got, expected))
            {
                return $"{field} is to be \"{expected}\", and the rules give \"{got}\"";
            }
        }

        return example.Expect.Count == 0 ? "says neither what the rules give nor that they refuse it" : null;
    }

    /// <summary>
    /// Every way the rules disagree with <paramref name="example"/>, as <see cref="Case"/>
    /// says the first: each field they give otherwise, or that they refuse it or do not.
    /// Empty when they agree.
    /// </summary>
    public static IReadOnlyList<string> Differences(ItemRuleSet rules, RuleCase example)
    {
        var fields = new Dictionary<string, string>(example.Given, StringComparer.OrdinalIgnoreCase);
        RuleOutcome outcome = rules.Apply(fields, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase));
        if (example.Refused || outcome.Misses.Count > 0 || example.Expect.Count == 0)
        {
            return Case(rules, example) is { } wrong ? [wrong] : [];
        }

        return
        [
            .. example.Expect
                .Select(kv => (kv.Key, Expected: kv.Value, Got: fields.TryGetValue(kv.Key, out string? v) ? v : string.Empty))
                .Where(d => !Same(d.Got, d.Expected))
                .Select(d => $"{d.Key} is to be \"{d.Expected}\", and the rules give \"{d.Got}\""),
        ];
    }

    private static string Describe(Dictionary<string, string> fields, IEnumerable<string> written)
    {
        string[] shown = [.. written.Select(f => $"{f} \"{fields[f]}\"")];
        return shown.Length == 0 ? "it as it was" : string.Join(", ", shown);
    }

    private static bool Same(string a, string b) =>
        decimal.TryParse(a, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal x) &&
        decimal.TryParse(b, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal y)
            ? x == y
            : string.Equals(a, b, StringComparison.Ordinal);
}
