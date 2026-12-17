using System.Windows;
using System.Windows.Media;

namespace Gumption.Typography;

/// <summary>
/// A font face, named in a way that cannot be mis-parsed, together with the font file
/// it is expected to resolve to so that resolution can be asserted rather than hoped
/// for.
/// </summary>
/// <remarks>
/// <para>
/// This type exists because of a trap in how WPF resolves family names: it parses
/// trailing words of a family string as style names, so with Franklin Gothic installed:
/// </para>
/// <list type="bullet">
/// <item><c>"Franklin Gothic Cond Demi"</c> resolves to <c>FRADMCN.TTF</c>, Condensed +
/// SemiBold.</item>
/// <item><c>"Franklin Gothic Demi Cond"</c> -- the name the Windows Fonts control panel
/// shows -- resolves to <c>FRADM.TTF</c>, stretch <b>Normal</b>. Wrong, and wider.</item>
/// </list>
/// <para>
/// So "tidying" a family string to match what Windows displays can silently widen
/// every line of regulated small print. Prefer <see cref="Explicit"/>, which says what
/// it means and has no word order to get wrong; <see cref="FaceIdentity"/> says whether
/// what resolved is what was asked for.
/// </para>
/// </remarks>
public sealed record FaceSpec
{
    private FaceSpec(string label, string family, FontWeight weight, FontStretch stretch, FontFolder? folder, string expectedFile)
    {
        Label = label;
        Family = family;
        Weight = weight;
        Stretch = stretch;
        Folder = folder;
        ExpectedFile = expectedFile;
        Typeface = new Typeface(folder?.Family(family) ?? new FontFamily(family), FontStyles.Normal, weight, stretch);
    }

    /// <summary>How this face is referred to in the project's documents.</summary>
    public string Label { get; }

    /// <summary>The family asked for, as written.</summary>
    public string Family { get; }

    /// <summary>The weight asked for.</summary>
    public FontWeight Weight { get; }

    /// <summary>The stretch asked for.</summary>
    public FontStretch Stretch { get; }

    /// <summary>The folder the face is looked up in alone, or null for the fonts Windows has.</summary>
    public FontFolder? Folder { get; }

    public FontSource Source => Folder is null ? FontSource.Windows : FontSource.Gumption;

    public Typeface Typeface { get; }

    /// <summary>
    /// The font file this face is expected to resolve to, lower-cased, e.g.
    /// <c>fradmcn.ttf</c>, or empty. The guard tests assert it of the faces they measure;
    /// a design's is a note that a computer differs, not a refusal (D16).
    /// </summary>
    public string ExpectedFile { get; }

    /// <summary>
    /// Build a face from an unambiguous family name plus explicit stretch and weight.
    /// This is the form to use in new code.
    /// </summary>
    public static FaceSpec Explicit(
        string label,
        string family,
        FontStretch stretch,
        FontWeight weight,
        string expectedFile,
        FontFolder? folder = null) =>
        new(label, family, weight, stretch, folder, expectedFile);

    /// <summary>
    /// Build a face from a single family string, the way many label templates name
    /// fonts. Kept so such strings can be tested, not because it is the preferred form.
    /// </summary>
    public static FaceSpec Raw(string familyString, string expectedFile) =>
        new(familyString, familyString, FontWeights.Normal, FontStretches.Normal, null, expectedFile);

    /// <summary>
    /// The file WPF actually resolved this face to, lower-cased, or null if the face
    /// has no glyph typeface at all.
    /// </summary>
    public string? ResolvedFile =>
        Typeface.TryGetGlyphTypeface(out GlyphTypeface gt)
            ? System.IO.Path.GetFileName(gt.FontUri.LocalPath).ToLowerInvariant()
            : null;

    public bool ResolvesAsExpected =>
        string.Equals(ResolvedFile, ExpectedFile, StringComparison.OrdinalIgnoreCase);

    public override string ToString() => Label;
}
