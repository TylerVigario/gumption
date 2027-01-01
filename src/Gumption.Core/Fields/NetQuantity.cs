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

    /// <summary><c>lb-fraction</c>: "1 3/4 LB", in halves to thirty-seconds; refused for a weight that needs finer.</summary>
    Fraction,

    /// <summary><c>lb-decimal</c>: "1.75 LB", exact, never rounded; refused for a weight it would take more than two places.</summary>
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
/// The word a count is written in. 21 CFR 101.7(n) lists the abbreviations that may be
/// used "and none other", and none is for a count, so the word is spelled out.
/// </summary>
public enum CountWord
{
    /// <summary><c>count</c>: "6 COUNT".</summary>
    Count,

    /// <summary><c>pieces</c>: "6 PIECES", "1 PIECE".</summary>
    Pieces,
}

/// <summary>Where a count goes beside a weight. 101.7 fixes no order for a count with a weight.</summary>
public enum CountOrder
{
    /// <summary><c>count-first</c>: "6 PIECES, NET WT 3 OZ".</summary>
    First,

    /// <summary><c>count-last</c>: "NET WT 3 OZ, 6 PIECES".</summary>
    Last,
}

/// <summary>Whether a count stated alone follows "net contents", which 101.7(j)(3) makes optional.</summary>
public enum CountNet
{
    /// <summary><c>net-contents</c>: "NET CONTENTS 6 PIECES".</summary>
    NetContents,

    /// <summary><c>no-net</c>: "6 PIECES".</summary>
    None,
}

/// <summary>
/// The form a design gives its net quantity statement, written in its token, e.g.
/// <c>{netQuantity:upper lb-oz grams}</c>. The law allows each of these; which one is
/// the design's to say, as its fonts are.
/// </summary>
/// <param name="Letters"><c>upper</c> or <c>mixed</c>. Every statement needs it.</param>
/// <param name="Pounds"><c>lb-oz</c>, <c>lb-fraction</c> or <c>lb-decimal</c>. Only a package of 1 lb or more needs it.</param>
/// <param name="Grams"><c>grams</c>: grams follow, rounded down. Without it, none print.</param>
/// <param name="Word"><c>count</c> or <c>pieces</c>: a product's count prints in this word. Without it, a count prints only where it is the whole statement, and is refused there.</param>
/// <param name="Order"><c>count-first</c> or <c>count-last</c>. Only a product with a count and a weight needs it.</param>
/// <param name="Net"><c>net-contents</c> or <c>no-net</c>. Only a product stated by its count alone needs it.</param>
/// <param name="MarkTyped"><c>man-wt</c> or <c>no-man-wt</c>: whether a weight staff typed is marked as one. Only a product weighed as it is packed needs it.</param>
public sealed record NetQuantityForm(
    NetQuantityLetters? Letters,
    PoundsStyle? Pounds,
    bool Grams,
    CountWord? Word = null,
    CountOrder? Order = null,
    CountNet? Net = null,
    bool? MarkTyped = null)
{
    /// <summary>What a token may say, for messages.</summary>
    public const string Options =
        "upper or mixed; lb-oz (1 LB 12 OZ), lb-fraction (1 3/4 LB) or lb-decimal (1.75 LB); grams if grams are to follow; " +
        "and for a product with a count, count (6 COUNT) or pieces (6 PIECES), count-first or count-last beside a weight, " +
        "and net-contents or no-net for a count alone; " +
        "and for a product weighed as it is packed, man-wt (NET WT 1.53 LB MAN WT) or no-man-wt";

    /// <summary>The abbreviations of a count that 101.7(n) leaves out, refused with the reason rather than as unknown words.</summary>
    private static readonly HashSet<string> CountAbbreviations = new(StringComparer.OrdinalIgnoreCase) { "ct", "cnt", "pc", "pcs", "ea" };

    /// <summary>The form a token's options give, or null with the reason.</summary>
    public static NetQuantityForm? Parse(string? options, out string? error)
    {
        NetQuantityLetters? letters = null;
        PoundsStyle? pounds = null;
        bool grams = false;
        CountWord? countWord = null;
        CountOrder? order = null;
        CountNet? net = null;
        bool? markTyped = null;
        foreach (string word in (options ?? string.Empty).Split([' ', ','], StringSplitOptions.RemoveEmptyEntries))
        {
            string? twice = word.ToLowerInvariant() switch
            {
                "upper" or "mixed" when letters is not null => "letters",
                "lb-oz" or "lb-fraction" or "lb-decimal" when pounds is not null => "pounds form",
                "count" or "pieces" when countWord is not null => "count's word",
                "count-first" or "count-last" when order is not null => "count's place",
                "net-contents" or "no-net" when net is not null => "net contents",
                "man-wt" or "no-man-wt" when markTyped is not null => "mark for a typed weight",
                _ => null,
            };
            if (twice is not null)
            {
                error = $"{{netQuantity:{options}}} names its {twice} twice";
                return null;
            }

            switch (word.ToLowerInvariant())
            {
                case "upper": letters = NetQuantityLetters.Upper; break;
                case "mixed": letters = NetQuantityLetters.Mixed; break;
                case "lb-oz": pounds = PoundsStyle.Ounces; break;
                case "lb-fraction": pounds = PoundsStyle.Fraction; break;
                case "lb-decimal": pounds = PoundsStyle.Decimal; break;
                case "grams": grams = true; break;
                case "count": countWord = CountWord.Count; break;
                case "pieces": countWord = CountWord.Pieces; break;
                case "count-first": order = CountOrder.First; break;
                case "count-last": order = CountOrder.Last; break;
                case "net-contents": net = CountNet.NetContents; break;
                case "no-net": net = CountNet.None; break;
                case "man-wt": markTyped = true; break;
                case "no-man-wt": markTyped = false; break;
                default:
                    error = CountAbbreviations.Contains(word)
                        ? $"{{netQuantity:{options}}}: \"{word}\" is not an option: 21 CFR 101.7(n) lists the abbreviations that may be used, " +
                          "\"and none other\", and none is for a count, so a count is written out, as count (6 COUNT) or pieces (6 PIECES)"
                        : $"{{netQuantity:{options}}}: \"{word}\" is not an option; a token says {Options}";
                    return null;
            }
        }

        error = null;
        return new NetQuantityForm(letters, pounds, grams, countWord, order, net, markTyped);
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
/// <item>A decimal fraction is carried to two places at most, and a common fraction is in
/// halves, quarters, eighths, sixteenths or thirty-seconds (101.7(d), read on 2026-12-18).
/// Gumption never rounds a weight it was given: a weight in more places is refused, and so
/// is a pounds form that would need them, naming the forms that would not. The exception
/// 101.7(d) makes for a commodity whose trade custom uses other fractions is not taken,
/// since <c>lb-oz</c> states every such weight.</item>
/// <item>The term "net weight" is used (101.7(j)(3)), abbreviated only as 101.7(n)
/// allows: wt, oz, lb.</item>
/// <item>A metric statement may also appear (101.7(p)), in grams rounded down so it never
/// overstates the contents. Rounding down is this program's choice. The packaging law
/// asks for one on foods not packaged at the retail store level (15 U.S.C. 1453(a)(2),
/// (a)(6)), so whether grams print is the design's, for the packages it is used on.</item>
/// <item>A count may state the quantity, alone or with a weight (101.7(a)). Alone, only
/// where it gives adequate information (101.7(c)), and a solid food's statement is in
/// weight (101.7(a)), so a count alone prints only for a product whose item values say
/// <c>countAlone</c> yes: that is the labeler's judgement, product by product. The count
/// is written out, since 101.7(n) has no abbreviation for it, and "net contents" before a
/// count alone is optional (101.7(j)(3)).</item>
/// </list>
/// <para>
/// Nothing has a default. A token that does not say what the package needs (the letters
/// always, the pounds form from 1 lb, the count's word and place for a product with a
/// count) is refused, naming the options. A package weighed as it is packed is stated from
/// the weight staff type (<see cref="WeighedPackage"/>, D30), in pounds to two places, which
/// 101.7(j)(2) allows a random package, at 1 lb or under too.
/// </para>
/// </remarks>
public static partial class NetQuantity
{
    /// <summary>The field a design uses for the composed statement.</summary>
    public const string Field = "netQuantity";

    /// <summary>The product field holding how many pieces a package holds: a whole number, 1 or more.</summary>
    public const string CountField = "count";

    /// <summary>
    /// The product field saying, <c>yes</c> or <c>no</c>, whether the count alone states the
    /// quantity: the labeler's judgement for that product (101.7(a), (c)). Empty is no.
    /// </summary>
    public const string CountAloneField = "countAlone";

    /// <summary>Grams per avoirdupois ounce, exactly (NIST).</summary>
    internal const decimal GramsPerOunce = 28.349523125m;

    /// <summary>Each pounds form and the word that names it in a token.</summary>
    private static readonly (PoundsStyle Style, string Word)[] PoundsForms =
        [(PoundsStyle.Ounces, "lb-oz"), (PoundsStyle.Fraction, "lb-fraction"), (PoundsStyle.Decimal, "lb-decimal")];

    /// <summary>A statement, or why one cannot be composed.</summary>
    public sealed record Result(string? Text, string? Problem);

    /// <summary>
    /// The no-break space, U+00A0. Unicode's line breaking (UAX #14), which WPF's text
    /// layout follows in measuring a line and in drawing it, never ends a line at one.
    /// </summary>
    public const char NoBreakSpace = '\u00A0';

    /// <summary>
    /// <paramref name="statement"/>, composed in <paramref name="form"/>, as a label's text
    /// prints it: a no-break space wherever a line break would part what reads as one, so
    /// a statement too wide for its line wraps between its parts and never inside one.
    /// <list type="bullet">
    /// <item>An amount and its unit: "453 g", "1 1/2 LB", "6 PIECES". In a composed
    /// statement a number is followed only by its unit or, in a whole number and a
    /// fraction, by the rest of its amount.</item>
    /// <item>The words of the term before it: "NET WT", "Net Contents".</item>
    /// </list>
    /// "NET WT 15.99 OZ (453 g)", too wide for one line, prints as "NET WT 15.99 OZ" and
    /// "(453 g)", not as "NET WT 15.99 OZ (453" and "g)". The statement as composed, which
    /// the preflight and its messages quote, keeps ordinary spaces, and so does a
    /// barcode's data.
    /// </summary>
    public static string Printed(string statement, NetQuantityForm form)
    {
        string kept = AmountAndUnit().Replace(statement, NoBreakSpace.ToString());
        if (form.Letters is { } letters)
        {
            NetQuantityRules rules = RulePack.UsFda.NetQuantity;
            foreach (string term in new[] { Words.For(letters, rules).NetWeight, Words.NetContents(letters, rules), TypedMark(letters) })
            {
                kept = kept.Replace(term, term.Replace(' ', NoBreakSpace), StringComparison.Ordinal);
            }
        }

        return kept;
    }

    /// <summary>The statement for a fixed-weight package of <paramref name="ounces"/>, in <paramref name="form"/>.</summary>
    public static Result FixedWeight(decimal ounces, NetQuantityForm form)
    {
        if (ounces <= 0)
        {
            return new Result(null, $"a net weight of {Number(ounces)} oz is not a weight");
        }

        // Its pounds and grams are worked out from it, and a decimal holds only so much.
        if (ounces > decimal.MaxValue / GramsPerOunce)
        {
            return new Result(null, $"a net weight of {Number(ounces)} oz is too large to work out in pounds and grams");
        }

        if (TooManyPlaces(ounces) is { } places)
        {
            return new Result(null, places);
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

            if (Pounds(ounces, style, w, rules) is not { } pounds)
            {
                // lb-oz states every weight that passed TooManyPlaces, so one form at least is named.
                string others = string.Join(" or ", PoundsForms
                    .Where(f => f.Style != style && Pounds(ounces, f.Style, w, rules) is not null)
                    .Select(f => f.Word));
                string why = style == PoundsStyle.Decimal
                    ? $"{Number(ounces)} oz is {Number(ounces / 16m)} lb, more decimal places than the {rules.DecimalPlaces.Value} that 21 CFR 101.7(d) allows"
                    : $"{Number(ounces)} oz is not a fraction of a pound in halves, quarters, eighths, sixteenths or thirty-seconds, " +
                      "the only common fractions 21 CFR 101.7(d) allows";
                return new Result(null, $"{why}; the design's {{netQuantity}} needs {others}");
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

    /// <summary>The words that mark a typed weight, two of the three NIST Handbook 44 gives (2.20, S.1.12).</summary>
    private static string TypedMark(NetQuantityLetters letters) => letters == NetQuantityLetters.Upper ? "MAN WT" : "Manual Wt";

    /// <summary>The statement for a package weighed as it is packed, at <paramref name="pounds"/>, in <paramref name="form"/>.</summary>
    private static Result Weighed(decimal pounds, NetQuantityForm form)
    {
        if (form.Letters is not { } letters)
        {
            return new Result(null, $"the design's {{netQuantity}} does not say its letters: add upper or mixed, e.g. {{netQuantity:upper lb-decimal grams}}");
        }

        if (form.Pounds is not { } style)
        {
            return new Result(null,
                "this product is weighed as it is packed, and the design's {netQuantity} does not say how its pounds are written: add lb-decimal " +
                "(\"NET WT 1.53 LB\", which 21 CFR 101.7(j)(2) allows for such a package), or lb-oz or lb-fraction to write it as a fixed weight is");
        }

        if (form.MarkTyped is not { } mark)
        {
            return new Result(null,
                "this product's weight is typed in, and the design's {netQuantity} does not say whether to mark it as typed. NIST Handbook 44 (2.20, S.1.12) " +
                "has that mark on a label unless the package is a standard weight, and whether it reaches a label program is not settled: ask your weights and " +
                $"measures office, and add man-wt (\"NET WT 1.53 LB {TypedMark(NetQuantityLetters.Upper)}\") or no-man-wt");
        }

        string statement;
        if (style == PoundsStyle.Decimal || pounds == 0)
        {
            Words w = Words.For(letters, RulePack.UsFda.NetQuantity);
            statement = $"{w.NetWeight} {pounds.ToString("0.00", CultureInfo.InvariantCulture)} {w.Pounds}";
            if (form.Grams)
            {
                statement += $" ({Math.Floor(pounds * 16m * GramsPerOunce).ToString(CultureInfo.InvariantCulture)} g)";
            }
        }
        else
        {
            Result asFixed = FixedWeight(pounds * 16m, form);
            if (asFixed.Text is null)
            {
                return asFixed;
            }

            statement = asFixed.Text;
        }

        return new Result(mark ? $"{statement} {TypedMark(letters)}" : statement, null);
    }

    /// <summary>
    /// The statement for <paramref name="product"/>, in <paramref name="form"/>: its weight;
    /// its count and its weight, where the design names a word for the count; or its count
    /// alone, where the product's item values say its count alone is enough. Neither a text
    /// nor a problem for a product with neither a weight nor a count, which the preflight
    /// reports. For a product weighed as it is packed the weight is the one in
    /// <paramref name="answers"/>, whatever its <c>fixedWeight</c>.
    /// </summary>
    public static Result Statement(Product product, NetQuantityForm form, IReadOnlyDictionary<string, string>? answers = null)
    {
        if (WeighedPackage.Unclear(product) is { } unclear)
        {
            return new Result(null, unclear);
        }

        bool weighed = WeighedPackage.Is(product);
        bool hasWeight = TryOunces(product, out decimal ounces) || weighed;
        string counted = product.Get(CountField).Trim();
        if (counted.Length == 0)
        {
            return hasWeight ? Weight() : new Result(null, null);
        }

        Result Weight()
        {
            if (!weighed)
            {
                return FixedWeight(ounces, form);
            }

            // The form first: the preflight, with no weight, finds what the design leaves unsaid.
            decimal pounds = WeighedPackage.Pounds(answers, out string? problem);
            Result stated = Weighed(pounds, form);
            return stated.Problem is null && problem is not null ? new Result(null, problem) : stated;
        }

        if (!int.TryParse(counted, NumberStyles.None, CultureInfo.InvariantCulture, out int count) || count < 1)
        {
            return new Result(null, $"a count of \"{counted}\" is not a whole number of pieces, 1 or more");
        }

        if (form.Letters is not { } letters)
        {
            return new Result(null, $"the design's {{netQuantity}} does not say its letters: add upper or mixed, e.g. {{netQuantity:upper lb-oz grams}}");
        }

        if (hasWeight)
        {
            // The weight is a whole statement by itself; a design that names no word for a
            // count prints the weight alone.
            Result weight = Weight();
            if (weight.Text is null || form.Word is not { } word)
            {
                return weight;
            }

            string pieces = Count(count, word, letters);
            return form.Order switch
            {
                CountOrder.First => new Result($"{pieces}, {weight.Text}", null),
                CountOrder.Last => new Result($"{weight.Text}, {pieces}", null),
                _ => new Result(null,
                    $"the design's {{netQuantity}} prints a count beside the weight and does not say where; 21 CFR 101.7 sets no order: " +
                    $"add count-first (\"{pieces}, {weight.Text}\") or count-last (\"{weight.Text}, {pieces}\")"),
            };
        }

        string alone = product.Get(CountAloneField).Trim();
        if (!alone.Equals("yes", StringComparison.OrdinalIgnoreCase))
        {
            return new Result(null, alone.Length == 0 || alone.Equals("no", StringComparison.OrdinalIgnoreCase)
                ? $"a count of {count} and no weight: a count alone states the quantity only where it gives adequate information " +
                  "(21 CFR 101.7(c)), and a solid food's statement is in weight (101.7(a)). Give its fixedWeight, or, if its count " +
                  "alone is enough, give it countAlone yes in the item values"
                : $"countAlone is \"{alone}\": yes or no");
        }

        if (form.Word is not { } aloneWord)
        {
            return new Result(null,
                $"a count of {count} states this product's quantity, and the design's {{netQuantity}} does not say its word: " +
                "add count (\"6 COUNT\") or pieces (\"6 PIECES\"), written out because 21 CFR 101.7(n) has no abbreviation for a count");
        }

        string text = Count(count, aloneWord, letters);
        return form.Net switch
        {
            CountNet.NetContents => new Result($"{Words.NetContents(letters, RulePack.UsFda.NetQuantity)} {text}", null),
            CountNet.None => new Result(text, null),
            _ => new Result(null,
                $"a count of {count} states this product's quantity, and the design's {{netQuantity}} does not say whether " +
                "\"net contents\" goes before it, which 21 CFR 101.7(j)(3) leaves optional: " +
                $"add net-contents (\"{Words.NetContents(letters, RulePack.UsFda.NetQuantity)} {text}\") or no-net (\"{text}\")"),
        };
    }

    /// <summary>Whether the product has a count, even one that is not a number.</summary>
    public static bool HasCount(Product product) => product.Get(CountField).Trim().Length > 0;

    /// <summary>
    /// Why this zone cannot print a compliant net quantity for this product, or null.
    /// </summary>
    /// <remarks>
    /// Two cases. A <c>{netQuantity}</c> token that does not say what this package needs,
    /// or a product whose weight or count cannot be stated as it is. And a design written
    /// before the token, whose weight line prints ounces only, e.g. <c>NET WT {fixedWeight:0.##} OZ</c>:
    /// right under a pound and wrong from one, since 101.7(j)(1) and (k) need the pounds,
    /// and wrong for a weight in more than two decimal places, which such a line prints
    /// whole or rounds by its own format, perhaps up. Either is refused, never printed short.
    /// </remarks>
    public static string? Refusal(string? zoneText, FieldContext context)
    {
        string text = WithWeightFormat(zoneText ?? string.Empty, context.Template, context.Product);
        bool hasWeight = TryOunces(context.Product, out decimal ounces);
        bool weighed = WeighedPackage.Is(context.Product);
        if (weighed && FixedWeightField().IsMatch(text))
        {
            return "this product is weighed as it is packed, so {fixedWeight} is not this package's weight. Print {netQuantity:<form>} instead";
        }

        if (!hasWeight && !weighed && WeighedPackage.Unclear(context.Product) is null && !HasCount(context.Product))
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

            if (Statement(context.Product, form, context.Answers).Problem is { } problem)
            {
                return problem;
            }
        }

        if (composes || !hasWeight || !FixedWeightField().IsMatch(text))
        {
            return null;
        }

        if (TooManyPlaces(ounces) is { } places)
        {
            return places;
        }

        decimal dual = (decimal)RulePack.UsFda.NetQuantity.PoundsInParenthesesFromOunces.Value;
        if (ounces >= dual)
        {
            return $"a net weight of {Number(ounces)} oz must also be stated in pounds, e.g. \"NET WT 28 OZ (1 LB 12 OZ)\" " +
                   "(21 CFR 101.7(j)(1), (k)), and this design's weight line prints ounces only. " +
                   "Print {netQuantity:<form>} instead, which composes the statement";
        }

        return null;
    }

    /// <summary>
    /// Whether any text zone of the design shows for this product and prints its net
    /// quantity: for a product with a weight, a <c>{netQuantity}</c>, a <c>{fixedWeight}</c>,
    /// or a <c>{weight}</c> with a format for the product's <c>uom</c>; for one with a count
    /// and no weight, a <c>{netQuantity}</c>, the only field that prints a count. A zone
    /// shown only <c>when</c> the product has a <c>{fixedWeight}</c> does not show for a count.
    /// </summary>
    public static bool DesignPrintsNetQuantity(FieldContext context) =>
        context.Template.Zones.Any(z => PrintsNetQuantity(z, context.Template, context.Product) && Shows(z, context));

    /// <summary>Whether this element's text states this product's net quantity, wherever the element shows.</summary>
    internal static bool PrintsNetQuantity(ZoneSpec zone, TemplateSpec template, Product product) =>
        zone.Type == ZoneType.Text &&
        WithWeightFormat(zone.Text ?? string.Empty, template, product) is { } text &&
        (NetQuantityField().IsMatch(text) || (FixedWeightField().IsMatch(text) && TryOunces(product, out _) && !WeighedPackage.Is(product)));

    /// <summary>Whether it would for some product: its own text states one, or prints a weight format that does.</summary>
    public static bool MayPrintNetQuantity(ZoneSpec zone, TemplateSpec template) =>
        zone.Type == ZoneType.Text && zone.Text is { } text &&
        (WeightField().IsMatch(text) ? template.WeightFormats.Values.Prepend(text) : [text])
            .Any(t => NetQuantityField().IsMatch(t) || FixedWeightField().IsMatch(t));

    private static bool Shows(ZoneSpec zone, FieldContext context)
    {
        try
        {
            return FieldFormatter.IsTruthy(zone.When, context);
        }
        catch (FieldFormatException)
        {
            return false;
        }
    }

    /// <summary>Whether any of the configuration's designs and weight formats prints a count: a <c>{netQuantity}</c> naming a word for one.</summary>
    public static bool AnyDesignPrintsCounts(LabelConfig config) =>
        config.Templates.Any(t => t.Zones.Select(z => z.Text).Concat(t.WeightFormats.Values)
            .SelectMany(Tokens)
            .Any(token => token.Form?.Word is not null));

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

    internal static string WithWeightFormat(string text, TemplateSpec template, Product product) =>
        WeightField().IsMatch(text) && template.WeightFormats.TryGetValue(product.Get("uom"), out string? format)
            ? text + "\n" + format
            : text;

    /// <summary>
    /// Why a weight of <paramref name="ounces"/> cannot be stated as given, or null: it is in
    /// more decimal places than 101.7(d) allows. Never rounded here, since which way to round
    /// a stated weight is the labeler's, and rounding up overstates the contents.
    /// </summary>
    private static string? TooManyPlaces(decimal ounces)
    {
        int places = RulePack.UsFda.NetQuantity.DecimalPlaces.Value;
        return decimal.Round(ounces, places) == ounces
            ? null
            : $"a net weight of {Number(ounces)} oz is in more decimal places than the {places} that 21 CFR 101.7(d) allows: " +
              $"give its fixedWeight in {places} places at most";
    }

    /// <summary>The pounds in <paramref name="style"/>, or null where 101.7(d) does not allow that form for this weight.</summary>
    private static string? Pounds(decimal ounces, PoundsStyle style, Words w, NetQuantityRules rules)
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
                // ounces / 16 is always a finite decimal, so this is exact; never rounded, and
                // refused where it runs past 101.7(d)'s places, as 17 oz's 1.0625 lb does.
                decimal decimalPounds = ounces / 16m;
                return decimal.Round(decimalPounds, rules.DecimalPlaces.Value) == decimalPounds
                    ? $"{Number(decimalPounds)} {w.Pounds}"
                    : null;

            case PoundsStyle.Fraction:
                foreach (int d in rules.FractionDenominators.Value)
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
    internal static string Number(decimal value) =>
        (value / 1.0000000000000000000000000000m).ToString(CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\{\s*weight\s*(:[^}]*)?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex WeightField();

    [GeneratedRegex(@"\{\s*fixedWeight\s*(:[^}]*)?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FixedWeightField();

    [GeneratedRegex(@"\{\s*netQuantity\s*(:(?<options>[^}]*))?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NetQuantityField();

    /// <summary>
    /// A space after a digit and before more of the same line: in a composed statement,
    /// between an amount and its unit, or a whole number and its fraction. Not before an
    /// opening parenthesis, which no composed statement puts after a number.
    /// </summary>
    [GeneratedRegex(@"(?<=\d) (?=[^\s(])", RegexOptions.CultureInvariant)]
    private static partial Regex AmountAndUnit();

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

        /// <summary>The pack's term before a count, "net contents" (101.7(j)(3)), in the design's letters: "NET CONTENTS", "Net Contents".</summary>
        public static string NetContents(NetQuantityLetters letters, NetQuantityRules rules)
        {
            string term = rules.CountTerm.Value;
            return letters == NetQuantityLetters.Upper
                ? term.ToUpperInvariant()
                : string.Join(' ', term.Split(' ').Select(w => char.ToUpperInvariant(w[0]) + w[1..]));
        }
    }

    /// <summary>A count in its word and the design's letters: "6 PIECES", "1 piece", "6 COUNT".</summary>
    private static string Count(int count, CountWord word, NetQuantityLetters letters)
    {
        string text = word switch
        {
            CountWord.Count => "count",
            CountWord.Pieces => count == 1 ? "piece" : "pieces",
            _ => throw new ArgumentOutOfRangeException(nameof(word)),
        };
        return $"{count.ToString(CultureInfo.InvariantCulture)} {(letters == NetQuantityLetters.Upper ? text.ToUpperInvariant() : text)}";
    }
}
