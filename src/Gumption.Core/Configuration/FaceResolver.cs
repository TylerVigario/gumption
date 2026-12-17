using System.Windows;
using Gumption.Typography;

namespace Gumption.Configuration;

/// <summary>A configured face, resolved against the fonts actually installed.</summary>
/// <param name="Unmeasurable">
/// Why a face that is installed cannot be measured, as an icon font with no lowercase o
/// cannot; null for one that can. Text in it can be drawn, but not regulated text.
/// </param>
/// <param name="Mismatch">
/// Why the face that resolved is not the one named, by what the font says of itself
/// (<see cref="FaceIdentity"/>), or null when it is (D16). Regulated text is refused in it.
/// </param>
public sealed record ResolvedFace(FaceSpec Spec, FaceMetrics? Metrics, bool UsedFallback, string? Note, string? Unmeasurable = null, string? Mismatch = null)
{
    /// <summary>True when the face has a glyph typeface on this machine, measurable or not.</summary>
    public bool Installed => Metrics is not null || Unmeasurable is not null;

    /// <summary>True when the face's letters can be measured, as regulated text needs.</summary>
    public bool Measurable => Metrics is not null;
}

/// <summary>Turns <see cref="FaceConfig"/> into a <see cref="FaceSpec"/> and checks it resolves.</summary>
public static class FaceResolver
{
    private static readonly FontWeightConverter WeightConverter = new();
    private static readonly FontStretchConverter StretchConverter = new();

    public static bool TryBuild(FaceConfig config, out FaceSpec? spec, out string? error)
    {
        spec = null;
        error = null;

        FontWeight weight;
        FontStretch stretch;
        try
        {
            weight = (FontWeight)WeightConverter.ConvertFromInvariantString(config.Weight)!;
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException)
        {
            error = $"font weight \"{config.Weight}\" is not a WPF weight name (Normal, SemiBold, Bold, ...)";
            return false;
        }

        try
        {
            stretch = (FontStretch)StretchConverter.ConvertFromInvariantString(config.Stretch)!;
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException)
        {
            error = $"font stretch \"{config.Stretch}\" is not a WPF stretch name (Normal, Condensed, ...)";
            return false;
        }

        if (!Enum.IsDefined(config.Source))
        {
            error = $"font source {(int)config.Source} is neither gumption nor windows";
            return false;
        }

        string label = config.Source == FontSource.Gumption
            ? $"{config.Family} {config.Weight} {config.Stretch} (Gumption's)"
            : $"{config.Family} {config.Weight} {config.Stretch}";
        FontFolder? folder = config.Source == FontSource.Gumption ? GumptionFonts.Folder : null;
        spec = FaceSpec.Explicit(label, config.Family, stretch, weight, config.ExpectFile?.ToLowerInvariant() ?? string.Empty, folder);
        return true;
    }

    /// <summary>
    /// Resolve <paramref name="config"/>, falling back if it is not installed and a
    /// fallback is configured. Never throws for a missing font; the caller decides
    /// whether absence is an error.
    /// </summary>
    public static ResolvedFace? Resolve(FaceConfig config, out string? error)
    {
        if (!TryBuild(config, out FaceSpec? spec, out error) || spec is null)
        {
            return null;
        }

        if (FaceMetrics.TryRead(spec, out FaceMetrics? metrics, out string? unmeasurable))
        {
            return new ResolvedFace(spec, metrics, UsedFallback: false, Note: null, Mismatch: FaceIdentity.Check(spec));
        }

        if (unmeasurable is not null)
        {
            return new ResolvedFace(spec, null, UsedFallback: false, Note: null, Unmeasurable: unmeasurable, Mismatch: FaceIdentity.Check(spec));
        }

        string missing = config.Source == FontSource.Gumption
            ? GumptionFonts.Families.Contains(config.Family, StringComparer.OrdinalIgnoreCase)
                ? $"'{config.Family}' is missing from {GumptionFonts.Folder.Name} in {GumptionFonts.Folder.Path}; install Gumption again"
                : $"'{config.Family}' is not one of {GumptionFonts.Folder.Name} ({string.Join(", ", GumptionFonts.Families)})"
            : $"'{config.Family}' is not installed";

        if (config.Fallback is not null)
        {
            ResolvedFace? fallback = Resolve(config.Fallback, out error);
            if (fallback is not null)
            {
                return fallback with
                {
                    UsedFallback = true,
                    Note = $"{missing}; using '{config.Fallback.Family}'",
                };
            }
        }

        return new ResolvedFace(spec, null, UsedFallback: false, Note: missing);
    }
}
