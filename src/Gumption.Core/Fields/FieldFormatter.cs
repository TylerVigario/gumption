using System.Globalization;
using System.Text;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>Everything a placeholder can refer to when one label is drawn.</summary>
public sealed record FieldContext(Product Product, StationProfile Station, TemplateSpec Template, DateTime PackDate)
{
    /// <summary>
    /// Whether the text is drawn as words on the label (<see cref="FieldFormatter.ExpandText"/>),
    /// where a net quantity statement keeps each amount on one line with its unit
    /// (<see cref="NetQuantity.Printed"/>); not a barcode's data or a condition.
    /// </summary>
    internal bool AsLabelText { get; init; }

    /// <summary>Whether a barcode's digits are being worked out, which so cannot be among themselves (<see cref="BarcodePrice.Digits"/>).</summary>
    internal bool WritingBarcodeDigits { get; init; }

    /// <summary>Whether a GS1 barcode's data is being worked out, which so cannot hold its own text (<see cref="Gs1Barcode.Text"/>).</summary>
    internal bool WritingGs1 { get; init; }

    /// <summary>
    /// What staff entered for each question the design asks (<see cref="CounterQuestions"/>),
    /// by its label, case ignored; null where no one is asked, as in the preflight.
    /// </summary>
    public IReadOnlyDictionary<string, string>? Answers { get; init; }

    /// <summary>Which label of the print this is (<see cref="LabelNumbers"/>); null where nothing says how many print.</summary>
    public LabelNumber? Number { get; init; }
}

/// <summary>
/// A placeholder that cannot be written for this product as the design says, e.g. a
/// format for whole numbers given a price. The renderer refuses the zone and says why;
/// the loader catches what it can before then (<see cref="FieldFormatter.FormatProblem"/>).
/// </summary>
public sealed class FieldFormatException(string message) : Exception(message);

/// <summary>
/// Expands <c>{field}</c> and <c>{field:format}</c> in configured text.
/// </summary>
/// <remarks>
/// <para>Names resolve in this order:</para>
/// <list type="bullet">
/// <item><c>station.&lt;key&gt;</c> -- the station's <see cref="StationProfile.Values"/>.</item>
/// <item><c>packDate</c> -- the day the label says its food was packed: the day of printing,
/// unless the station lets staff choose another (D25). A pack-date code of two-digit year
/// then Julian day is <c>{packDate:yyjjj}</c>, e.g. "26313".</item>
/// <item><c>bestBy</c> -- pack date plus the product's <c>shelfLifeDays</c>; empty without it, or at 0.</item>
/// <item><c>ask:&lt;question&gt;</c> -- what staff enter at the counter for the question,
/// e.g. <c>{ask:Lot code}</c> (<see cref="CounterQuestions"/>, D26).</item>
/// <item><c>labelNumber</c> and <c>labelCount</c> -- which label of the print this is, and
/// of how many: "Box 3 of 12" (<see cref="LabelNumbers"/>, D41).</item>
/// <item><c>netQuantity:&lt;form&gt;</c> -- the net quantity statement, composed from the
/// product's <c>fixedWeight</c> (ounces) in the form the token names, e.g.
/// <c>{netQuantity:upper lb-oz grams}</c>, and held to the rule pack (<see cref="NetQuantity"/>).</item>
/// <item><c>totalPrice</c> -- what a package weighed as it is packed costs, its price per
/// pound times the weight staff enter (<see cref="WeighedPackage"/>, D30).</item>
/// <item><c>barcodePrice:&lt;digits&gt;</c> -- what the package costs, as a register reads it
/// from a barcode, and <c>barcodeDigits</c> -- the digits to print under one
/// (<see cref="BarcodePrice"/>, D31).</item>
/// <item><c>gs1Text</c> -- what the label's GS1 barcodes say, to print beside them, and
/// <c>packageWeight</c> -- for a barcode, the weight staff enter for a package weighed as
/// it is packed (<see cref="Gs1Barcode"/>, D35).</item>
/// <item><c>statement:&lt;kind&gt;</c> -- one statement of Larder's file, by what it is, e.g.
/// <c>{statement:storage}</c>, and <c>statements</c> -- every one the design gives no other
/// place (<see cref="StatementPlace"/>, D84).</item>
/// <item><c>weight</c> -- the template's weight format for the product's <c>uom</c>.</item>
/// <item>anything else -- a product field.</item>
/// </list>
/// <para>
/// Formats: numbers take .NET numeric formats (<c>0.00</c>, <c>N2</c>), and a whole number
/// also the formats for whole numbers (<c>D5</c> pads to five digits); dates take
/// <c>yyyy yy MM dd jjj</c>, where <c>jjj</c> is the three-digit day of the year.
/// </para>
/// <para>
/// A placeholder that cannot be written as configured throws <see cref="FieldFormatException"/>.
/// </para>
/// <para>
/// A line whose placeholders all came out empty is dropped, so an absent allergen
/// statement takes its line with it instead of leaving a stray label word.
/// </para>
/// </remarks>
public static class FieldFormatter
{
    private const int MaxDepth = 4;

    public static string Expand(string template, FieldContext context) => Expand(template, context, 0);

    /// <summary>
    /// <see cref="Expand(string, FieldContext)"/> for a text element, drawn as words on the
    /// label: a net quantity statement in it keeps each amount on one line with its unit
    /// (<see cref="NetQuantity.Printed"/>), and the template's bold runs are kept, for
    /// <see cref="BoldRuns.Split"/>, while any value's are not.
    /// </summary>
    public static string ExpandText(string template, FieldContext context) => Expand(template, context with { AsLabelText = true }, 0);

    /// <summary>
    /// Whether a <see cref="ZoneSpec.When"/> condition holds: the expansion is not
    /// empty, not a number equal to zero, and not "false" or "no".
    /// </summary>
    public static bool IsTruthy(string? condition, FieldContext context)
    {
        if (condition is null)
        {
            return true;
        }

        string value = Expand(condition, context).Trim();
        if (value.Length == 0 ||
            value.Equals("false", StringComparison.OrdinalIgnoreCase) ||
            value.Equals("no", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !(double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double n) && n == 0);
    }

    private static string Expand(string template, FieldContext context, int depth)
    {
        if (depth > MaxDepth)
        {
            throw new FieldFormatException($"a weight format refers to {{weight}}, so it never ends; write the weight itself");
        }

        // A text zone's own bold runs, and never a value's (BoldRuns).
        bool runs = context.AsLabelText && depth == 0;
        string[] lines = (runs ? BoldRuns.Mark(template) : template).Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>(lines.Length);

        foreach (string line in lines)
        {
            string expanded = ExpandLine(line, context, depth, out int placeholders, out int filled);
            if (placeholders > 0 && filled == 0)
            {
                continue;
            }

            kept.Add((runs ? BoldRuns.DropEmpty(expanded) : expanded).TrimEnd());
        }

        return string.Join("\n", kept).Trim();
    }

    private static string ExpandLine(string line, FieldContext context, int depth, out int placeholders, out int filled)
    {
        placeholders = 0;
        filled = 0;
        var sb = new StringBuilder(line.Length * 2);

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '{' && i + 1 < line.Length && line[i + 1] == '{')
            {
                sb.Append('{');
                i++;
                continue;
            }

            if (c == '}' && i + 1 < line.Length && line[i + 1] == '}')
            {
                sb.Append('}');
                i++;
                continue;
            }

            if (c != '{')
            {
                sb.Append(c);
                continue;
            }

            int close = line.IndexOf('}', i + 1);
            if (close < 0)
            {
                sb.Append(line, i, line.Length - i);
                break;
            }

            string token = line[(i + 1)..close];
            int colon = token.IndexOf(':');
            string name = (colon < 0 ? token : token[..colon]).Trim();
            string? format = colon < 0 ? null : token[(colon + 1)..];

            // Larder's words have their own bold, as the law asks of some, unless the design has them all in bold.
            bool inBold = context.AsLabelText && sb.ToString() is var before && before.LastIndexOf(BoldRuns.Open) > before.LastIndexOf(BoldRuns.Close);
            string? larder = LarderLabel.Text(name, format, context, bold: !inBold);
            string value = larder ?? Resolve(name, format, context, depth);
            placeholders++;
            if (value.Length > 0)
            {
                filled++;
            }

            sb.Append(context.AsLabelText && larder is null ? BoldRuns.Strip(value) : value);
            i = close;
        }

        return sb.ToString();
    }

    private static string Resolve(string name, string? format, FieldContext context, int depth)
    {
        if (name.StartsWith("station.", StringComparison.OrdinalIgnoreCase))
        {
            return context.Station.Values.TryGetValue(name["station.".Length..], out string? v) ? v : string.Empty;
        }

        if (name.Equals("packDate", StringComparison.OrdinalIgnoreCase))
        {
            return FormatDate(context.PackDate, format ?? "yyyy-MM-dd");
        }

        if (name.Equals("bestBy", StringComparison.OrdinalIgnoreCase))
        {
            return BestByDate.Of(context.Product, context.PackDate) is { } bestBy ? FormatDate(bestBy, format ?? "yyyy-MM-dd") : string.Empty;
        }

        if (CounterQuestions.IsAsk(name))
        {
            return CounterQuestions.Answer(format, context);
        }

        if (LabelNumbers.Is(name))
        {
            return FormatNumber(LabelNumbers.Value(name, context), format ?? "0", name);
        }

        if (name.Equals(NetQuantity.Field, StringComparison.OrdinalIgnoreCase))
        {
            // A statement that cannot be composed is empty here; the renderer refuses the
            // zone and says why (NetQuantity.Refusal), so it is never silently left off.
            if (NetQuantityForm.Parse(format, out _) is not { } form || NetQuantity.Statement(context.Product, form, context.Answers).Text is not { } statement)
            {
                return string.Empty;
            }

            return context.AsLabelText ? NetQuantity.Printed(statement, form) : statement;
        }

        if (name.Equals(WeighedPackage.TotalPrice, StringComparison.OrdinalIgnoreCase)
            && (WeighedPackage.Is(context.Product) || WeighedPackage.Unclear(context.Product) is not null))
        {
            return WeighedPackage.Total(context) is { } total ? FormatNumber(total, format ?? "0.00", name) : string.Empty;
        }

        if (name.Equals(BarcodePrice.Field, StringComparison.OrdinalIgnoreCase))
        {
            return BarcodePrice.Write(format, context);
        }

        if (name.Equals(BarcodePrice.DigitsField, StringComparison.OrdinalIgnoreCase))
        {
            return BarcodePrice.Digits(context);
        }

        if (name.Equals(Gs1Barcode.Field, StringComparison.OrdinalIgnoreCase))
        {
            return Gs1Barcode.Text(format, context);
        }

        if (name.Equals(WeighedPackage.PackageWeight, StringComparison.OrdinalIgnoreCase)
            && (WeighedPackage.Is(context.Product) || WeighedPackage.Unclear(context.Product) is not null))
        {
            return FormatNumber(WeighedPackage.Weight(context), format ?? "0.00", name);
        }

        if (name.Equals("weight", StringComparison.OrdinalIgnoreCase))
        {
            string uom = context.Product.Get("uom");
            return context.Template.WeightFormats.TryGetValue(uom, out string? weightFormat)
                ? Expand(weightFormat, context, depth + 1)
                : string.Empty;
        }

        string raw = context.Product.Get(name);
        if (format is null || raw.Length == 0)
        {
            return raw;
        }

        return decimal.TryParse(raw, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal number)
            ? FormatNumber(number, format, name)
            : raw;
    }

    /// <summary>
    /// A number in a .NET numeric format. A whole number also takes the formats for whole
    /// numbers, such as <c>D5</c>, which a decimal refuses.
    /// </summary>
    private static string FormatNumber(decimal number, string format, string name)
    {
        try
        {
            return number.ToString(format, CultureInfo.InvariantCulture);
        }
        catch (FormatException)
        {
        }

        if (number == decimal.Truncate(number) && number >= long.MinValue && number <= long.MaxValue)
        {
            try
            {
                return ((long)number).ToString(format, CultureInfo.InvariantCulture);
            }
            catch (FormatException)
            {
            }
        }

        throw new FieldFormatException(FormatProblem(format) is { } problem
            ? $"{{{name}:{format}}}: {problem}"
            : $"{{{name}:{format}}}: {number.ToString(CultureInfo.InvariantCulture)} is not a whole number, which \"{format}\" writes only");
    }

    /// <summary>
    /// Why <paramref name="format"/> writes no number at all, or null when it writes some.
    /// For the loader, which knows the format but not the numbers it will be given.
    /// </summary>
    public static string? FormatProblem(string format)
    {
        foreach (Func<string> attempt in new Func<string>[]
                 {
                     () => 1.5m.ToString(format, CultureInfo.InvariantCulture),
                     () => 1L.ToString(format, CultureInfo.InvariantCulture),
                 })
        {
            try
            {
                _ = attempt();
                return null;
            }
            catch (FormatException)
            {
            }
        }

        return $"\"{format}\" is not a .NET number format (0.00, N2, D5, ...)";
    }

    /// <summary>The station values <paramref name="template"/> names as <c>{station.&lt;key&gt;}</c>: their keys.</summary>
    public static IEnumerable<string> StationValues(string template) =>
        Placeholders(template)
            .Select(p => p.Name)
            .Where(n => n.StartsWith("station.", StringComparison.OrdinalIgnoreCase))
            .Select(n => n["station.".Length..])
            .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Every placeholder in <paramref name="template"/>, as
    /// <see cref="Expand(string, FieldContext)"/> reads them: its name, and its format if it has one.
    /// </summary>
    public static IEnumerable<(string Name, string? Format)> Placeholders(string template)
    {
        foreach (string line in template.Replace("\r\n", "\n").Split('\n'))
        {
            for (int i = 0; i < line.Length; i++)
            {
                if ((line[i] == '{' || line[i] == '}') && i + 1 < line.Length && line[i + 1] == line[i])
                {
                    i++;
                    continue;
                }

                if (line[i] != '{')
                {
                    continue;
                }

                int close = line.IndexOf('}', i + 1);
                if (close < 0)
                {
                    break;
                }

                string token = line[(i + 1)..close];
                int colon = token.IndexOf(':');
                yield return colon < 0 ? (token.Trim(), null) : (token[..colon].Trim(), token[(colon + 1)..]);
                i = close;
            }
        }
    }

    /// <summary>Date formatting with a Julian-day token, which .NET does not have.</summary>
    public static string FormatDate(DateTime date, string format)
    {
        var sb = new StringBuilder(format.Length + 4);
        int i = 0;
        while (i < format.Length)
        {
            if (Match(format, i, "yyyy"))
            {
                sb.Append(date.Year.ToString("0000", CultureInfo.InvariantCulture));
                i += 4;
            }
            else if (Match(format, i, "yy"))
            {
                sb.Append((date.Year % 100).ToString("00", CultureInfo.InvariantCulture));
                i += 2;
            }
            else if (Match(format, i, "jjj"))
            {
                sb.Append(date.DayOfYear.ToString("000", CultureInfo.InvariantCulture));
                i += 3;
            }
            else if (Match(format, i, "MM"))
            {
                sb.Append(date.Month.ToString("00", CultureInfo.InvariantCulture));
                i += 2;
            }
            else if (Match(format, i, "dd"))
            {
                sb.Append(date.Day.ToString("00", CultureInfo.InvariantCulture));
                i += 2;
            }
            else
            {
                sb.Append(format[i]);
                i++;
            }
        }

        return sb.ToString();
    }

    private static bool Match(string s, int at, string token) =>
        string.CompareOrdinal(s, at, token, 0, token.Length) == 0;
}
