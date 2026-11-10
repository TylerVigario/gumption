using System.Globalization;
using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Typography.Rules;

namespace Gumption.Fields;

/// <summary>
/// The net quantity statement, composed from the package's weight by the <c>us-fda</c>
/// rule pack and the site's choices, rather than written as a format string in each
/// design. A design prints it with <c>{netQuantity}</c>.
/// </summary>
/// <remarks>
/// <para>
/// 21 CFR 101.7, read in the eCFR (current to 2026-11-05) on 2026-11-09:
/// </para>
/// <list type="bullet">
/// <item>Under 4 lb, in ounces; from 1 lb, followed in parentheses by the pounds, with
/// any remainder in ounces or a common or decimal fraction of the pound (101.7(j)(1)).
/// 101.7(m)(1)'s examples: "Net Wt. 24 oz (1 lb 8 oz)", "(1 1/2 lb)", "(1.5 lb)". Which
/// of the three is the site's choice (<see cref="NetQuantitySettings.Pounds"/>), with no
/// default: until a site makes it, a package of 1 lb or more is refused.</item>
/// <item>From 4 lb, in pounds, with the remainder the same way (101.7(k)).</item>
/// <item>The term "net weight" is used (101.7(j)(3)), abbreviated only as 101.7(n)
/// allows: wt, oz, lb.</item>
/// <item>A metric statement may also appear (101.7(p)): the site's choice
/// (<see cref="NetQuantitySettings.Metric"/>), in grams rounded down so it never
/// overstates the contents. Rounding down is this program's choice.</item>
/// <item>None of the site's choices has a default. A statement that needs one the
/// configuration has not made is refused, naming the options.</item>
/// </list>
/// <para>
/// Only fixed weights are composed. A package weighed when it is labelled, and goods
/// sold by count, wait for a scale's reading at the station.
/// </para>
/// </remarks>
public static partial class NetQuantity
{
    /// <summary>The field a design uses for the composed statement.</summary>
    public const string Field = "netQuantity";

    /// <summary>Grams per avoirdupois ounce, exactly (NIST).</summary>
    private const decimal GramsPerOunce = 28.349523125m;

    private static readonly int[] Denominators = [2, 4, 8, 16, 32, 64];

    /// <summary>A statement, or why one cannot be composed.</summary>
    public sealed record Result(string? Text, string? Problem);

    /// <summary>The statement for a fixed-weight package of <paramref name="ounces"/>.</summary>
    public static Result FixedWeight(decimal ounces, NetQuantitySettings settings)
    {
        if (ounces <= 0)
        {
            return new Result(null, $"a net weight of {Number(ounces)} oz is not a weight");
        }

        var unset = new List<string>();
        if (settings.Metric is null)
        {
            unset.Add("netQuantity.metric (true for grams after the weight, false for none; 101.7(p) allows them)");
        }

        if (settings.Letters is null)
        {
            unset.Add("netQuantity.letters (upper for \"NET WT 7 OZ\", mixed for \"Net Wt 7 oz\")");
        }

        if (unset.Count > 0)
        {
            return new Result(null, $"this site has not chosen how its net quantity is worded: set {string.Join(" and ", unset)}");
        }

        NetQuantityRules rules = RulePack.UsFda.NetQuantity;
        Words w = Words.For(settings.Letters!.Value, rules);
        decimal dual = (decimal)rules.PoundsInParenthesesFromOunces.Value;
        decimal poundsOnly = (decimal)rules.PoundsOnlyFromOunces.Value;

        string statement;
        bool hasParentheses = false;
        if (ounces < dual)
        {
            statement = $"{w.NetWeight} {Number(ounces)} {w.Ounces}";
        }
        else
        {
            if (settings.Pounds is not { } style)
            {
                return new Result(null,
                    $"a net weight of {Number(ounces)} oz must also be stated in pounds (21 CFR 101.7(j)(1), (k)), and this site " +
                    "has not chosen how: set netQuantity.pounds to ounces (\"1 LB 12 OZ\"), fraction (\"1 3/4 LB\") or " +
                    "decimal (\"1.75 LB\"), all three of which 101.7(m)(1) allows");
            }

            if (Pounds(ounces, style, w) is not { } pounds)
            {
                return new Result(null,
                    $"{Number(ounces)} oz is not a common fraction of a pound; set the site's pounds to ounces or decimal");
            }

            if (ounces < poundsOnly)
            {
                statement = $"{w.NetWeight} {Number(ounces)} {w.Ounces} ({pounds})";
                hasParentheses = true;
            }
            else
            {
                statement = $"{w.NetWeight} {pounds}";
            }
        }

        if (settings.Metric == true)
        {
            string grams = Math.Floor((ounces * GramsPerOunce) + 0.000000001m).ToString(CultureInfo.InvariantCulture);
            statement += hasParentheses ? $" {grams} g" : $" ({grams} g)";
        }

        return new Result(statement, null);
    }

    /// <summary>
    /// Why this zone cannot print a compliant net quantity for this product, or null.
    /// </summary>
    /// <remarks>
    /// A design written before <c>{netQuantity}</c> prints the weight with a format such
    /// as <c>NET WT {fixedWeight:0.##} OZ</c>. That is right under a pound and wrong from
    /// one: 101.7(j)(1) and (k) need the pounds. Such a zone is refused for a package of
    /// 1 lb or more rather than printed short.
    /// </remarks>
    public static string? Refusal(string? zoneText, FieldContext context)
    {
        string text = zoneText ?? string.Empty;
        if (WeightField().IsMatch(text) &&
            context.Template.WeightFormats.TryGetValue(context.Product.Get("uom"), out string? format))
        {
            text += "\n" + format;
        }

        if (!TryOunces(context.Product, out decimal ounces))
        {
            return null;
        }

        if (NetQuantityField().IsMatch(text))
        {
            return FixedWeight(ounces, context.NetQuantity).Problem;
        }

        decimal dual = (decimal)RulePack.UsFda.NetQuantity.PoundsInParenthesesFromOunces.Value;
        if (FixedWeightField().IsMatch(text) && ounces >= dual)
        {
            return $"a net weight of {Number(ounces)} oz must also be stated in pounds, e.g. \"NET WT 28 OZ (1 LB 12 OZ)\" " +
                   "(21 CFR 101.7(j)(1), (k)), and this design's weight line prints ounces only. " +
                   "Print {netQuantity} instead, which composes the statement";
        }

        return null;
    }

    /// <summary>The product's fixed weight in ounces, when it has one.</summary>
    public static bool TryOunces(Product product, out decimal ounces) =>
        decimal.TryParse(product.Get("fixedWeight"), NumberStyles.Number, CultureInfo.InvariantCulture, out ounces) && ounces > 0;

    private static string? Pounds(decimal ounces, PoundsStyle style, Words w)
    {
        decimal whole = Math.Floor(ounces / 16m);
        decimal remainder = ounces - (whole * 16m);
        string pounds = $"{Number(whole)} {w.Pounds}";
        if (remainder == 0)
        {
            return pounds;
        }

        switch (style)
        {
            case PoundsStyle.Ounces:
                return $"{pounds} {Number(remainder)} {w.Ounces}";

            case PoundsStyle.Decimal:
                // ounces / 16 is always a finite decimal, so this is exact, never rounded.
                return $"{Number(ounces / 16m)} {w.Pounds}";

            case PoundsStyle.Fraction:
                foreach (int d in Denominators)
                {
                    decimal n = remainder * d / 16m;
                    if (n == Math.Floor(n))
                    {
                        return $"{Number(whole)} {Number(n)}/{d} {w.Pounds}";
                    }
                }

                return null;

            default:
                throw new ArgumentOutOfRangeException(nameof(style));
        }
    }

    /// <summary>A decimal as written, exactly, with no trailing zeros.</summary>
    private static string Number(decimal value) =>
        (value / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\{\s*weight\s*(:[^}]*)?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WeightField();

    [GeneratedRegex(@"\{\s*fixedWeight\s*(:[^}]*)?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FixedWeightField();

    [GeneratedRegex(@"\{\s*netQuantity\s*(:[^}]*)?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetQuantityField();

    /// <summary>The words, from the pack's abbreviations (101.7(n)), in the site's letters.</summary>
    private sealed record Words(string NetWeight, string Ounces, string Pounds)
    {
        public static Words For(NetQuantityLetters letters, NetQuantityRules rules)
        {
            Dictionary<string, string> abbr = rules.Abbreviations.Value;
            string wt = abbr["weight"];
            string oz = abbr["ounce"];
            string lb = abbr["pound"];
            return letters == NetQuantityLetters.Upper
                ? new Words($"NET {wt.ToUpperInvariant()}", oz.ToUpperInvariant(), lb.ToUpperInvariant())
                : new Words($"Net {char.ToUpperInvariant(wt[0])}{wt[1..]}", oz, lb);
        }
    }
}
