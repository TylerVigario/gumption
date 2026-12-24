using System.Globalization;
using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Rendering;
using Gumption.Typography.Rules;

namespace Gumption.Fields;

/// <summary>
/// The words a design prints beside <c>{bestBy}</c>, held to the law of each state the
/// station names in <see cref="StationProfile.DateLabelLaws"/> (D24).
/// </summary>
/// <remarks>
/// The words are the design's own text, and which of them is right, the quality ones or
/// the safety ones, is the labeler's to judge: this says only whether they are words the
/// law has. A date the design prints from another field, or types itself, is not known to
/// be a date, so only the phrase "sell by" is looked for there.
/// </remarks>
public static partial class DateLabelWords
{
    /// <summary>
    /// The product field that says what the law treats a product as, where that differs:
    /// "too small", "beverage", "eggs", ... The labeler's judgement, product by product.
    /// </summary>
    public const string ExceptionField = "dateException";

    private const string QualityShort = "BB";
    private const string SafetyShort = "UB";

    private static DateLabelRules Rules => DateLabelRules.UsStates;

    /// <summary>Whether <paramref name="text"/> is a date label's as far as Gumption can tell: it prints <c>{bestBy}</c>, or says "sell by".</summary>
    public static bool IsDateLabel(string? text) => PrintsBestBy(text) || SellBy().IsMatch(BoldRuns.Plain(text ?? string.Empty));

    /// <summary>Whether <paramref name="text"/> prints <c>{bestBy}</c>.</summary>
    public static bool PrintsBestBy(string? text) =>
        FieldFormatter.Placeholders(text ?? string.Empty).Any(p => p.Name.Equals("bestBy", StringComparison.OrdinalIgnoreCase));

    /// <summary>Why a text element may not print what it says of a date, under the laws that apply to food packed that day; null when it may.</summary>
    public static string? Refusal(ZoneSpec zone, FieldContext context) =>
        Problem(zone, context, law => law.From.Value <= DateOnly.FromDateTime(context.PackDate));

    /// <summary>What <see cref="Refusal"/> will say once a law that has not started yet does; null when nothing.</summary>
    public static string? Coming(ZoneSpec zone, FieldContext context)
    {
        StateDateLabels[] coming = [.. Laws(context.Station).Where(law => law.From.Value > DateOnly.FromDateTime(context.PackDate)).OrderBy(law => law.From.Value)];
        return coming.Length > 0 && Problem(zone, context, coming.Contains) is { } problem
            ? $"refused for food made from {coming[0].From.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}: {problem}"
            : null;
    }

    private static IEnumerable<StateDateLabels> Laws(StationProfile station) =>
        (station.DateLabelLaws ?? []).Select(Rules.Find).OfType<StateDateLabels>().Distinct();

    private static string? Problem(ZoneSpec zone, FieldContext context, Func<StateDateLabels, bool> applies)
    {
        StateDateLabels[] laws = [.. Laws(context.Station).Where(applies)];
        if (laws.Length == 0 || zone.Type != ZoneType.Text || string.IsNullOrEmpty(zone.Text))
        {
            return null;
        }

        string printed = Printed(zone.Text, context);
        bool sellBy = SellBy().IsMatch(printed);
        bool dated = PrintsBestBy(zone.Text) && FieldFormatter.Expand("{bestBy}", context).Length > 0;
        if (!sellBy && !dated)
        {
            return null;
        }

        string exception = context.Product.Get(ExceptionField).Trim();
        if (exception.Length > 0 && !Rules.Exceptions.Contains(exception, StringComparer.OrdinalIgnoreCase))
        {
            return $"{ExceptionField} is \"{exception}\": {Or(Rules.Exceptions)}";
        }

        laws = [.. laws.Where(law => !law.Exempt.Value.Contains(exception, StringComparer.OrdinalIgnoreCase))];
        if (laws.Length == 0)
        {
            return null;
        }

        if (sellBy)
        {
            return $"it says \"sell by\", which {Laws(laws, "refuses", "refuse")} on food ({Cites(laws, l => l.SellBy.Cite)})";
        }

        // Words that satisfy every state named, so one label can be sold in all of them.
        string[] quality = InAll(laws, l => l.Quality.Value);
        string[] safety = InAll(laws, l => l.Safety.Value);
        bool shortQuality = laws.All(l => l.ShortQualityFor.Value.Contains(exception, StringComparer.OrdinalIgnoreCase));
        bool shortSafety = laws.All(l => l.ShortSafetyFor.Value.Contains(exception, StringComparer.OrdinalIgnoreCase));
        string[] allowed = [.. quality, .. safety, .. shortQuality ? [QualityShort] : Array.Empty<string>(), .. shortSafety ? [SafetyShort] : Array.Empty<string>()];

        foreach (Match date in BestByField().Matches(zone.Text))
        {
            string before = Printed(zone.Text[..date.Index], context);
            if (before.Length == 0 ? CaptionElsewhere(zone, context, allowed) : allowed.Any(words => EndsWith(before, words)))
            {
                continue;
            }

            string last = before.Split('\n')[^1].Trim();
            string found = last.Length == 0 ? "the date has no words before it" : $"\"{last}\" is before the date";
            string where = last.Length > 0 && allowed.Any(words => last.EndsWith(words, StringComparison.Ordinal))
                ? "; start a line with them"
                : string.Empty;
            string abbreviated = EndsWith(before, QualityShort) || EndsWith(before, SafetyShort)
                ? $"; {QualityShort} and {SafetyShort} are only for a product whose {ExceptionField} the law allows them for, such as too small"
                : string.Empty;
            return $"{found}; {Laws(laws, "takes", "take")} {Or(quality, quoted: true)} for quality, or {Or(safety, quoted: true)} for safety, " +
                   $"in those letters{where}{abbreviated} ({Cites(laws, l => l.Quality.Cite, l => l.Safety.Cite)})";
        }

        return null;
    }

    /// <summary>A date alone in its element takes its words from another that prints nothing else, such as a small caption over a large date.</summary>
    private static bool CaptionElsewhere(ZoneSpec zone, FieldContext context, string[] allowed) =>
        context.Template.Zones.Any(other =>
            other != zone && other.Type == ZoneType.Text && !string.IsNullOrEmpty(other.Text) &&
            FieldFormatter.IsTruthy(other.When, context) &&
            Spaces().Replace(Printed(other.Text, context), " ").TrimEnd(':', ' ') is { } caption &&
            allowed.Contains(caption, StringComparer.Ordinal));

    /// <summary>
    /// Whether <paramref name="before"/> ends in exactly these words, letter case and all.
    /// They start a line or follow a number or a mark, never another word: "Best if Use by"
    /// ends in "Use by" and is not it.
    /// </summary>
    private static bool EndsWith(string before, string words) =>
        Regex.IsMatch(before, $@"(?:^|\n|[^\p{{L}}\s])\s*{Regex.Escape(words).Replace(@"\ ", @"\s+", StringComparison.Ordinal)}\s*:?\s*$",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static string Printed(string text, FieldContext context) => BoldRuns.Split(FieldFormatter.ExpandText(text, context)).Text;

    private static string[] InAll(StateDateLabels[] laws, Func<StateDateLabels, IReadOnlyList<string>> words) =>
        [.. words(laws[0]).Where(w => laws.All(l => words(l).Contains(w, StringComparer.Ordinal)))];

    private static string Laws(StateDateLabels[] laws, string does, string together) =>
        laws.Length == 1 ? $"{laws[0].Name}'s law {does}" : $"the laws of {string.Join(" and ", laws.Select(l => l.Name))} together {together}";

    private static string Cites(StateDateLabels[] laws, params Func<StateDateLabels, string>[] cites) =>
        string.Join("; ", laws.SelectMany(l => cites.Select(c => c(l))));

    private static string Or(IReadOnlyList<string> items, bool quoted = false)
    {
        string[] shown = quoted ? [.. items.Select(i => $"\"{i}\"")] : [.. items];
        return shown.Length == 1 ? shown[0] : $"{string.Join(", ", shown[..^1])} or {shown[^1]}";
    }

    [GeneratedRegex(@"(?<!\{)\{\s*bestBy\s*(:[^}]*)?\}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BestByField();

    [GeneratedRegex(@"\bsell[\s-]+by\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SellBy();

    [GeneratedRegex(@"\s+", RegexOptions.CultureInvariant)]
    private static partial Regex Spaces();
}
