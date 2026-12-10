using System.Text;
using System.Text.RegularExpressions;

namespace Gumption.Station.Services;

/// <summary>
/// What Gumption says about its licence, as the AGPL asks a program with a screen to say
/// it (its "Appropriate Legal Notices"): a copyright notice, that there is no warranty,
/// that it may be shared under the licence, and the licence itself to read. Settings
/// shows them as its About section. The texts are the files that ship beside Gumption.exe.
/// </summary>
public static partial class LegalNotices
{
    /// <summary>
    /// How near the widest line of its paragraph a line's next word would have come for
    /// the break to count as the wrapping's. The AGPL's text, wrapped at about 72
    /// characters, has lines up to 9 longer; measured on it and on the notices.
    /// </summary>
    public const int Slack = 9;

    /// <summary>
    /// How wide a paragraph's widest line must be for the paragraph to have been wrapped by
    /// hand, which is done at 70 to 80 characters. Narrower, such as a title over a version
    /// line or a list of short items, its lines are as they were written.
    /// </summary>
    public const int WrappedWidth = 60;

    /// <summary>Gumption's licence, the AGPL, beside Gumption.exe.</summary>
    public const string LicenceFile = "LICENSE.txt";

    /// <summary>The notices of the parts Gumption is built on, beside Gumption.exe.</summary>
    public const string NoticesFile = "THIRD-PARTY-NOTICES.txt";

    /// <summary>Where the licence can be read when its file is not beside Gumption.exe.</summary>
    public const string LicenceOnline = "https://www.gnu.org/licenses/agpl-3.0.html";

    /// <summary>That Gumption is free software, under which licence, and with no warranty.</summary>
    public const string Statement =
        "Gumption is free software: you may share it and change it under the terms of the GNU Affero General Public " +
        "License, version 3 or (at your option) any later version. It comes with no warranty, to the extent the law " +
        "allows; the licence says so in full.";

    /// <summary>What <paramref name="file"/>, one of the two above, is, as a screen reader names it.</summary>
    public static string Title(string file) => file == NoticesFile
        ? "The notices of the parts Gumption is built on"
        : "Gumption's licence, the GNU Affero General Public License";

    /// <summary>
    /// A file beside Gumption.exe, in <paramref name="folder"/>, as text; or, when it is not
    /// there to read, which file is missing and where the licence can be read instead.
    /// </summary>
    public static string Read(string folder, string file)
    {
        try
        {
            return File.ReadAllText(Path.Combine(folder, file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return $"{file} could not be read from {folder}, where it ships beside Gumption.exe ({e.Message}). " +
                $"Gumption's licence, the GNU Affero General Public License, version 3, can be read at {LicenceOnline}.";
        }
    }

    /// <summary>
    /// <paramref name="text"/> as the screen shows it: its layout for a page of fixed width
    /// taken out, so it wraps to whatever width shows it. Not a word changes.
    /// <list type="bullet">
    /// <item>The line breaks of its wrapping by hand go. A line joins the one before it when
    /// both have words, neither is a labelled line (an indented <c>Label: </c>, as in the
    /// notices' <c>  Packages:  Serilog</c>), their paragraph is one wrapped by hand
    /// (<see cref="WrappedWidth"/>), and its first word would have come within
    /// <see cref="Slack"/> characters of the widest line of the paragraph: the word would
    /// not have fitted, so the break was the wrapping's.</item>
    /// <item>A line indented under a labelled line, continuing its value, joins it.</item>
    /// <item>Every line starts at the left: the spaces that indent or centre a line are for
    /// one width of page, and centre nothing at another. The spaces that line a label's
    /// value up with the others', which only a fixed-width font lines up, become one.</item>
    /// </list>
    /// Blank lines, labelled lines and paragraphs never wrapped keep their own lines.
    /// </summary>
    public static string Flow(string text)
    {
        string[] lines = text.ReplaceLineEndings("\n").Split('\n');

        // The widest line of each paragraph, the lines between blank ones.
        int[] widest = new int[lines.Length];
        for (int start = 0, i = 0; i <= lines.Length; i++)
        {
            if (i == lines.Length || string.IsNullOrWhiteSpace(lines[i]))
            {
                int width = 0;
                for (int j = start; j < i; j++)
                {
                    width = Math.Max(width, lines[j].TrimEnd().Length);
                }

                Array.Fill(widest, width, start, i - start);
                start = i + 1;
            }
        }

        var flowed = new StringBuilder(text.Length);
        int label = -1; // the indent of the labelled line the line being written started with, if it did
        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i].TrimEnd();
            string before = i > 0 ? lines[i - 1].TrimEnd() : string.Empty;
            bool words = !string.IsNullOrWhiteSpace(line) && !string.IsNullOrWhiteSpace(before);
            bool labelled = Labelled().IsMatch(line);
            bool continues = words && !labelled && label >= 0 && Indent(line) > label;
            bool wrapped = words && !labelled && !Labelled().IsMatch(before)
                && widest[i] >= WrappedWidth
                && before.Length + 1 + FirstWord(line).Length > widest[i] - Slack;
            if (continues || wrapped)
            {
                flowed.Append(' ').Append(line.TrimStart());
                continue;
            }

            label = labelled ? Indent(line) : -1;
            flowed.Append(i > 0 ? Environment.NewLine : string.Empty)
                .Append(labelled ? LabelPadding().Replace(line.TrimStart(), "$1 ", 1) : line.TrimStart());
        }

        return flowed.ToString();
    }

    private static int Indent(string line) => line.Length - line.TrimStart().Length;

    private static string FirstWord(string line)
    {
        string words = line.TrimStart();
        int end = words.IndexOfAny([' ', '\t']);
        return end < 0 ? words : words[..end];
    }

    [GeneratedRegex(@"^\s+[A-Z][A-Za-z]*: ")]
    private static partial Regex Labelled();

    [GeneratedRegex(@"^([A-Z][A-Za-z]*:)\s+")]
    private static partial Regex LabelPadding();
}
