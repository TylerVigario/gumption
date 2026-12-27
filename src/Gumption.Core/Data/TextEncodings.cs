using System.Text;

namespace Gumption.Data;

/// <summary>
/// The encodings a text source may be read in: UTF-8, UTF-16, and the Windows and ISO
/// code pages .NET carries, such as <c>windows-1252</c>, which many registers export.
/// </summary>
public static class TextEncodings
{
    /// <summary>What a source is read in when its <c>encoding</c> is not set.</summary>
    public const string Default = "utf-8";

    /// <summary>
    /// The character a byte that is not text in its encoding becomes, and a workbook's cell
    /// whose value cannot be told (<see cref="ExcelWorkbook"/>). No label prints it:
    /// the element holding it is refused (<see cref="Rendering.LabelRenderer"/>).
    /// </summary>
    public const char Unreadable = '�';

    /// <summary>The encoding called <paramref name="name"/>, or null when this computer knows none by that name.</summary>
    public static Encoding? Find(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return null;
        }

        // The code pages come from their provider, asked directly rather than registered,
        // so reading a file changes nothing for the rest of the process.
        try
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(name.Trim()) ?? Encoding.GetEncoding(name.Trim());
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// The text in <paramref name="bytes"/>: in the encoding its byte-order mark names
    /// when it has one, else in <paramref name="encoding"/>. A byte that is not text in
    /// it becomes <see cref="Unreadable"/>, and <paramref name="problem"/> says on which
    /// lines, and what to set.
    /// </summary>
    public static string Decode(byte[] bytes, Encoding encoding, string source, out string? problem)
    {
        problem = null;
        (Encoding chosen, int mark) = bytes switch
        {
            [0xEF, 0xBB, 0xBF, ..] => (Encoding.UTF8, 3),
            [0xFF, 0xFE, ..] => (Encoding.Unicode, 2),
            [0xFE, 0xFF, ..] => (Encoding.BigEndianUnicode, 2),
            _ => (encoding, 0),
        };

        var strict = (Encoding)chosen.Clone();
        strict.DecoderFallback = DecoderFallback.ExceptionFallback;
        try
        {
            return strict.GetString(bytes, mark, bytes.Length - mark);
        }
        catch (DecoderFallbackException)
        {
        }

        var lenient = (Encoding)chosen.Clone();
        lenient.DecoderFallback = new DecoderReplacementFallback(Unreadable.ToString());
        string text = lenient.GetString(bytes, mark, bytes.Length - mark);
        string[] lines = text.Split('\n');
        int[] unreadable = [.. Enumerable.Range(0, lines.Length).Where(i => lines[i].Contains(Unreadable)).Select(i => i + 1)];
        string which = unreadable.Length == 1 ? $"line {unreadable[0]} has" : $"{unreadable.Length} lines have, the first line {unreadable[0]},";
        problem = $"{source}: {which} bytes that are not {chosen.WebName} text; they read as {Unreadable}, and a label holding one is refused. If the file was saved in another encoding, set its \"encoding\" to that one, e.g. \"windows-1252\"";
        return text;
    }
}
