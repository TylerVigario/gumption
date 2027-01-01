using Gumption.Configuration;
using Gumption.Data;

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
    private const string Between = "; ";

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
    /// <paramref name="context"/>, not what is asked only by an element that label leaves out,
    /// and first which recipe is in hand, where it may be either (D84), and the weight, for a
    /// product weighed as it is packed (D30). Last, where the design numbers its labels, which
    /// of them to print (D41).
    /// </summary>
    public static IReadOnlyList<CounterQuestion> For(TemplateSpec template, FieldContext? context = null)
    {
        FieldContext? label = context is null ? null : context with { Product = LarderLabel.For(context.Product, template, context.PackDate, context.Answers) };
        return
        [
            .. (context is not null && RecipeQuestion.Choices(context.Product, template, context.PackDate).Count > 0 ? new[] { RecipeQuestion.Question } : [])
                .Concat(label is not null && WeighedPackage.Asks(label) ? [WeighedPackage.Question] : [])
                .Concat(template.Zones
                    .Where(z => label is null || Prints(z, label))
                    .SelectMany(z => In(z.When).Concat(In(z.Text))))
                .Concat(LabelNumbers.Print(template) ? [LabelNumbers.Question] : [])
                .GroupBy(q => q.Label, StringComparer.OrdinalIgnoreCase)
                .Select(g => new CounterQuestion(g.First().Label, g.Any(q => q.Required))),
        ];
    }

    /// <summary>
    /// Each question as its own answer, to show and test a design with <paramref name="product"/>
    /// where no one is asked; and the newest recipe that may print, of a food that staff may have two of.
    /// </summary>
    public static IReadOnlyDictionary<string, string> StandIns(TemplateSpec template, Product product, DateTime packDate)
    {
        Dictionary<string, string> answers = For(template).Concat(WeighedPackage.Is(product) ? [WeighedPackage.Question] : [])
            .DistinctBy(q => q.Label, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(q => q.Label, q => q.Label, StringComparer.OrdinalIgnoreCase);
        if (RecipeQuestion.ToShow(product, template, packDate) is { } recipe)
        {
            answers[RecipeQuestion.Question.Label] = recipe;
        }

        return answers;
    }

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
            ? throw new FieldFormatException(NotEntered(question))
            : answer;
    }

    /// <summary>
    /// What is left to enter, or not yet as the label takes it, of <paramref name="questions"/>:
    /// each in the very words an element that prints it is refused with. An element refused for
    /// one of these is waiting for staff, and nothing is wrong with the product (D63).
    /// </summary>
    /// <param name="count">How many labels are asked for, for a design that numbers them.</param>
    public static IReadOnlyList<string> Waiting(IEnumerable<CounterQuestion> questions, IReadOnlyDictionary<string, string> answers, int count)
    {
        var waiting = new List<string>();
        foreach (CounterQuestion question in questions)
        {
            string? problem = null;
            if (question == WeighedPackage.Question)
            {
                WeighedPackage.Pounds(answers, out problem);
            }
            else if (question == LabelNumbers.Question)
            {
                LabelNumbers.Chosen(answers, count, out problem);
            }
            else if (question.Required && answers.GetValueOrDefault(question.Label, string.Empty).Trim().Length == 0)
            {
                problem = NotEntered(question);
            }

            if (problem is not null)
            {
                waiting.Add(problem);
            }
        }

        return waiting;
    }

    internal static string NotEntered(CounterQuestion question) => $"{question.Label} is not {(question == RecipeQuestion.Question ? "chosen" : "entered")}";

    /// <summary>What was entered, on one line, as the print log keeps it: <c>Lot code: A17; Shift: 2</c>.</summary>
    public static string Written(IReadOnlyDictionary<string, string>? answers) =>
        string.Join(Between, (answers ?? new Dictionary<string, string>()).Where(a => a.Value.Length > 0).Select(a => $"{a.Key}: {a.Value}"));

    /// <summary>
    /// The answers in a line <see cref="Written"/> made, to those of <paramref name="questions"/>
    /// it holds. An answer runs to the next question asked, so it may hold any mark itself.
    /// </summary>
    public static IReadOnlyDictionary<string, string> Read(string written, IEnumerable<CounterQuestion> questions)
    {
        var found = new List<(int At, int Answer, string Label)>();
        foreach (CounterQuestion question in questions)
        {
            string start = $"{question.Label}: ";
            int at = written.StartsWith(start, StringComparison.OrdinalIgnoreCase)
                ? 0
                : written.IndexOf(Between + start, StringComparison.OrdinalIgnoreCase) is >= 0 and int i ? i + Between.Length : -1;
            if (at >= 0)
            {
                found.Add((at, at + start.Length, question.Label));
            }
        }

        found.Sort();
        var answers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < found.Count; i++)
        {
            int end = i + 1 < found.Count ? found[i + 1].At - Between.Length : written.Length;
            if (end >= found[i].Answer)
            {
                answers[found[i].Label] = written[found[i].Answer..end];
            }
        }

        return answers;
    }

    internal static bool Prints(ZoneSpec zone, FieldContext context)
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
