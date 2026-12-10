using System.Globalization;
using Gumption.Configuration;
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
/// canvas works in DIU and snaps to whole DIU when the drag ends.
/// </remarks>
public sealed partial class ZoneViewModel(ZoneSpec zone) : ObservableObject
{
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

    public void Snap() => SetGeometry(X, Y, W, H, snap: true);

    private void SetGeometry(double x, double y, double w, double h, bool snap)
    {
        if (snap)
        {
            x = Math.Round(x);
            y = Math.Round(y);
            w = Math.Max(1, Math.Round(w));
            h = Math.Max(1, Math.Round(h));
        }

        Zone.X = Length.FromDiu(Math.Round(x, 2));
        Zone.Y = Length.FromDiu(Math.Round(y, 2));
        Zone.Width = Length.FromDiu(Math.Round(w, 2));
        Zone.Height = Length.FromDiu(Math.Round(h, 2));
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

    // ---- identity ----

    public string Id
    {
        get => Zone.Id;
        set => Apply(() => Zone.Id = value.Trim(), nameof(Id), nameof(Label));
    }

    public ZoneType Type
    {
        get => Zone.Type;
        set => Apply(() => ChangeType(value), nameof(Type), nameof(Label), nameof(IsText), nameof(IsImage), nameof(IsBarcode), nameof(IsBox));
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
            Zone.Face = new FaceConfig { Family = "Arial", ExpectFile = "arial.ttf" };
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

    public string XText { get => Zone.X.ToString(); set => SetLength(value, l => Zone.X = l, nameof(XText), nameof(X)); }

    public string YText { get => Zone.Y.ToString(); set => SetLength(value, l => Zone.Y = l, nameof(YText), nameof(Y)); }

    public string WidthText { get => Zone.Width.ToString(); set => SetLength(value, l => Zone.Width = l, nameof(WidthText), nameof(W)); }

    public string HeightText { get => Zone.Height.ToString(); set => SetLength(value, l => Zone.Height = l, nameof(HeightText), nameof(H)); }

    public string SizeText { get => Zone.Size?.ToString() ?? string.Empty; set => SetOptionalLength(value, l => Zone.Size = l, nameof(SizeText)); }

    public string MinSizeText { get => Zone.MinSize?.ToString() ?? string.Empty; set => SetOptionalLength(value, l => Zone.MinSize = l, nameof(MinSizeText)); }

    public string MaxSizeText { get => Zone.MaxSize?.ToString() ?? string.Empty; set => SetOptionalLength(value, l => Zone.MaxSize = l, nameof(MaxSizeText)); }

    public string MinLetterHeightText
    {
        get => Zone.MinLetterHeight?.ToString() ?? string.Empty;
        set => SetOptionalLength(value, l => Zone.MinLetterHeight = l, nameof(MinLetterHeightText));
    }

    public string NarrowBarText { get => Zone.NarrowBar?.ToString() ?? string.Empty; set => SetOptionalLength(value, l => Zone.NarrowBar = l, nameof(NarrowBarText)); }

    public string StrokeText { get => Zone.Stroke?.ToString() ?? string.Empty; set => SetOptionalLength(value, l => Zone.Stroke = l, nameof(StrokeText)); }

    // ---- text ----

    /// <summary>The text with real line breaks, for a multi-line box; stored with \n.</summary>
    public string Text
    {
        get => Zone.Text ?? string.Empty;
        set => Apply(() => Zone.Text = value.Replace("\r\n", "\n"), nameof(Text));
    }

    public string When { get => Zone.When ?? string.Empty; set => Apply(() => Zone.When = Blank(value), nameof(When)); }

    public string Notes { get => Zone.Notes ?? string.Empty; set => Apply(() => Zone.Notes = Blank(value), nameof(Notes)); }

    public bool Regulated { get => Zone.Regulated; set => Apply(() => Zone.Regulated = value, nameof(Regulated), nameof(Label)); }

    public string MinLetterHeightField
    {
        get => Zone.MinLetterHeightField ?? string.Empty;
        set => Apply(() => Zone.MinLetterHeightField = Blank(value), nameof(MinLetterHeightField));
    }

    public bool Wrap { get => Zone.Wrap; set => Apply(() => Zone.Wrap = value, nameof(Wrap)); }

    public int Rotate { get => Zone.Rotate; set => Apply(() => Zone.Rotate = value, nameof(Rotate)); }

    public HorizontalAlign Align { get => Zone.Align; set => Apply(() => Zone.Align = value, nameof(Align)); }

    public VerticalAlign VAlign { get => Zone.VAlign; set => Apply(() => Zone.VAlign = value, nameof(VAlign)); }

    public string FaceFamily
    {
        get => Zone.Face?.Family ?? string.Empty;
        set => Apply(() => Face().Family = value.Trim(), nameof(FaceFamily), nameof(FaceResolution));
    }

    public string FaceWeight
    {
        get => Zone.Face?.Weight ?? "Normal";
        set => Apply(() => Face().Weight = value, nameof(FaceWeight), nameof(FaceResolution));
    }

    public string FaceStretch
    {
        get => Zone.Face?.Stretch ?? "Normal";
        set => Apply(() => Face().Stretch = value, nameof(FaceStretch), nameof(FaceResolution));
    }

    public string FaceExpectFile
    {
        get => Zone.Face?.ExpectFile ?? string.Empty;
        set => Apply(() => Face().ExpectFile = Blank(value), nameof(FaceExpectFile), nameof(FaceResolution));
    }

    public string FallbackFamily
    {
        get => Zone.Face?.Fallback?.Family ?? string.Empty;
        set => Apply(
            () => Face().Fallback = string.IsNullOrWhiteSpace(value) ? null : new FaceConfig { Family = value.Trim() },
            nameof(FallbackFamily),
            nameof(FaceResolution));
    }

    /// <summary>Which font file the face resolves to on this machine -- the check that catches naming traps.</summary>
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

            return resolved.Installed
                ? $"resolves to {resolved.Metrics!.FontFile}{(resolved.UsedFallback ? " (fallback)" : string.Empty)}"
                : resolved.Note ?? "not installed";
        }
    }

    /// <summary>Fill the expected file from what the face resolves to now.</summary>
    public void PinFaceFile()
    {
        if (Zone.Face is { } face && FaceResolver.Resolve(new FaceConfig { Family = face.Family, Weight = face.Weight, Stretch = face.Stretch }, out _) is { Installed: true } r)
        {
            FaceExpectFile = r.Metrics!.FontFile;
        }
    }

    // ---- image ----

    public string Image { get => Zone.Image ?? string.Empty; set => Apply(() => Zone.Image = Blank(value), nameof(Image)); }

    public ImageStretch Stretch { get => Zone.Stretch; set => Apply(() => Zone.Stretch = value, nameof(Stretch)); }

    public bool ImageRequired { get => Zone.ImageRequired; set => Apply(() => Zone.ImageRequired = value, nameof(ImageRequired)); }

    // ---- barcode ----

    public BarcodeSymbology Symbology { get => Zone.Symbology; set => Apply(() => Zone.Symbology = value, nameof(Symbology), nameof(Label)); }

    public string WideRatioText
    {
        get => Zone.WideRatio.ToString("0.##", CultureInfo.InvariantCulture);
        set
        {
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double r))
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
            if (string.IsNullOrWhiteSpace(value))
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

    private FaceConfig Face() => Zone.Face ??= new FaceConfig { Family = "Arial" };

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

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

    private void SetLength(string text, Action<Length> set, params string[] properties)
    {
        if (Length.TryParse(text, out Length value, out string? error))
        {
            Apply(() => set(value), properties);
        }
        else
        {
            Error = error;
        }
    }

    private void SetOptionalLength(string text, Action<Length?> set, params string[] properties)
    {
        if (string.IsNullOrWhiteSpace(text))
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
