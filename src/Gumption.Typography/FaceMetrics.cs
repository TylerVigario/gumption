using System.Windows.Media;

namespace Gumption.Typography;

/// <summary>
/// The glyph measurements that 21 CFR 101.2(c) actually turns on, read from the font
/// file rather than inferred from point size.
/// </summary>
/// <remarks>
/// All values are em fractions, so they are independent of point size. "Ink" means the
/// advance minus the side bearings -- the extent of the drawn glyph, not the space it
/// occupies.
/// </remarks>
public sealed class FaceMetrics
{
    private FaceMetrics(FaceSpec face, GlyphTypeface gt)
    {
        Face = face;
        FontPath = gt.FontUri.LocalPath;
        FontFile = System.IO.Path.GetFileName(gt.FontUri.LocalPath).ToLowerInvariant();
        FontVersion = FaceIdentity.Version(gt);
        XHeight = gt.XHeight;
        CapsHeight = gt.CapsHeight;

        ushort o = gt.CharacterToGlyphMap[MeasuredLetter];
        OAdvanceWidth = gt.AdvanceWidths[o];
        OInkWidth = gt.AdvanceWidths[o] - gt.LeftSideBearings[o] - gt.RightSideBearings[o];
        OInkHeight = gt.AdvanceHeights[o] - gt.TopSideBearings[o] - gt.BottomSideBearings[o];
    }

    public FaceSpec Face { get; }

    /// <summary>The file WPF resolved to, lower-cased. Recorded so what printed can be traced.</summary>
    public string FontFile { get; }

    /// <summary>The resolved file's full path.</summary>
    public string FontPath { get; }

    /// <summary>The face's version as the font states it, e.g. "Version 7.07", or null.</summary>
    public string? FontVersion { get; }

    public double XHeight { get; }

    public double CapsHeight { get; }

    public double OAdvanceWidth { get; }

    public double OInkWidth { get; }

    public double OInkHeight { get; }

    /// <summary>
    /// The lowercase "o" inked height divided by its inked width. FDA's Food Labeling
    /// Guide caps this at 3.0: "The letters must not be more than three times as high
    /// as they are wide."
    /// </summary>
    public double HeightToWidthRatio => OInkHeight / OInkWidth;

    /// <summary>
    /// The letter every measurement here is of. 21 CFR 101.2(c) sets type size by the
    /// lowercase "o", so a face without one, such as an icon font, cannot be measured.
    /// </summary>
    public const char MeasuredLetter = 'o';

    public static FaceMetrics Read(FaceSpec face)
    {
        if (!face.Typeface.TryGetGlyphTypeface(out GlyphTypeface? gt) || gt is null)
        {
            throw new InvalidOperationException(
                $"'{face.Label}' has no glyph typeface on this machine -- the font is not installed. " +
                "Measuring it would require the font file, not a fallback.");
        }

        if (!gt.CharacterToGlyphMap.ContainsKey(MeasuredLetter))
        {
            throw new InvalidOperationException(Unmeasurable(face));
        }

        return new FaceMetrics(face, gt);
    }

    public static bool TryRead(FaceSpec face, out FaceMetrics? metrics) => TryRead(face, out metrics, out _);

    /// <summary>
    /// Measure <paramref name="face"/>. False when it is not installed, and false with
    /// <paramref name="unmeasurable"/> saying why when it is installed but has no
    /// <see cref="MeasuredLetter"/>.
    /// </summary>
    public static bool TryRead(FaceSpec face, out FaceMetrics? metrics, out string? unmeasurable)
    {
        metrics = null;
        unmeasurable = null;
        if (!face.Typeface.TryGetGlyphTypeface(out GlyphTypeface? gt) || gt is null)
        {
            return false;
        }

        if (!gt.CharacterToGlyphMap.ContainsKey(MeasuredLetter))
        {
            unmeasurable = Unmeasurable(face);
            return false;
        }

        metrics = new FaceMetrics(face, gt);
        return true;
    }

    private static string Unmeasurable(FaceSpec face) =>
        $"'{face.Label}' has no lowercase {MeasuredLetter}, the letter type size is measured by, so text in it cannot be measured";
}
