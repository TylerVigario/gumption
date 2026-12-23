using System.Text;
using System.Windows.Media;

namespace Gumption.Typography;

/// <summary>A run of characters in a text: where it starts and how long it is.</summary>
public readonly record struct TextSpan(int Start, int Length);

/// <summary>
/// The runs of a text set in a second face, such as a bold signal word in a warning, and
/// that face. Measured and drawn by the same <see cref="ApplyTo"/>, so a size measured to
/// fit is the size drawn.
/// </summary>
/// <param name="Face">The face the runs are set in.</param>
/// <param name="Spans">The runs, in order, none overlapping and none empty.</param>
public sealed record Emphasis(FaceSpec Face, IReadOnlyList<TextSpan> Spans)
{
    /// <summary>Sets the runs of <paramref name="text"/> in <see cref="Face"/>.</summary>
    public void ApplyTo(FormattedText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        foreach (TextSpan span in Spans)
        {
            text.SetFontTypeface(Face.Typeface, span.Start, span.Length);
        }
    }

    /// <summary>The characters of <paramref name="text"/> in the runs, joined.</summary>
    public string Inside(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sb = new StringBuilder();
        foreach (TextSpan span in Spans)
        {
            sb.Append(text, span.Start, span.Length);
        }

        return sb.ToString();
    }

    /// <summary>The characters of <paramref name="text"/> outside the runs, joined.</summary>
    public string Outside(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sb = new StringBuilder();
        int at = 0;
        foreach (TextSpan span in Spans)
        {
            sb.Append(text, at, span.Start - at);
            at = span.Start + span.Length;
        }

        return sb.Append(text, at, text.Length - at).ToString();
    }
}
