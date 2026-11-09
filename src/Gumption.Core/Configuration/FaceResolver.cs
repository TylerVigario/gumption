using System.Windows;
using Gumption.Typography;

namespace Gumption.Configuration;

/// <summary>A configured face, resolved against the fonts actually installed.</summary>
public sealed record ResolvedFace(FaceSpec Spec, FaceMetrics? Metrics, bool UsedFallback, string? Note)
{
    /// <summary>True when the face has a glyph typeface on this machine.</summary>
    public bool Installed => Metrics is not null;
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

        string label = $"{config.Family} {config.Weight} {config.Stretch}";
        spec = FaceSpec.Explicit(label, config.Family, stretch, weight, config.ExpectFile?.ToLowerInvariant() ?? string.Empty);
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

        if (FaceMetrics.TryRead(spec, out FaceMetrics? metrics))
        {
            return new ResolvedFace(spec, metrics, UsedFallback: false, Note: null);
        }

        if (config.Fallback is not null)
        {
            ResolvedFace? fallback = Resolve(config.Fallback, out error);
            if (fallback is not null)
            {
                return fallback with
                {
                    UsedFallback = true,
                    Note = $"'{config.Family}' is not installed; using '{config.Fallback.Family}'",
                };
            }
        }

        return new ResolvedFace(spec, null, UsedFallback: false, Note: $"'{config.Family}' is not installed");
    }
}
