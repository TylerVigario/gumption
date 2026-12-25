using Gumption.Configuration;

namespace Gumption.Fields;

/// <summary>Something a design asks staff for as the label is printed, such as a lot code (D26).</summary>
/// <param name="Label">What is asked, as the design words it, and what staff see: "Lot code".</param>
/// <param name="Required">Whether the label is refused until it is answered.</param>
public sealed record CounterQuestion(string Label, bool Required);

/// <summary>
/// <c>{ask:Lot code}</c> prints what staff enter for "Lot code" at the counter, and
/// <c>{ask:Lot code (optional)}</c> may be left empty, as any field with no value is. The
/// same question in several elements is asked once, and is required if any of them says so.
/// </summary>
public static class CounterQuestions
{
    public const string Field = "ask";

    private const string Optional = "(optional)";

    public static bool IsAsk(string name) => name.Equals(Field, StringComparison.OrdinalIgnoreCase);

    /// <summary>The question a placeholder's format asks, or null when it asks nothing.</summary>
    public static CounterQuestion? Parse(string? format)
    {
        string label = (format ?? string.Empty).Trim();
        bool optional = label.EndsWith(Optional, StringComparison.OrdinalIgnoreCase);
        if (optional)
        {
            label = label[..^Optional.Length].TrimEnd();
        }

        return label.Length == 0 ? null : new CounterQuestion(label, !optional);
    }

    /// <summary>The questions <paramref name="text"/> asks, in order, one that repeats included.</summary>
    public static IEnumerable<CounterQuestion> In(string? text) =>
        FieldFormatter.Placeholders(text ?? string.Empty).Where(p => IsAsk(p.Name)).Select(p => Parse(p.Format)).OfType<CounterQuestion>();

    /// <summary>
    /// What <paramref name="template"/> asks, each question once. Given a label's
    /// <paramref name="context"/>, not what is asked only by an element that label leaves out.
    /// </summary>
    public static IReadOnlyList<CounterQuestion> For(TemplateSpec template, FieldContext? context = null) =>
    [
        .. template.Zones
            .Where(z => context is null || Prints(z, context))
            .SelectMany(z => In(z.When).Concat(In(z.Text)))
            .GroupBy(q => q.Label, StringComparer.OrdinalIgnoreCase)
            .Select(g => new CounterQuestion(g.First().Label, g.Any(q => q.Required))),
    ];

    /// <summary>Each question as its own answer, to show and test a design where no one is asked.</summary>
    public static IReadOnlyDictionary<string, string> StandIns(TemplateSpec template) =>
        For(template).ToDictionary(q => q.Label, q => q.Label, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// What a placeholder prints: its answer; or nothing where no one has been asked, as in
    /// the preflight, or it is optional.
    /// </summary>
    internal static string Answer(string? format, FieldContext context)
    {
        if (Parse(format) is not { } question || context.Answers is not { } answers)
        {
            return string.Empty;
        }

        string answer = answers.GetValueOrDefault(question.Label, string.Empty).Trim();
        return answer.Length == 0 && question.Required
            ? throw new FieldFormatException($"{question.Label} is not entered")
            : answer;
    }

    private static bool Prints(ZoneSpec zone, FieldContext context)
    {
        try
        {
            return In(zone.When).Any() || FieldFormatter.IsTruthy(zone.When, context with { Answers = null });
        }
        catch (FieldFormatException)
        {
            return true; // The element is refused, and says why.
        }
    }
}
