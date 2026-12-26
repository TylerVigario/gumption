using System.Globalization;
using System.Text.RegularExpressions;
using Gumption.Configuration;

namespace Gumption.Fields;

/// <summary>Which label of a set one is: the 3 and the 12 of "Box 3 of 12".</summary>
public readonly record struct LabelNumber(int Number, int Count);

/// <summary>
/// <c>{labelNumber}</c> and <c>{labelCount}</c> number the labels of one print, as "Box 3 of
/// 12" (D41). The numbers start at 1 with every print, so nothing is remembered between
/// them and none is a serial number.
/// </summary>
/// <remarks>
/// Staff may say which of the set to print, so that a label that was lost or spoiled comes
/// back as the one it was, 7 of 12, and never as 1 of 1.
/// </remarks>
public static partial class LabelNumbers
{
    public const string NumberField = "labelNumber";
    public const string CountField = "labelCount";

    /// <summary>What is shown where nothing says how many print, as on the Design screen: the most a station prints at once, so what fits it fits any.</summary>
    public static LabelNumber Longest { get; } = new(999, 999);

    /// <summary>What staff may enter, after anything the design asks: 7, or 7-12. Empty is all of them.</summary>
    public static CounterQuestion Question { get; } = new("Label numbers", Required: false);

    public static bool Is(string name) =>
        name.Equals(NumberField, StringComparison.OrdinalIgnoreCase) || name.Equals(CountField, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="template"/> numbers its labels, each of which is then a picture of its own.</summary>
    public static bool Print(TemplateSpec template) =>
        template.Zones.Any(z => In(z.When) || In(z.Text)) || template.WeightFormats.Values.Any(In);

    private static bool In(string? text) => FieldFormatter.Placeholders(text ?? string.Empty).Any(p => Is(p.Name));

    /// <summary>The labels to print of a set of <paramref name="count"/>, or none and why.</summary>
    public static IReadOnlyList<LabelNumber> Chosen(IReadOnlyDictionary<string, string>? answers, int count, out string? problem)
    {
        string typed = answers?.GetValueOrDefault(Question.Label, string.Empty).Trim() ?? string.Empty;
        Match range = Range().Match(typed);
        (int first, int last) = typed.Length == 0 ? (1, count)
            : range.Success ? (Number(range.Groups[1]), Number(range.Groups[range.Groups[2].Success ? 2 : 1]))
            : (0, 0);
        problem = first >= 1 && last >= first && last <= count ? null
            : range.Success && first >= 1 && last >= first ? $"{Question.Label}: there is no {last} of {count}. The quantity is how many are in the whole set"
            : $"{Question.Label}: say which to print, such as 7 or 7-12, or leave it empty for all {count}";
        return problem is null ? [.. Enumerable.Range(first, last - first + 1).Select(n => new LabelNumber(n, count))] : [];
    }

    /// <summary>How the print log keeps which printed: <c>7 of 12</c>, or <c>1-12 of 12</c>.</summary>
    public static string Written(IReadOnlyList<LabelNumber> printed) =>
        string.Create(CultureInfo.InvariantCulture, $"{printed[0].Number}{(printed.Count > 1 ? $"-{printed[^1].Number}" : string.Empty)} of {printed[0].Count}");

    /// <summary>The labels <see cref="Written"/> kept, or null for anything else.</summary>
    public static (int First, int Last, int Count)? Read(string written) =>
        Kept().Match(written.Trim()) is { Success: true } kept
            ? (Number(kept.Groups[1]), Number(kept.Groups[kept.Groups[2].Success ? 2 : 1]), Number(kept.Groups[3]))
            : null;

    /// <summary>What a placeholder prints; refused, saying why, while what staff entered names no label of the set.</summary>
    internal static decimal Value(string name, FieldContext context)
    {
        LabelNumber label = context.Number ?? Longest;
        if (context.Number is not null)
        {
            Chosen(context.Answers, label.Count, out string? problem);
            if (problem is not null)
            {
                throw new FieldFormatException(problem);
            }
        }

        return name.Equals(NumberField, StringComparison.OrdinalIgnoreCase) ? label.Number : label.Count;
    }

    private static int Number(Group digits) => int.Parse(digits.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^([0-9]{1,4})(?:\s*-\s*([0-9]{1,4}))?$")]
    private static partial Regex Range();

    [GeneratedRegex(@"^([0-9]{1,4})(?:-([0-9]{1,4}))? of ([0-9]{1,4})$")]
    private static partial Regex Kept();
}
