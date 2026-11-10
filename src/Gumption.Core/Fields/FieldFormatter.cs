using System.Globalization;
using System.Text;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>Everything a placeholder can refer to when one label is drawn.</summary>
public sealed record FieldContext(Product Product, StationProfile Station, TemplateSpec Template, DateTime PackDate, NetQuantitySettings? NetQuantitySettings = null)
{
    /// <summary>The site's net quantity wording; the defaults when none was given.</summary>
    public NetQuantitySettings NetQuantity { get; } = NetQuantitySettings ?? new NetQuantitySettings();
}

/// <summary>
/// Expands <c>{field}</c> and <c>{field:format}</c> in configured text.
/// </summary>
/// <remarks>
/// <para>Names resolve in this order:</para>
/// <list type="bullet">
/// <item><c>station.&lt;key&gt;</c> -- the station's <see cref="StationProfile.Values"/>.</item>
/// <item><c>packDate</c> -- the day of printing. A pack-date code of two-digit year
/// then Julian day is <c>{packDate:yyjjj}</c>, e.g. "26313".</item>
/// <item><c>bestBy</c> -- pack date plus the product's <c>shelfLifeDays</c>; empty without it.</item>
/// <item><c>netQuantity</c> -- the net quantity statement, composed from the product's
/// <c>fixedWeight</c> (ounces) by the rule pack and the site's choices (<see cref="NetQuantity"/>).</item>
/// <item><c>weight</c> -- the template's weight format for the product's <c>uom</c>.</item>
/// <item>anything else -- a product field.</item>
/// </list>
/// <para>
/// Formats: numbers take .NET numeric formats (<c>0.00</c>, <c>N2</c>); dates take
/// <c>yyyy yy MM dd jjj</c>, where <c>jjj</c> is the three-digit day of the year.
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
            throw new InvalidOperationException($"field expansion nested more than {MaxDepth} deep -- a weight format refers to itself?");
        }

        string[] lines = template.Replace("\r\n", "\n").Split('\n');
        var kept = new List<string>(lines.Length);

        foreach (string line in lines)
        {
            string expanded = ExpandLine(line, context, depth, out int placeholders, out int filled);
            if (placeholders > 0 && filled == 0)
            {
                continue;
            }

            kept.Add(expanded.TrimEnd());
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

            string value = Resolve(name, format, context, depth);
            placeholders++;
            if (value.Length > 0)
            {
                filled++;
            }

            sb.Append(value);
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
            string days = context.Product.Get("shelfLifeDays");
            return double.TryParse(days, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) && d > 0
                ? FormatDate(context.PackDate.AddDays(d), format ?? "yyyy-MM-dd")
                : string.Empty;
        }

        if (name.Equals(NetQuantity.Field, StringComparison.OrdinalIgnoreCase))
        {
            // A statement that cannot be composed is empty here; the renderer refuses the
            // zone and says why (NetQuantity.Refusal), so it is never silently left off.
            return NetQuantity.TryOunces(context.Product, out decimal ounces)
                ? NetQuantity.FixedWeight(ounces, context.NetQuantity).Text ?? string.Empty
                : string.Empty;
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
            ? number.ToString(format, CultureInfo.InvariantCulture)
            : raw;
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
