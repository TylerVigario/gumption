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
        FontFile = System.IO.Path.GetFileName(gt.FontUri.LocalPath).ToLowerInvariant();
        XHeight = gt.XHeight;
        CapsHeight = gt.CapsHeight;

        ushort o = gt.CharacterToGlyphMap['o'];
        OAdvanceWidth = gt.AdvanceWidths[o];
        OInkWidth = gt.AdvanceWidths[o] - gt.LeftSideBearings[o] - gt.RightSideBearings[o];
        OInkHeight = gt.AdvanceHeights[o] - gt.TopSideBearings[o] - gt.BottomSideBearings[o];
    }

    public FaceSpec Face { get; }

    /// <summary>The file WPF resolved to. Recorded so a wrong resolution is visible.</summary>
    public string FontFile { get; }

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

    public static FaceMetrics Read(FaceSpec face)
    {
        if (!face.Typeface.TryGetGlyphTypeface(out GlyphTypeface? gt) || gt is null)
        {
            throw new InvalidOperationException(
                $"'{face.Label}' has no glyph typeface on this machine -- the font is not installed. " +
                "Measuring it would require the font file, not a fallback.");
        }

        return new FaceMetrics(face, gt);
    }

    public static bool TryRead(FaceSpec face, out FaceMetrics? metrics)
    {
        if (face.Typeface.TryGetGlyphTypeface(out GlyphTypeface? gt) && gt is not null)
        {
            metrics = new FaceMetrics(face, gt);
            return true;
        }

        metrics = null;
        return false;
    }
}
