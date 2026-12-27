using Gumption.Configuration;
using Gumption.Typography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Gumption.Station.ViewModels;

/// <summary>
/// One of a text element's faces, as the Design screen edits it: the face its text is set
/// in, or the face its bold runs print in (D21). Both are edited by the same fields, so the
/// two cannot drift apart.
/// </summary>
/// <param name="current">The face as the element has it, or null while it has none.</param>
/// <param name="ensure">The face, made if the element has none, for an edit to change.</param>
/// <param name="changed">Called after each edit, so the preview and validation follow.</param>
/// <param name="bold">Whether this is the bold face, which names its fields so: each is read alone.</param>
/// <param name="fonts">The fonts of the setup the element is in, for a face that takes one.</param>
public sealed partial class FaceViewModel(Func<FaceConfig?> current, Func<FaceConfig> ensure, Action changed, bool bold, SiteFonts? fonts = null) : ObservableObject
{
    /// <summary>Whether the element has this face at all.</summary>
    public bool IsSet => current() is not null;

    /// <summary>Whether the fallback field is offered: the bold face of a regulated element cannot have one, and a fallback for bold is written by hand.</summary>
    public bool OffersFallback => !bold;

    public string SourceLabel => bold ? "Bold fonts from" : "Fonts from";

    public string FamilyLabel => bold ? "Bold family" : "Family";

    public string WeightLabel => bold ? "Bold weight" : "Weight";

    public string StretchLabel => bold ? "Bold stretch" : "Stretch";

    public string FileLabel => bold ? "Warn where the bold font is another file (optional)" : "Warn where this font is another file (optional)";

    public string VersionLabel => bold ? "Warn where the bold font is another version (optional)" : "Warn where it is another version (optional)";

    /// <summary>What a screen reader calls the button that notes this computer's file, which reads the same for both faces.</summary>
    public string PinName => bold ? "Use this computer's bold font file" : "Use this computer's font file";

    /// <summary>What a screen reader calls the button that adds a font, which reads the same for both faces.</summary>
    public string AddFontName => bold ? "Add a font... for the bold face" : "Add a font...";

    public string Family
    {
        get => current()?.Family ?? string.Empty;
        set => Edit(value, Family, () => ensure().Family = value.Trim(), nameof(Family), nameof(Resolution));
    }

    public string Weight
    {
        get => current()?.Weight ?? "Normal";
        set => Edit(value, Weight, () => ensure().Weight = value, nameof(Weight), nameof(Resolution));
    }

    public string Stretch
    {
        get => current()?.Stretch ?? "Normal";
        set => Edit(value, Stretch, () => ensure().Stretch = value, nameof(Stretch), nameof(Resolution));
    }

    /// <summary>
    /// Where the face's font comes from (D16). Choosing Gumption's takes its first family
    /// when the one named is not Gumption's, and the setup's the same; and both drop the
    /// Windows file and version noted, which mean nothing for a font that comes with either.
    /// </summary>
    public FontSource Source
    {
        get => current()?.Source ?? FontSource.Windows;
        set => Edit(
            value,
            Source,
            () =>
            {
                FaceConfig face = ensure();
                face.Source = value;
                if (value != FontSource.Windows)
                {
                    IReadOnlyList<string> families = Families;
                    if (families.Count > 0 && !families.Contains(face.Family, StringComparer.OrdinalIgnoreCase))
                    {
                        face.Family = families[0];
                    }

                    face.ExpectFile = null;
                    face.ExpectVersion = null;
                }
            },
            nameof(Source),
            nameof(Family),
            nameof(Families),
            nameof(IsWindowsFont),
            nameof(IsSetupFont),
            nameof(ExpectFile),
            nameof(ExpectVersion),
            nameof(Resolution));
    }

    public bool IsWindowsFont => Source == FontSource.Windows;

    /// <summary>Whether the face takes one of the setup's own fonts, which can be added here (D49).</summary>
    public bool IsSetupFont => Source == FontSource.Site;

    /// <summary>The families the face can name from its source.</summary>
    public IReadOnlyList<string> Families => Source switch
    {
        FontSource.Gumption => GumptionFonts.Families,
        FontSource.Site => fonts?.Families() ?? [],
        _ => DesignerViewModel.FontFamilies,
    };

    /// <summary>Set the face in a font just added to the setup, at its weight and width.</summary>
    internal void Take(FontFile font)
    {
        FaceConfig face = ensure();
        (face.Source, face.Family, face.Weight, face.Stretch, face.ExpectFile, face.ExpectVersion) = (FontSource.Site, font.Families[0], font.Weight, font.Stretch, null, null);
        Refresh();
        changed();
    }

    public string ExpectFile
    {
        get => current()?.ExpectFile ?? string.Empty;
        set => Edit(value, ExpectFile, () => ensure().ExpectFile = Blank(value), nameof(ExpectFile), nameof(Resolution));
    }

    public string ExpectVersion
    {
        get => current()?.ExpectVersion ?? string.Empty;
        set => Edit(value, ExpectVersion, () => ensure().ExpectVersion = Blank(value), nameof(ExpectVersion), nameof(Resolution));
    }

    /// <summary>The fallback's family. Handed back as it was, the fallback keeps whatever else its file gives it.</summary>
    public string FallbackFamily
    {
        get => current()?.Fallback?.Family ?? string.Empty;
        set => Edit(
            value,
            FallbackFamily,
            () => ensure().Fallback = string.IsNullOrWhiteSpace(value) ? null : new FaceConfig { Family = value.Trim() },
            nameof(FallbackFamily),
            nameof(Resolution));
    }

    /// <summary>
    /// What the face resolves to on this computer, its file and version, and whether it is
    /// the face named (D16): the check that catches naming traps.
    /// </summary>
    public string Resolution
    {
        get
        {
            if (current() is not { } face)
            {
                return string.Empty;
            }

            ResolvedFace? resolved = FaceResolver.Resolve(face, fonts, out string? error);
            if (resolved is null)
            {
                return error ?? "cannot be built";
            }

            if (resolved.Metrics is not { } metrics)
            {
                return resolved.Unmeasurable ?? resolved.Note ?? "not installed";
            }

            string found = $"{(resolved.UsedFallback ? "Falls back to" : "Resolves to")} {metrics.FontFile}" +
                $"{(metrics.FontVersion is { } version ? $", {version}" : string.Empty)}" +
                resolved.Spec.Source switch { FontSource.Gumption => ", Gumption's own", FontSource.Site => ", the setup's own", _ => string.Empty };
            return resolved.Mismatch is { } mismatch ? $"{found}. Not the face named: {mismatch}." : $"{found}.";
        }
    }

    /// <summary>Note the file and version the face resolves to now, so a computer that differs is warned.</summary>
    [RelayCommand]
    public void PinFile()
    {
        if (current() is { Source: FontSource.Windows } face &&
            FaceResolver.Resolve(new FaceConfig { Family = face.Family, Weight = face.Weight, Stretch = face.Stretch }, null, out _) is { Metrics: { } metrics })
        {
            ExpectFile = metrics.FontFile;
            ExpectVersion = metrics.FontVersion ?? string.Empty;
        }
    }

    /// <summary>Announce every field again, after the face was made, replaced or removed from outside.</summary>
    internal void Refresh() => OnPropertyChanged(string.Empty);

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>Apply an edit, unless <paramref name="value"/> is what the field already shows (see <see cref="ZoneViewModel"/>).</summary>
    private void Edit<T>(T value, T shown, Action change, params string[] properties)
    {
        if (EqualityComparer<T>.Default.Equals(value, shown))
        {
            return;
        }

        change();
        foreach (string p in properties)
        {
            OnPropertyChanged(p);
        }

        OnPropertyChanged(nameof(IsSet));
        changed();
    }
}
