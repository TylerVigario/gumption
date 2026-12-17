using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gumption.Typography;

/// <summary>
/// The measured letter as the label's renderer draws it, counted in printer dots: the
/// check that the legal floor, computed from the face's outline, holds in the dots sent.
/// </summary>
/// <remarks>
/// <para>
/// The floor is the size at which the outline's lowercase o is 1/16 in tall, rounded up to
/// whole printer dots (<see cref="ComplianceRule.LetterHeightAtResolution"/>). Drawn from the
/// outline alone, an o exactly n dots tall covers n rows of dots wherever it falls. But WPF
/// runs a font's hinting, its instructions for small sizes, even as Gumption draws, and many
/// hinted faces flatten the o's overshoot, the curve that rises above and dips below the
/// flat letters, onto the flat letters' height at small sizes. The o is then drawn a row
/// shorter than its outline.
/// </para>
/// <para>
/// Measured on 2026-12-16, at the floor and up to 4% above it, at sub-dot positions, as the
/// renderer draws: the o was a row short in Arial at 300 dpi, and in Arial Narrow, Times New
/// Roman, Segoe UI, Calibri, Tahoma and Georgia at 300 and 305 dpi, the first two at 203 too
/// (Windows 11's fonts). 18 rows at 300 dpi is 0.060 in. Never at 600 dpi, never in capitals,
/// and never in Gumption's own unhinted Noto Sans, Franklin Gothic, Verdana or Arial Bold. The
/// shortfall was the same at every position, as hinting fits the letter to the grid; once a
/// size drew enough rows, every larger size to half as large again did too; and the most any
/// face needed was 3.4% above the floor (Georgia).
/// </para>
/// <para>
/// So the floor is raised, a fifth of a percent at a time, until the letter is drawn at
/// least the rows the floor needs at every position tried. The raise depends on the font
/// file, weight, width, letter case, rows and resolution alone, and is kept for the run.
/// </para>
/// </remarks>
public static class DrawnLetter
{
    /// <summary>The step the floor is raised by, as a fraction of it.</summary>
    private const double Step = 0.002;

    /// <summary>How far the floor may be raised: far beyond the 3.4% any face was seen to need.</summary>
    private const int MostSteps = 250;

    private static readonly ConcurrentDictionary<(string Font, int Weight, int Stretch, LetterCase Case, int Rows, int Dpi), double> Raises = new();

    /// <summary>The letter that governs <paramref name="letterCase"/>: the lowercase o, or a flat capital, H, for text in capitals.</summary>
    public static char For(LetterCase letterCase) => letterCase == LetterCase.Mixed ? FaceMetrics.MeasuredLetter : 'H';

    /// <summary>
    /// How much <paramref name="floor"/> must be multiplied by for <paramref name="metrics"/>'
    /// letter to be drawn at least <paramref name="rows"/> dots tall at <paramref name="dpi"/>,
    /// wherever on the label it falls: 1 when the floor already does.
    /// </summary>
    public static double Raise(FaceMetrics metrics, LetterCase letterCase, Points floor, int rows, int dpi)
    {
        ArgumentNullException.ThrowIfNull(metrics);
        Typeface typeface = metrics.Face.Typeface;
        char letter = For(letterCase);
        if (!typeface.TryGetGlyphTypeface(out GlyphTypeface? gt) || gt is null || !gt.CharacterToGlyphMap.ContainsKey(letter))
        {
            return 1.0;
        }

        var key = (metrics.FontPath, metrics.Face.Weight.ToOpenTypeWeight(), metrics.Face.Stretch.ToOpenTypeStretch(), letterCase, rows, dpi);
        return Raises.GetOrAdd(key, _ =>
        {
            for (int k = 0; k < MostSteps; k++)
            {
                double factor = 1 + (k * Step);
                if (CoversEverywhere(typeface, letter, new Points(floor.Value * factor), rows, dpi))
                {
                    return factor;
                }
            }

            return 1 + (MostSteps * Step);
        });
    }

    /// <summary>
    /// The rows of printer dots <paramref name="letter"/> covers, drawn alone at
    /// <paramref name="size"/> and <paramref name="dpi"/> as the label's renderer draws text
    /// (Ideal formatting, aliased, one pixel a dot, black under half-grey), its origin
    /// <paramref name="dx"/> and <paramref name="dy"/> dots off the grid.
    /// </summary>
    public static int Rows(Typeface typeface, char letter, Points size, int dpi, double dx = 0, double dy = 0)
    {
        ArgumentNullException.ThrowIfNull(typeface);
        double dot = 96.0 / dpi;
        double em = size.ToDiu().Value;
        var text = new FormattedText(letter.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, em, Brushes.Black, 1.0);

        var visual = new DrawingVisual();
        TextOptions.SetTextFormattingMode(visual, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Aliased);
        double side = (em * 2) + (8 * dot);
        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, side, side));
            dc.DrawText(text, new Point((4 + dx) * dot, (4 + dy) * dot));
        }

        int pixels = (int)Math.Ceiling(side / dot);
        var target = new RenderTargetBitmap(pixels, pixels, dpi, dpi, PixelFormats.Pbgra32);
        target.Render(visual);
        byte[] bgra = new byte[pixels * pixels * 4];
        target.CopyPixels(bgra, pixels * 4, 0);

        int top = -1, bottom = -1;
        for (int y = 0; y < pixels; y++)
        {
            for (int x = 0; x < pixels; x++)
            {
                int p = ((y * pixels) + x) * 4;

                // As the label's black and white is made: luminance over white, black under half.
                int lum = ((bgra[p + 2] * 299) + (bgra[p + 1] * 587) + (bgra[p] * 114)) / 1000;
                if (lum + (255 - bgra[p + 3]) < 128)
                {
                    top = top < 0 ? y : top;
                    bottom = y;
                    break;
                }
            }
        }

        return top < 0 ? 0 : bottom - top + 1;
    }

    /// <summary>Whether the letter covers <paramref name="rows"/> at each of 16 positions: eight steps down a dot, at two across it.</summary>
    private static bool CoversEverywhere(Typeface typeface, char letter, Points size, int rows, int dpi)
    {
        for (int y = 0; y < 8; y++)
        {
            for (int x = 0; x < 2; x++)
            {
                if (Rows(typeface, letter, size, dpi, x / 2.0, y / 8.0) < rows)
                {
                    return false;
                }
            }
        }

        return true;
    }
}
