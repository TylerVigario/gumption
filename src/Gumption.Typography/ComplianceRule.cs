namespace Gumption.Typography;

/// <summary>How the 1/16" minimum is measured for a given run of text.</summary>
public enum LetterCase
{
    /// <summary>
    /// Text containing lowercase letters -- the ingredient list, the packer line's
    /// mixed-case half. Measured on the lowercase "o".
    /// </summary>
    Mixed,

    /// <summary>
    /// Text set entirely in capitals -- the MADE IN A FACILITY... line. Measured on
    /// the capitals, which is a lower bar because caps are taller than an "o".
    /// </summary>
    AllCaps,
}

/// <summary>
/// 21 CFR 101.2(c) as an executable rule.
/// </summary>
/// <remarks>
/// <para>
/// 101.2(c): information on the principal display panel or information panel may be
/// no less than 1/16 inch in height. Per 101.2(b) that covers the ingredient list
/// (101.4) and the packer's name and place of business (101.5). The only route below
/// it is an exemption FDA grants by regulation under 101.2(f).
/// </para>
/// <para>
/// 101.2(c) applies the legibility specifications of 101.7(h)(1) and (2), and those say
/// how it is measured. Letter heights are of capitals, but where lowercase letters are
/// used "it is the lower case letter 'o' or its equivalent that shall meet the minimum
/// standards" (101.7(h)(2)); and no letter may be more than three times as high as it
/// is wide (101.7(h)(1)). FDA's Food Labeling Guide restates both. Read against the
/// eCFR as of 2026-11-05.
/// </para>
/// <para>
/// <b>So the 1/16" is a glyph height, not a point size.</b> It has to be computed per
/// face from the font's own metrics. Deriving it from point size is how label software
/// ends up setting ingredient lists below the floor while appearing compliant.
/// </para>
/// <para>
/// There is no small-package relief here: 101.2(c)(2)'s 1/32" allowance applies only to
/// individual serving packets not intended for retail sale.
/// </para>
/// </remarks>
public static class ComplianceRule
{
    /// <summary>
    /// 1/16 inch, which is 4.5 pt exactly: 21 CFR 101.2(c), from the <c>us-fda</c> rule
    /// pack (<see cref="Rules.RulePack.UsFda"/>).
    /// </summary>
    public static readonly Points MinimumLetterHeight = Points.FromInches(Rules.RulePack.UsFda.TypeSize.MinimumLetterHeightInches.Value);

    /// <summary>
    /// The maximum height-to-width ratio, 21 CFR 101.7(h)(1), which 101.2(c) applies to
    /// all required label text. Aimed at narrow faces, and the reason "just condense it
    /// to fit" is not an escape from the height floor.
    /// </summary>
    public static readonly double MaximumHeightToWidthRatio = Rules.RulePack.UsFda.TypeSize.MaximumHeightToWidthRatio.Value;

    /// <summary>
    /// The smallest point size at which this face clears the 1/16" floor for the given
    /// letter case. Below this the label is non-compliant however good it looks.
    /// </summary>
    public static Points MinimumPointSize(FaceMetrics metrics, LetterCase letterCase) =>
        MinimumPointSize(metrics, letterCase, MinimumLetterHeight);

    /// <summary>
    /// The smallest point size at which this face's letters reach
    /// <paramref name="letterHeight"/> -- for text with a higher floor than 101.2(c)'s,
    /// such as the net quantity statement under 21 CFR 101.7(i), whose minimum grows with
    /// the area of the package's principal display panel: 1/8" over 5 square inches, up
    /// to 1/2" over 400.
    /// </summary>
    /// <remarks>
    /// <b>Never below 1/16".</b> A requested height under the general floor is raised
    /// to it rather than honoured: no configuration can make regulated text smaller
    /// than 101.2(c) allows.
    /// </remarks>
    public static Points MinimumPointSize(FaceMetrics metrics, LetterCase letterCase, Points letterHeight)
    {
        double emFraction = letterCase switch
        {
            LetterCase.Mixed => metrics.OInkHeight,
            LetterCase.AllCaps => metrics.CapsHeight,
            _ => throw new ArgumentOutOfRangeException(nameof(letterCase)),
        };

        double height = Math.Max(letterHeight.Value, MinimumLetterHeight.Value);
        return new Points(height / emFraction);
    }

    /// <summary>
    /// The letter height to enforce when printing at <paramref name="dpi"/>: the
    /// requested height rounded <b>up</b> to whole printer dots. At 305 dpi 1/16" is
    /// 19.06 dots, so a glyph sized exactly to the floor can rasterise to 19 dots and
    /// fall under it; rounding up to 20 removes that.
    /// </summary>
    public static Points LetterHeightAtResolution(Points letterHeight, int dpi)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(dpi, 1);
        double height = Math.Max(letterHeight.Value, MinimumLetterHeight.Value);
        double dots = Math.Ceiling((height / 72.0 * dpi) - 1e-9);
        return new Points(dots / dpi * 72.0);
    }

    /// <summary>
    /// The letter height to fit regulated text in <paramref name="metrics"/>' face to at
    /// <paramref name="dpi"/>: <see cref="LetterHeightAtResolution"/>, raised where the face's
    /// hinting draws its letter a row of dots short of that height, so that the letter in
    /// the dots sent is at least as tall as the floor (<see cref="DrawnLetter"/>).
    /// </summary>
    public static Points LetterHeightAsDrawn(FaceMetrics metrics, LetterCase letterCase, Points letterHeight, int dpi)
    {
        Points atDots = LetterHeightAtResolution(letterHeight, dpi);
        int rows = (int)Math.Round(atDots.Value / 72.0 * dpi);
        double raise = DrawnLetter.Raise(metrics, letterCase, MinimumPointSize(metrics, letterCase, atDots), rows, dpi);
        return new Points(atDots.Value * raise);
    }

    /// <summary>
    /// The letter case that governs <paramref name="text"/>: mixed if it contains any
    /// lowercase letter, all-caps otherwise. A property of the text, not a setting.
    /// </summary>
    public static LetterCase LetterCaseOf(string text) =>
        text.Any(char.IsLower) ? LetterCase.Mixed : LetterCase.AllCaps;

    /// <summary>
    /// The floor derived from the font's x-height metric instead of the "o" ink height.
    /// Recorded because it is the stricter of the two and the documents quote both; the
    /// "o" is what the guidance names, so <see cref="MinimumPointSize"/> is the rule.
    /// </summary>
    public static Points MinimumPointSizeByXHeight(FaceMetrics metrics) =>
        new(MinimumLetterHeight.Value / metrics.XHeight);

    /// <summary>Whether this face satisfies the 3:1 height-to-width cap.</summary>
    public static bool SatisfiesAspectRule(FaceMetrics metrics) =>
        metrics.HeightToWidthRatio <= MaximumHeightToWidthRatio;
}
