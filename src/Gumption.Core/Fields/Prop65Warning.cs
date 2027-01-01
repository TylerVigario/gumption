using System.Globalization;
using System.Text.RegularExpressions;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Gumption.Typography;
using Gumption.Typography.Rules;

namespace Gumption.Fields;

/// <summary>
/// A Proposition 65 warning printed on a label, held to the safe harbor California sets for a
/// food's (D37), as findings: its words, its bold, its box and the short form's type size.
/// </summary>
/// <remarks>
/// Never a refusal: the safe harbor is not the only lawful warning. Nothing here says that a
/// food needs one. A warning that is an image is not read.
/// </remarks>
public static partial class Prop65Warning
{
    public const string Field = "warnings";

    private static readonly Prop65Rules Rules = Prop65Rules.Food;

    private static readonly Regex[] ShortForm = [.. Rules.ShortForm.Value.Select(Pattern)];
    private static readonly Regex[] Longer = [.. Rules.Full.Value.Concat(Rules.Acrylamide.Value).Select(Pattern)];

    /// <summary>What is not as the safe harbor has it, for each warning the label prints; empty when it prints none.</summary>
    public static IEnumerable<string> Findings(TemplateSpec template, LabelRender render, FieldContext context)
    {
        foreach (ZoneSpec zone in template.Zones.Where(z => z.Type == ZoneType.Text))
        {
            if (render.Zones.FirstOrDefault(o => o.ZoneId == zone.Id) is not { Status: ZoneStatus.Drawn, Text: { } text } drawn || !IsWarning(text))
            {
                continue;
            }

            Match signal = Signal().Match(text);
            bool shortForm = false;
            if (!signal.Success)
            {
                yield return $"{zone.Id}: this Proposition 65 warning does not open with {Or(Rules.SignalWords.Value)}, in capitals ({Rules.SignalWords.Cite})";
            }
            else
            {
                if (!IsBold(zone, context, signal))
                {
                    yield return $"{zone.Id}: \"{signal.Value}\" is not in bold ({Rules.SignalWords.Cite}): put it in a bold run, <b>{signal.Value}</b>";
                }

                string words = Spaces().Replace(text[(signal.Index + signal.Length)..], " ").Trim();
                shortForm = ShortForm.Any(p => p.IsMatch(words));
                if (!shortForm && !Longer.Any(p => p.IsMatch(words)))
                {
                    yield return $"{zone.Id}: the words after \"{signal.Value}\" are not ones California gives for a food's label{Hint(words)} (27 CCR 25607.2)";
                }
            }

            if (shortForm && drawn.Size is { } size && size.Value < Rules.ShortFormMinimumPoints.Value)
            {
                yield return string.Create(CultureInfo.InvariantCulture, $"{zone.Id}: the short warning prints at {size}, and may not be under {Rules.ShortFormMinimumPoints.Value} pt ({Rules.ShortFormMinimumPoints.Cite})");
            }

            if (signal.Success && text[..signal.Index].Trim().Length > 0)
            {
                yield return $"{zone.Id}: a Proposition 65 warning is set off from other text: give it an element of its own, in a box ({Rules.SetOff.Cite})";
            }
            else if (!IsBoxed(zone, template, render))
            {
                yield return $"{zone.Id}: a Proposition 65 warning is enclosed in a box with nothing else in it: draw a box element, with an outline, around this one ({Rules.SetOff.Cite})";
            }
        }
    }

    /// <summary>
    /// The finding for a design that prints a product's ingredients and not the warnings its
    /// data has, of whatever kind; null when it prints them, or is no package's label. Larder's
    /// statements are not left off: a label without one is refused (<see cref="StatementPlace"/>).
    /// </summary>
    public static string? LeftOff(TemplateSpec template, Product product) =>
        product.OfLarder is null && product.Get(Field).Trim().Length > 0
        && template.Zones.Any(z => AllergenStatement.Prints(z, AllergenStatement.IngredientsField, product))
        && !template.Zones.Any(z => AllergenStatement.Prints(z, Field, product))
            ? $"this design prints the ingredients and not {{{Field}}}, which this product has"
            : null;

    /// <summary>Whether a text is a Proposition 65 warning, and not another, such as one about honey and infants.</summary>
    internal static bool IsWarning(string text) => About().IsMatch(text);

    private static string Hint(string words) =>
        words.Contains("P65Warnings", StringComparison.OrdinalIgnoreCase) && !FoodAddress().IsMatch(words)
            ? "; a food's points to www.P65Warnings.ca.gov/food"
            : OldShortForm().IsMatch(words) ? "; it names no chemical"
            : string.Empty;

    private static bool IsBold(ZoneSpec zone, FieldContext context, Match signal) =>
        BoldWeight().IsMatch(zone.Face?.Weight ?? string.Empty)
        || BoldRuns.Split(FieldFormatter.ExpandText(zone.Text!, context)).Bold
            .Any(run => run.Start <= signal.Index && signal.Index + signal.Length <= run.Start + run.Length);

    /// <summary>Whether an outline the design draws goes round this element and no other text, barcode or picture.</summary>
    internal static bool IsBoxed(ZoneSpec zone, TemplateSpec template, LabelRender render)
    {
        bool Prints(ZoneSpec z) => render.Zones.Any(o => o.ZoneId == z.Id && o.Status == ZoneStatus.Drawn);
        return template.Zones
            .Where(b => b.Type == ZoneType.Box && b.Stroke is not null && Prints(b) && Holds(b, zone))
            .Any(b => !template.Zones.Any(z => z != zone && z.Type != ZoneType.Box && Prints(z) && Holds(b, z)));
    }

    private static bool Holds(ZoneSpec box, ZoneSpec zone)
    {
        const double Slack = 0.001;
        return box.X.Inches <= zone.X.Inches + Slack
            && box.Y.Inches <= zone.Y.Inches + Slack
            && box.X.Inches + box.Width.Inches >= zone.X.Inches + zone.Width.Inches - Slack
            && box.Y.Inches + box.Height.Inches >= zone.Y.Inches + zone.Height.Inches - Slack;
    }

    /// <summary>
    /// A text of the regulation as a pattern. Words may follow it, since a warning may add how
    /// to avoid the exposure (27 CCR 25601(e)).
    /// </summary>
    private static Regex Pattern(string text)
    {
        const string Name = @"[^\[\]]{2,300}?";
        string pattern = Regex.Escape(Names().Replace(text, "\u0001").Replace("is [are]", "\u0002", StringComparison.Ordinal))
            .Replace(@"\ ", " ", StringComparison.Ordinal)
            .Replace("chemicals including \u0001", "(?:chemicals including )?\u0001", StringComparison.Ordinal)
            .Replace("The United States National", "The (?:United States|U\\.?S\\.?) National", StringComparison.Ordinal)
            .Replace("The United States Environmental Protection Agency", "The (?:United States|U\\.?S\\.?) (?:Environmental Protection Agency|EPA)", StringComparison.Ordinal)
            .Replace("\u0001", Name, StringComparison.Ordinal)
            .Replace("\u0002", "(?:is|are)", StringComparison.Ordinal);
        pattern = pattern.EndsWith(@"\.", StringComparison.Ordinal) ? pattern[..^2] + @"(?:\.|\s|$)" : pattern;
        return new Regex($"^{pattern}", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
    }

    private static string Or(IReadOnlyList<string> items) => $"{string.Join(", ", items.SkipLast(1).Select(i => $"\"{i}\""))} or \"{items[^1]}\"";

    [GeneratedRegex(@"P65Warnings|State\s+of\s+California\s+to\s+cause|\bProp(?:osition|\.)?\s*65\b|\bCA(?:LIFORNIA)?\s+WARNING\b|Consuming\s+this\s+product\s+can\s+expose\s+you", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex About();

    [GeneratedRegex(@"\b(?:(?:CA|CALIFORNIA)\s+)?WARNING:", RegexOptions.CultureInvariant)]
    private static partial Regex Signal();

    [GeneratedRegex(@"www\.P65Warnings\.ca\.gov/(?:food|acrylamide)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FoodAddress();

    [GeneratedRegex(@"^(?:Cancer|Reproductive Harm|Cancer and Reproductive Harm)\s*(?:-|\u2013|\u2014)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex OldShortForm();

    [GeneratedRegex(@"bold|black|heavy|^[6-9]\d\d$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BoldWeight();

    [GeneratedRegex(@"\[name of [^\]]*\]")]
    private static partial Regex Names();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
