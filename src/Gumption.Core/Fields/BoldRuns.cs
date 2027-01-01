using System.Text;
using Gumption.Typography;

namespace Gumption.Fields;

/// <summary>
/// Bold runs in a text zone's template (D21): <c>&lt;b&gt;</c> opens one and
/// <c>&lt;/b&gt;</c> closes it, on the same line, such as
/// <c>&lt;b&gt;WARNING:&lt;/b&gt; {warning}</c>. They print in the zone's
/// <see cref="Configuration.ZoneSpec.BoldFace"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Only the design's own text is read for them.</b> A field's value goes in as it is,
/// inside a run or outside one, so nothing from an item list, a facts source, item values
/// or a station's values can make text bold, or has to be written differently because a
/// label may bold it. A facts source keeps its statements as plain text, which anything
/// else that reads them can use as they are. Larder's file says beside a statement which of its
/// words the law has in bold, and those alone are added (<see cref="LarderLabel.Text"/>, D84).
/// </para>
/// <para>
/// Between expansion and drawing, a run is held as two characters from Unicode's private
/// use area, which no field's own value keeps (<see cref="FieldFormatter.ExpandText"/>).
/// </para>
/// </remarks>
public static class BoldRuns
{
    /// <summary>What opens a run in a template.</summary>
    public const string OpenTag = "<b>";

    /// <summary>What closes a run in a template.</summary>
    public const string CloseTag = "</b>";

    internal const char Open = '\uE000';
    internal const char Close = '\uE001';

    /// <summary>Whether <paramref name="template"/> has a bold run, or a tag of one.</summary>
    public static bool Uses(string? template) =>
        template is not null &&
        (template.Contains(OpenTag, StringComparison.OrdinalIgnoreCase) || template.Contains(CloseTag, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// What is wrong with <paramref name="template"/>'s bold runs, or null: a run left open
    /// or closed twice, a run inside another, or a run across a line. A run stays on one line
    /// so that a line left out for an empty field never leaves half of one.
    /// </summary>
    public static string? Problem(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        string[] lines = template.Replace("\r\n", "\n").Split('\n');
        for (int n = 0; n < lines.Length; n++)
        {
            string line = Mark(lines[n]);
            bool open = false;
            foreach (char c in line)
            {
                if (c == Open)
                {
                    if (open)
                    {
                        return $"line {n + 1} opens a bold run, {OpenTag}, inside another; close the first with {CloseTag}";
                    }

                    open = true;
                }
                else if (c == Close)
                {
                    if (!open)
                    {
                        return $"line {n + 1} closes a bold run, {CloseTag}, that it did not open with {OpenTag}";
                    }

                    open = false;
                }
            }

            if (open)
            {
                return $"line {n + 1} opens a bold run, {OpenTag}, and does not close it with {CloseTag}; a run ends on the line it starts";
            }
        }

        return null;
    }

    /// <summary>
    /// <paramref name="text"/> with the selection from <paramref name="start"/> put in a bold
    /// run, one run for each line it crosses, and the selection after: the runs, so that the
    /// same again takes them out. A selection with a tag in it loses its tags instead, so no
    /// run is ever put inside another. With nothing selected, an empty run goes in at the
    /// caret, and the caret inside it. For the Design screen's Bold button.
    /// </summary>
    public static (string Text, int Start, int Length) Wrap(string text, int start, int length)
    {
        ArgumentNullException.ThrowIfNull(text);
        start = Math.Clamp(start, 0, text.Length);
        length = Math.Clamp(length, 0, text.Length - start);
        if (length == 0)
        {
            return (text.Insert(start, OpenTag + CloseTag), start + OpenTag.Length, 0);
        }

        string selected = text.Substring(start, length);
        string changed;
        if (Uses(selected))
        {
            changed = Plain(selected);
        }
        else
        {
            // Lines keep their own breaks, \r\n as a text box gives them or \n as a file holds them.
            string[] parts = System.Text.RegularExpressions.Regex.Split(selected, "(\r\n|\n)");
            changed = string.Concat(parts.Select((part, i) => i % 2 == 1 || part.Length == 0 ? part : OpenTag + part + CloseTag));
        }

        return (text[..start] + changed + text[(start + length)..], start, changed.Length);
    }

    /// <summary><paramref name="template"/> as it reads without its tags, for a list or a screen reader.</summary>
    public static string Plain(string template) => Strip(Mark(template));

    /// <summary>
    /// Splits expanded text into what prints and where its runs are. A run left open runs
    /// to the end, though the configuration refuses one (<see cref="Problem"/>).
    /// </summary>
    public static (string Text, IReadOnlyList<TextSpan> Bold) Split(string expanded)
    {
        ArgumentNullException.ThrowIfNull(expanded);
        var text = new StringBuilder(expanded.Length);
        var spans = new List<TextSpan>();
        int start = -1;
        foreach (char c in expanded)
        {
            if (c == Open)
            {
                start = start < 0 ? text.Length : start;
            }
            else if (c == Close)
            {
                Add(start, text.Length);
                start = -1;
            }
            else
            {
                text.Append(c);
            }
        }

        Add(start, text.Length);
        return (text.ToString(), spans);

        void Add(int from, int to)
        {
            if (from >= 0 && to > from)
            {
                spans.Add(new TextSpan(from, to - from));
            }
        }
    }

    /// <summary>The template with its tags as the characters that hold a run.</summary>
    internal static string Mark(string template) =>
        template
            .Replace(OpenTag, Open.ToString(), StringComparison.OrdinalIgnoreCase)
            .Replace(CloseTag, Close.ToString(), StringComparison.OrdinalIgnoreCase);

    /// <summary><paramref name="value"/> without the characters that hold a run, so a value never makes one.</summary>
    internal static string Strip(string value) =>
        value.IndexOfAny([Open, Close]) < 0 ? value : value.Replace(Open.ToString(), string.Empty).Replace(Close.ToString(), string.Empty);

    /// <summary>A run with nothing in it, as an empty field leaves, taken out before lines are trimmed.</summary>
    internal static string DropEmpty(string line) => line.Replace($"{Open}{Close}", string.Empty, StringComparison.Ordinal);
}
