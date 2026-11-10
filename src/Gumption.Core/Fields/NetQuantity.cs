using System.Globalization;
using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Typography.Rules;

namespace Gumption.Fields;

/// <summary>How the pounds are written from 1 lb: each one of 21 CFR 101.7(m)(1)'s examples.</summary>
public enum PoundsStyle
{
    /// <summary><c>lb-oz</c>: "1 LB 12 OZ".</summary>
    Ounces,

    /// <summary><c>lb-fraction</c>: "1 3/4 LB".</summary>
    Fraction,

    /// <summary><c>lb-decimal</c>: "1.75 LB", exact, never rounded.</summary>
    Decimal,
}

public enum NetQuantityLetters
{
    /// <summary><c>upper</c>: "NET WT 28 OZ", measured on the capitals.</summary>
    Upper,

    /// <summary><c>mixed</c>: "Net Wt 28 oz", measured on the lowercase "o".</summary>
    Mixed,
}

/// <summary>
/// The form a design gives its net quantity statement, written in its token, e.g.
/// <c>{netQuantity:upper lb-oz grams}</c>. The law allows each of these; which one is
/// the design's to say, as its fonts are.
/// </summary>
/// <param name="Letters"><c>upper</c> or <c>mixed</c>. Every statement needs it.</param>
/// <param name="Pounds"><c>lb-oz</c>, <c>lb-fraction</c> or <c>lb-decimal</c>. Only a package of 1 lb or more needs it.</param>
/// <param name="Grams"><c>grams</c>: grams follow, rounded down. Without it, none print.</param>
public sealed record NetQuantityForm(NetQuantityLetters? Letters, PoundsStyle? Pounds, bool Grams)
{
    /// <summary>What a token may say, for messages.</summary>
    public const string Options = "upper or mixed; lb-oz (1 LB 12 OZ), lb-fraction (1 3/4 LB) or lb-decimal (1.75 LB); and grams if grams are to follow";

    /// <summary>The form a token's options give, or null with the reason.</summary>
    public static NetQuantityForm? Parse(string? options, out string? error)
    {
        NetQuantityLetters? letters = null;
        PoundsStyle? pounds = null;
        bool grams = false;
        foreach (string word in (options ?? string.Empty).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            switch (word.ToLowerInvariant())
            {
                case "upper" or "mixed" when letters is not null:
                case "lb-oz" or "lb-fraction" or "lb-decimal" when pounds is not null:
                    error = $"{{netQuantity:{options}}} names its {(word.StartsWith("lb", StringComparison.OrdinalIgnoreCase) ? "pounds form" : "letters")} twice";
                    return null;
                case "upper": letters = NetQuantityLetters.Upper; break;
                case "mixed": letters = NetQuantityLetters.Mixed; break;
                case "lb-oz": pounds = PoundsStyle.Ounces; break;
                case "lb-fraction": pounds = PoundsStyle.Fraction; break;
                case "lb-decimal": pounds = PoundsStyle.Decimal; break;
                case "grams": grams = true; break;
                default:
                    error = $"{{netQuantity:{options}}}: \"{word}\" is not an option; a token says {Options}";
                    return null;
            }
        }

        error = null;
        return new NetQuantityForm(letters, pounds, grams);
    }
}

/// <summary>
/// The net quantity statement: worded in the form the design's token names, and held to
/// 21 CFR 101.7 by the <c>us-fda</c> rule pack for the package in hand. A design prints
/// it with <c>{netQuantity:&lt;form&gt;}</c>, e.g. <c>{netQuantity:upper lb-oz grams}</c>.
/// </summary>
/// <remarks>
/// <para>
/// The form is the design's; the law is Gumption's. 21 CFR 101.7, read in the eCFR
/// (current to 2026-11-05) on 2026-11-09:
/// </para>
/// <list type="bullet">
/// <item>Under 4 lb, in ounces; from 1 lb, followed in parentheses by the pounds, with
/// any remainder in ounces or a common or decimal fraction of the pound (101.7(j)(1)).
/// 101.7(m)(1)'s examples: "Net Wt. 24 oz (1 lb 8 oz)", "(1 1/2 lb)", "(1.5 lb)".</item>
/// <item>From 4 lb, in pounds, with the remainder the same way (101.7(k)).</item>
/// <item>The term "net weight" is used (101.7(j)(3)), abbreviated only as 101.7(n)
/// allows: wt, oz, lb.</item>
/// <item>A metric statement may also appear (101.7(p)), in grams rounded down so it never
/// overstates the contents. Rounding down is this program's choice.</item>
/// </list>
/// <para>
/// Nothing has a default. A token that does not say what the package needs (the letters
/// always, the pounds form from 1 lb) is refused, naming the options. Only fixed weights
/// are composed; a package weighed when it is labelled, and goods sold by count, wait for
/// a scale's reading at the station.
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

    /// <summary>The statement for a fixed-weight package of <paramref name="ounces"/>, in <paramref name="form"/>.</summary>
    public static Result FixedWeight(decimal ounces, NetQuantityForm form)
    {
        if (ounces <= 0)
        {
            return new Result(null, $"a net weight of {Number(ounces)} oz is not a weight");
        }

        if (form.Letters is not { } letters)
        {
            return new Result(null, $"the design's {{netQuantity}} does not say its letters: add upper or mixed, e.g. {{netQuantity:upper lb-oz grams}}");
        }

        NetQuantityRules rules = RulePack.UsFda.NetQuantity;
        Words w = Words.For(letters, rules);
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
            if (form.Pounds is not { } style)
            {
                return new Result(null,
                    $"a net weight of {Number(ounces)} oz must also be stated in pounds (21 CFR 101.7(j)(1), (k)), and the design's " +
                    "{netQuantity} does not say how: add lb-oz (\"1 LB 12 OZ\"), lb-fraction (\"1 3/4 LB\") or lb-decimal (\"1.75 LB\"), " +
                    "all three of which 101.7(m)(1) allows");
            }

            if (Pounds(ounces, style, w) is not { } pounds)
            {
                return new Result(null,
                    $"{Number(ounces)} oz is not a common fraction of a pound; the design's {{netQuantity}} needs lb-oz or lb-decimal");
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

        if (form.Grams)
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
    /// Two cases. A <c>{netQuantity}</c> token that does not say what this package needs.
    /// And a design written before the token, whose weight line prints ounces only, e.g.
    /// <c>NET WT {fixedWeight:0.##} OZ</c>: right under a pound and wrong from one, since
    /// 101.7(j)(1) and (k) need the pounds. Either is refused, never printed short.
    /// </remarks>
    public static string? Refusal(string? zoneText, FieldContext context)
    {
        string text = WithWeightFormat(zoneText ?? string.Empty, context.Template, context.Product);
        if (!TryOunces(context.Product, out decimal ounces))
        {
            return null;
        }

        bool composes = false;
        foreach (Match token in NetQuantityField().Matches(text))
        {
            composes = true;
            NetQuantityForm? form = NetQuantityForm.Parse(token.Groups["options"].Value, out string? error);
            if (form is null)
            {
                return error;
            }

            if (FixedWeight(ounces, form).Problem is { } problem)
            {
                return problem;
            }
        }

        decimal dual = (decimal)RulePack.UsFda.NetQuantity.PoundsInParenthesesFromOunces.Value;
        if (!composes && FixedWeightField().IsMatch(text) && ounces >= dual)
        {
            return $"a net weight of {Number(ounces)} oz must also be stated in pounds, e.g. \"NET WT 28 OZ (1 LB 12 OZ)\" " +
                   "(21 CFR 101.7(j)(1), (k)), and this design's weight line prints ounces only. " +
                   "Print {netQuantity:<form>} instead, which composes the statement";
        }

        return null;
    }

    /// <summary>
    /// Whether any text zone of <paramref name="template"/> prints this product's weight:
    /// a <c>{netQuantity}</c>, a <c>{fixedWeight}</c>, or a <c>{weight}</c> with a format
    /// for the product's <c>uom</c>.
    /// </summary>
    public static bool DesignPrintsWeight(TemplateSpec template, Product product) =>
        template.Zones.Any(z => z.Type == ZoneType.Text &&
            WithWeightFormat(z.Text ?? string.Empty, template, product) is { } text &&
            (NetQuantityField().IsMatch(text) || FixedWeightField().IsMatch(text)));

    /// <summary>The <c>{netQuantity}</c> tokens in this text, each with its form, or null and why.</summary>
    public static IEnumerable<(string Token, NetQuantityForm? Form, string? Error)> Tokens(string? text)
    {
        foreach (Match token in NetQuantityField().Matches(text ?? string.Empty))
        {
            NetQuantityForm? form = NetQuantityForm.Parse(token.Groups["options"].Value, out string? error);
            yield return (token.Value, form, error);
        }
    }

    /// <summary>The product's fixed weight in ounces, when it has one.</summary>
    public static bool TryOunces(Product product, out decimal ounces) =>
        decimal.TryParse(product.Get("fixedWeight"), NumberStyles.Number, CultureInfo.InvariantCulture, out ounces) && ounces > 0;

    private static string WithWeightFormat(string text, TemplateSpec template, Product product) =>
        WeightField().IsMatch(text) && template.WeightFormats.TryGetValue(product.Get("uom"), out string? format)
            ? text + "\n" + format
            : text;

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

    [GeneratedRegex(@"\{\s*netQuantity\s*(:(?<options>[^}]*))?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetQuantityField();

    /// <summary>The words, from the pack's abbreviations (101.7(n)), in the design's letters.</summary>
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
