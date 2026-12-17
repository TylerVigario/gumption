using System.Globalization;
using Gumption.Configuration;
using Gumption.Typography;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Gumption.Station.ViewModels;

/// <summary>
/// One element of a design, as the designer edits it. Every change is written straight
/// through to the <see cref="ZoneSpec"/> it wraps, and announced with <see cref="Changed"/>
/// so the preview and validation follow.
/// </summary>
/// <remarks>
/// Lengths are edited as text with their unit, exactly as the files hold them. Text
/// that does not parse is not applied; <see cref="Error"/> says why. Dragging on the
/// canvas works in DIU and snaps to whole DIU when the drag ends. A value handed back as
/// it was shown is not an edit, and raises nothing: leaving a field hands its text back,
/// and so does closing the on-screen keyboard on it.
/// </remarks>
public sealed partial class ZoneViewModel(ZoneSpec zone) : ObservableObject
{
    /// <summary>Whether a drag or a nudge has moved it since it was last snapped.</summary>
    private bool _moved;

    public ZoneSpec Zone { get; } = zone;

    public event EventHandler? Changed;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>Set by the preview: the zone could not be drawn, and why.</summary>
    [ObservableProperty]
    public partial string? Problem { get; set; }

    // ---- canvas geometry, in DIU ----

    public double X => Zone.X.ToDiu().Value;

    public double Y => Zone.Y.ToDiu().Value;

    public double W => Zone.Width.ToDiu().Value;

    public double H => Zone.Height.ToDiu().Value;

    public string Label => Zone.Type switch
    {
        ZoneType.Text => $"{Zone.Id}{(Zone.Regulated ? " (regulated)" : string.Empty)}",
        ZoneType.Barcode => $"{Zone.Id} [{Zone.Symbology}]",
        _ => $"{Zone.Id} [{Zone.Type}]",
    };

    /// <summary>What UI Automation, and so a screen reader, names the element on the label.</summary>
    public override string ToString() => Label;

    public void MoveBy(double dx, double dy) => SetGeometry(X + dx, Y + dy, W, H, snap: false);

    public void ResizeBy(double dw, double dh) => SetGeometry(X, Y, Math.Max(2, W + dw), Math.Max(2, H + dh), snap: false);

    /// <summary>
    /// To whole DIU, once a drag or a nudge has moved it. A tap is a drag that never moved,
    /// and changes nothing: an element written between whole DIU, or in inches, stays as
    /// it was written.
    /// </summary>
    public void Snap()
    {
        if (_moved)
        {
            _moved = false;
            SetGeometry(X, Y, W, H, snap: true);
        }
    }

    private void SetGeometry(double x, double y, double w, double h, bool snap)
    {
        if (snap)
        {
            x = Math.Round(x);
            y = Math.Round(y);
            w = Math.Max(1, Math.Round(w));
            h = Math.Max(1, Math.Round(h));
        }

        bool moved = false;
        Zone.X = Moved(Zone.X, x, ref moved);
        Zone.Y = Moved(Zone.Y, y, ref moved);
        Zone.Width = Moved(Zone.Width, w, ref moved);
        Zone.Height = Moved(Zone.Height, h, ref moved);
        if (!moved)
        {
            return;
        }

        _moved = !snap;
        OnPropertyChanged(nameof(X));
        OnPropertyChanged(nameof(Y));
        OnPropertyChanged(nameof(W));
        OnPropertyChanged(nameof(H));
        OnPropertyChanged(nameof(XText));
        OnPropertyChanged(nameof(YText));
        OnPropertyChanged(nameof(WidthText));
        OnPropertyChanged(nameof(HeightText));
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The length at <paramref name="diu"/>, to a hundredth of a DIU; one that has not moved keeps the unit it was written in.</summary>
    private static Length Moved(Length was, double diu, ref bool moved)
    {
        if (Math.Abs(was.ToDiu().Value - diu) < 1e-6)
        {
            return was;
        }

        moved = true;
        return Length.FromDiu(Math.Round(diu, 2));
    }

    // ---- identity ----

    public string Id
    {
        get => Zone.Id;
        set => Edit(value, Id, () => Zone.Id = value.Trim(), nameof(Id), nameof(Label));
    }

    public ZoneType Type
    {
        get => Zone.Type;
        set => Edit(value, Type, () => ChangeType(value), nameof(Type), nameof(Label), nameof(IsText), nameof(IsImage), nameof(IsBarcode), nameof(IsBox));
    }

    public bool IsText => Zone.Type == ZoneType.Text;

    public bool IsImage => Zone.Type == ZoneType.Image;

    public bool IsBarcode => Zone.Type == ZoneType.Barcode;

    public bool IsBox => Zone.Type == ZoneType.Box;

    private void ChangeType(ZoneType type)
    {
        Zone.Type = type;
        if (type == ZoneType.Text && Zone.Face is null)
        {
            Zone.Face = NewFace();
            Zone.MinSize ??= Length.FromPoints(6);
            Zone.MaxSize ??= Length.FromPoints(24);
        }

        if (type == ZoneType.Barcode)
        {
            Zone.NarrowBar ??= Length.FromInches(0.0066);
            Zone.Text ??= "{itemNumber}";
        }
    }

    // ---- lengths, as text with units ----

    public string XText { get => Zone.X.ToString(); set => SetLength(value, XText, l => Zone.X = l, nameof(XText), nameof(X)); }

    public string YText { get => Zone.Y.ToString(); set => SetLength(value, YText, l => Zone.Y = l, nameof(YText), nameof(Y)); }

    public string WidthText { get => Zone.Width.ToString(); set => SetLength(value, WidthText, l => Zone.Width = l, nameof(WidthText), nameof(W)); }

    public string HeightText { get => Zone.Height.ToString(); set => SetLength(value, HeightText, l => Zone.Height = l, nameof(HeightText), nameof(H)); }

    public string SizeText { get => Zone.Size?.ToString() ?? string.Empty; set => SetOptionalLength(value, SizeText, l => Zone.Size = l, nameof(SizeText)); }

    public string MinSizeText { get => Zone.MinSize?.ToString() ?? string.Empty; set => SetOptionalLength(value, MinSizeText, l => Zone.MinSize = l, nameof(MinSizeText)); }

    public string MaxSizeText { get => Zone.MaxSize?.ToString() ?? string.Empty; set => SetOptionalLength(value, MaxSizeText, l => Zone.MaxSize = l, nameof(MaxSizeText)); }

    public string MinLetterHeightText
    {
        get => Zone.MinLetterHeight?.ToString() ?? string.Empty;
        set => SetOptionalLength(value, MinLetterHeightText, l => Zone.MinLetterHeight = l, nameof(MinLetterHeightText));
    }

    public string NarrowBarText { get => Zone.NarrowBar?.ToString() ?? string.Empty; set => SetOptionalLength(value, NarrowBarText, l => Zone.NarrowBar = l, nameof(NarrowBarText)); }

    public string StrokeText { get => Zone.Stroke?.ToString() ?? string.Empty; set => SetOptionalLength(value, StrokeText, l => Zone.Stroke = l, nameof(StrokeText)); }

    // ---- text ----

    /// <summary>The text with real line breaks, for a multi-line box; stored with \n.</summary>
    public string Text
    {
        get => Zone.Text ?? string.Empty;
        set => Edit(value.Replace("\r\n", "\n"), Text, () => Zone.Text = value.Replace("\r\n", "\n"), nameof(Text));
    }

    public string When { get => Zone.When ?? string.Empty; set => Edit(value, When, () => Zone.When = Blank(value), nameof(When)); }

    public string Notes { get => Zone.Notes ?? string.Empty; set => Edit(value, Notes, () => Zone.Notes = Blank(value), nameof(Notes)); }

    public bool Regulated { get => Zone.Regulated; set => Edit(value, Regulated, () => Zone.Regulated = value, nameof(Regulated), nameof(Label)); }

    public string MinLetterHeightField
    {
        get => Zone.MinLetterHeightField ?? string.Empty;
        set => Edit(value, MinLetterHeightField, () => Zone.MinLetterHeightField = Blank(value), nameof(MinLetterHeightField));
    }

    public bool Wrap { get => Zone.Wrap; set => Edit(value, Wrap, () => Zone.Wrap = value, nameof(Wrap)); }

    public int Rotate { get => Zone.Rotate; set => Edit(value, Rotate, () => Zone.Rotate = value, nameof(Rotate)); }

    public HorizontalAlign Align { get => Zone.Align; set => Edit(value, Align, () => Zone.Align = value, nameof(Align)); }

    public VerticalAlign VAlign { get => Zone.VAlign; set => Edit(value, VAlign, () => Zone.VAlign = value, nameof(VAlign)); }

    public string FaceFamily
    {
        get => Zone.Face?.Family ?? string.Empty;
        set => Edit(value, FaceFamily, () => Face().Family = value.Trim(), nameof(FaceFamily), nameof(FaceResolution));
    }

    public string FaceWeight
    {
        get => Zone.Face?.Weight ?? "Normal";
        set => Edit(value, FaceWeight, () => Face().Weight = value, nameof(FaceWeight), nameof(FaceResolution));
    }

    public string FaceStretch
    {
        get => Zone.Face?.Stretch ?? "Normal";
        set => Edit(value, FaceStretch, () => Face().Stretch = value, nameof(FaceStretch), nameof(FaceResolution));
    }

    /// <summary>
    /// Where the face's font comes from (D16). Choosing Gumption's takes its first family
    /// when the one named is not Gumption's, and drops the Windows file and version noted,
    /// which mean nothing for a font Gumption ships.
    /// </summary>
    public FontSource FaceSource
    {
        get => Zone.Face?.Source ?? FontSource.Windows;
        set => Edit(
            value,
            FaceSource,
            () =>
            {
                FaceConfig face = Face();
                face.Source = value;
                if (value == FontSource.Gumption)
                {
                    if (!GumptionFonts.Families.Contains(face.Family, StringComparer.OrdinalIgnoreCase))
                    {
                        face.Family = GumptionFonts.Families[0];
                    }

                    face.ExpectFile = null;
                    face.ExpectVersion = null;
                }
            },
            nameof(FaceSource),
            nameof(FaceFamily),
            nameof(FaceFamilies),
            nameof(IsWindowsFont),
            nameof(FaceExpectFile),
            nameof(FaceExpectVersion),
            nameof(FaceResolution));
    }

    public bool IsWindowsFont => FaceSource == FontSource.Windows;

    /// <summary>The families the face can name from its source.</summary>
    public IReadOnlyList<string> FaceFamilies =>
        FaceSource == FontSource.Gumption ? GumptionFonts.Families : DesignerViewModel.FontFamilies;

    public string FaceExpectFile
    {
        get => Zone.Face?.ExpectFile ?? string.Empty;
        set => Edit(value, FaceExpectFile, () => Face().ExpectFile = Blank(value), nameof(FaceExpectFile), nameof(FaceResolution));
    }

    public string FaceExpectVersion
    {
        get => Zone.Face?.ExpectVersion ?? string.Empty;
        set => Edit(value, FaceExpectVersion, () => Face().ExpectVersion = Blank(value), nameof(FaceExpectVersion), nameof(FaceResolution));
    }

    /// <summary>The fallback's family. Handed back as it was, the fallback keeps whatever else its file gives it.</summary>
    public string FallbackFamily
    {
        get => Zone.Face?.Fallback?.Family ?? string.Empty;
        set => Edit(
            value,
            FallbackFamily,
            () => Face().Fallback = string.IsNullOrWhiteSpace(value) ? null : new FaceConfig { Family = value.Trim() },
            nameof(FallbackFamily),
            nameof(FaceResolution));
    }

    /// <summary>
    /// What the face resolves to on this computer, its file and version, and whether it is
    /// the face named (D16): the check that catches naming traps.
    /// </summary>
    public string FaceResolution
    {
        get
        {
            if (Zone.Face is null)
            {
                return string.Empty;
            }

            ResolvedFace? resolved = FaceResolver.Resolve(Zone.Face, out string? error);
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
                $"{(resolved.Spec.Source == FontSource.Gumption ? ", Gumption's own" : string.Empty)}";
            return resolved.Mismatch is { } mismatch ? $"{found}. Not the face named: {mismatch}." : $"{found}.";
        }
    }

    /// <summary>Note the file and version the face resolves to now, so a computer that differs is warned.</summary>
    public void PinFaceFile()
    {
        if (Zone.Face is { Source: FontSource.Windows } face &&
            FaceResolver.Resolve(new FaceConfig { Family = face.Family, Weight = face.Weight, Stretch = face.Stretch }, out _) is { Metrics: { } metrics })
        {
            FaceExpectFile = metrics.FontFile;
            FaceExpectVersion = metrics.FontVersion ?? string.Empty;
        }
    }

    // ---- image ----

    public string Image { get => Zone.Image ?? string.Empty; set => Edit(value, Image, () => Zone.Image = Blank(value), nameof(Image)); }

    public ImageStretch Stretch { get => Zone.Stretch; set => Edit(value, Stretch, () => Zone.Stretch = value, nameof(Stretch)); }

    public bool ImageRequired { get => Zone.ImageRequired; set => Edit(value, ImageRequired, () => Zone.ImageRequired = value, nameof(ImageRequired)); }

    // ---- barcode ----

    public BarcodeSymbology Symbology { get => Zone.Symbology; set => Edit(value, Symbology, () => Zone.Symbology = value, nameof(Symbology), nameof(Label)); }

    public string WideRatioText
    {
        get => Zone.WideRatio.ToString("0.##", CultureInfo.InvariantCulture);
        set
        {
            if (value == WideRatioText)
            {
                Error = null;
            }
            else if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double r))
            {
                Apply(() => Zone.WideRatio = r, nameof(WideRatioText));
            }
            else
            {
                Error = $"\"{value}\" is not a number";
            }
        }
    }

    public string QuietZoneText
    {
        get => Zone.QuietZone?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;
        set
        {
            if (value == QuietZoneText)
            {
                Error = null;
            }
            else if (string.IsNullOrWhiteSpace(value))
            {
                Apply(() => Zone.QuietZone = null, nameof(QuietZoneText));
            }
            else if (int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int q))
            {
                Apply(() => Zone.QuietZone = q, nameof(QuietZoneText));
            }
            else
            {
                Error = $"\"{value}\" is not a whole number of modules";
            }
        }
    }

    // ---- plumbing ----

    private FaceConfig Face() => Zone.Face ??= NewFace();

    /// <summary>A new text element's face: Gumption's own, which every computer has (D16).</summary>
    internal static FaceConfig NewFace() => new() { Family = GumptionFonts.Families[0], Source = FontSource.Gumption };

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    /// <summary>
    /// Apply an edit, unless <paramref name="value"/> is what the field already shows: a
    /// field left as it was hands its text back, and that is not a change. Either way an
    /// earlier refusal no longer stands, since the field now shows a value that does.
    /// </summary>
    private void Edit<T>(T value, T shown, Action change, params string[] properties)
    {
        if (EqualityComparer<T>.Default.Equals(value, shown))
        {
            Error = null;
            return;
        }

        Apply(change, properties);
    }

    private void Apply(Action change, params string[] properties)
    {
        change();
        Error = null;
        foreach (string p in properties)
        {
            OnPropertyChanged(p);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void SetLength(string text, string shown, Action<Length> set, params string[] properties)
    {
        if (text == shown)
        {
            Error = null;
        }
        else if (Length.TryParse(text, out Length value, out string? error))
        {
            Apply(() => set(value), properties);
        }
        else
        {
            Error = error;
        }
    }

    private void SetOptionalLength(string text, string shown, Action<Length?> set, params string[] properties)
    {
        if (text == shown)
        {
            Error = null;
        }
        else if (string.IsNullOrWhiteSpace(text))
        {
            Apply(() => set(null), properties);
        }
        else if (Length.TryParse(text, out Length value, out string? error))
        {
            Apply(() => set(value), properties);
        }
        else
        {
            Error = error;
        }
    }
}
