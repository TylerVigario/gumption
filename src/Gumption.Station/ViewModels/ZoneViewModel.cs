using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;
using Gumption.Rendering;
using Gumption.Typography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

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
/// <param name="readsLarder">Whether the station shown reads Larder's file, which says what of a statement is bold (D84).</param>
/// <param name="stock">The stock the design is on, which an element turned stays inside (D89).</param>
public sealed partial class ZoneViewModel(ZoneSpec zone, SiteFonts? fonts = null, Func<bool>? readsLarder = null, Func<StockSpec?>? stock = null) : ObservableObject
{
    /// <summary>Whether a drag or a nudge has moved it since it was last snapped.</summary>
    private bool _moved;

    /// <summary>Whether it is being dragged or nudged: moved, and not yet put down.</summary>
    public bool IsMoving => _moved;

    private FaceViewModel? _face;

    private FaceViewModel? _boldFace;

    public ZoneSpec Zone { get; } = zone;

    public event EventHandler? Changed;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial string? Error { get; set; }

    /// <summary>Set by the preview: the zone could not be drawn, and why.</summary>
    [ObservableProperty]
    public partial string? Problem { get; set; }

    /// <summary>Set by the preview: how wide a barcode's bars print on the station's printer.</summary>
    [ObservableProperty]
    public partial string? BarSize { get; set; }

    /// <summary>What the package's front asks of the element's letters, for the product shown (D79); empty when it asks nothing.</summary>
    [ObservableProperty]
    public partial string? LetterNote { get; set; }

    /// <summary>Set by the preview: the layout a panel from Larder prints in for the product shown (D85); empty for any other.</summary>
    [ObservableProperty]
    public partial string? PanelNote { get; set; }

    /// <summary>Set by the preview: why a register may not scan the barcode, though it prints (D34).</summary>
    [ObservableProperty]
    public partial string? BarcodeAdvice { get; set; }

    // ---- canvas geometry, in DIU ----

    public double X => Zone.X.ToDiu().Value;

    public double Y => Zone.Y.ToDiu().Value;

    public double W => Zone.Width.ToDiu().Value;

    public double H => Zone.Height.ToDiu().Value;

    public string Label => Zone.Type switch
    {
        ZoneType.Text => $"{Zone.Id}{(Zone.Regulated ? " (regulated)" : string.Empty)}",
        ZoneType.Barcode => $"{Zone.Id} [{BarcodeNames.Of(Zone.Symbology)}]",
        ZoneType.NutritionFacts => $"{Zone.Id} [Nutrition Facts]",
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
            if (!SetGeometry(X, Y, W, H, snap: true))
            {
                // Already on whole DIU: put down where it is.
                Changed?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    /// <summary>False if it is there already.</summary>
    private bool SetGeometry(double x, double y, double w, double h, bool snap)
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
            return false;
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
        return true;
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
        set => Edit(value, Type, () => ChangeType(value), [nameof(Type), nameof(Label), nameof(IsText), nameof(IsImage), nameof(IsBarcode), nameof(IsGs1), nameof(IsBox), nameof(IsNutritionFacts), nameof(Panel), nameof(Rotate), nameof(TurnNote), .. BoldNames]);
    }

    public bool IsText => Zone.Type == ZoneType.Text;

    public bool IsImage => Zone.Type == ZoneType.Image;

    public bool IsBarcode => Zone.Type == ZoneType.Barcode;

    public bool IsBox => Zone.Type == ZoneType.Box;

    public bool IsNutritionFacts => Zone.Type == ZoneType.NutritionFacts;

    private void ChangeType(ZoneType type)
    {
        Zone.Type = type;
        if (type is not (ZoneType.Text or ZoneType.Barcode))
        {
            Zone.Rotate = 0; // Nothing else turns, or has anywhere on the screen to turn it back.
        }

        if (type == ZoneType.Text && Zone.Face is null)
        {
            Zone.Face = NewFace();
            Zone.MinSize ??= Length.FromPoints(6);
            Zone.MaxSize ??= Length.FromPoints(24);
            Face.Refresh();
        }

        if (type == ZoneType.Barcode)
        {
            Zone.NarrowBar ??= RegisterBarcode.StartingBar;
            Zone.Text ??= "{itemNumber}";
        }

        if (type == ZoneType.NutritionFacts)
        {
            StartPanel(Zone);
            Face.Refresh();
            BoldFace.Refresh();
        }
    }

    /// <summary>
    /// What a Nutrition Facts element starts with: the field a facts table's panel is read
    /// from, and a face and its bold, Gumption's own, for the designer to change. A panel
    /// always prints bold (21 CFR 101.9(d)(1)(iv)), so its bold face is part of asking for
    /// one, as a text's is not (D21). Never its graphics: their thickness is the law's to
    /// leave and the design's to name (D22).
    /// </summary>
    internal static void StartPanel(ZoneSpec zone)
    {
        zone.Panel ??= "facts.panel";
        zone.Face ??= NewFace();
        zone.BoldFace ??= BoldOf(zone.Face);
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
        set => Edit(value.Replace("\r\n", "\n"), Text, () => Zone.Text = value.Replace("\r\n", "\n"), nameof(Text), nameof(HasBoldRun), nameof(ShowsBoldFace), nameof(BoldFaceNote), nameof(HasBoldFaceNote));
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

    public int Rotate
    {
        get => Zone.Rotate;
        set => Edit(value, Rotate, () => TurnTo(value),
            nameof(Rotate), nameof(TurnNote), nameof(X), nameof(Y), nameof(W), nameof(H), nameof(XText), nameof(YText), nameof(WidthText), nameof(HeightText));
    }

    /// <summary>
    /// Turns the element, and its box with it, about the middle of the box (D89): what fitted
    /// it upright fits it turned. One that would then stick out of the label is moved back in.
    /// </summary>
    private void TurnTo(int degrees)
    {
        bool quarter = (Zone.Rotate == 0) != (degrees == 0);
        Zone.Rotate = degrees;
        if (!quarter)
        {
            return;
        }

        (Length width, Length height) = (Zone.Width, Zone.Height);
        StockSpec? label = stock?.Invoke();
        Zone.X = Placed(Zone.X, width, height, label?.Width);
        Zone.Y = Placed(Zone.Y, height, width, label?.Height);
        (Zone.Width, Zone.Height) = (height, width);
    }

    /// <summary>Where a side that was <paramref name="was"/> long starts once it is <paramref name="now"/>, about the same middle and inside the label.</summary>
    private static Length Placed(Length at, Length was, Length now, Length? label)
    {
        double inches = at.Inches + ((was.Inches - now.Inches) / 2);
        if (label is { } edge)
        {
            inches = Math.Max(0, Math.Min(inches, edge.Inches - now.Inches));
        }

        return Length.FromInches(inches).In(at.Unit);
    }

    /// <summary>When to turn a barcode, or what comes of it; empty for a 2-D code, which reads the same any way up (D89).</summary>
    public string TurnNote =>
        !IsBarcode || Zone.Symbology is BarcodeSymbology.QrCode or BarcodeSymbology.DataMatrix or BarcodeSymbology.Gs1DataMatrix ? string.Empty
        : (Zone.Symbology == BarcodeSymbology.Gs1Code128, Zone.Rotate) switch
        {
            (true, 0) => string.Empty,
            (true, _) => "GS1 wants the bars on a case to stand upright, so this label goes on sideways. A label printer also prints them less sharply this way.",
            (_, 0) => "Turn it for a narrow jar or tube: bars that go around a tight curve cannot all face the scanner.",
            _ => "A label printer prints bars less sharply this way. If this one scans badly, print slower or less dark, or give it a wider narrow bar.",
        };

    public HorizontalAlign Align { get => Zone.Align; set => Edit(value, Align, () => Zone.Align = value, nameof(Align)); }

    public VerticalAlign VAlign { get => Zone.VAlign; set => Edit(value, VAlign, () => Zone.VAlign = value, nameof(VAlign)); }

    /// <summary>The face the text is set in.</summary>
    public FaceViewModel Face => _face ??= new FaceViewModel(() => Zone.Face, () => Zone.Face ??= NewFace(), Touched, bold: false, fonts);

    /// <summary>The face the text's bold runs print in, while the element has one (D21).</summary>
    public FaceViewModel BoldFace => _boldFace ??= new FaceViewModel(() => Zone.BoldFace, () => Zone.BoldFace ??= BoldOf(Zone.Face ??= NewFace()), Touched, bold: true, fonts);

    /// <summary>Whether the text has a bold run, <c>&lt;b&gt;...&lt;/b&gt;</c>.</summary>
    public bool HasBoldRun => Fields.BoldRuns.Uses(Zone.Text);

    public bool HasBoldFace => Zone.BoldFace is not null;

    public bool LacksBoldFace => Zone.BoldFace is null;

    /// <summary>Whether the text prints words that Larder's file may have in bold, at a station that reads one (D84).</summary>
    public bool MayBeBold => readsLarder?.Invoke() == true && Fields.StatementPlace.MayBeBold(Zone.Text);

    /// <summary>Whether the bold face's section shows: for text with a bold run, or that may have one, or with a bold face to remove.</summary>
    public bool ShowsBoldFace => IsText && (HasBoldRun || HasBoldFace || MayBeBold);

    /// <summary>What is missing or unused between the text's bold runs, or the panel, and the bold face, or empty.</summary>
    public string BoldFaceNote => (IsNutritionFacts, HasBoldRun, HasBoldFace) switch
    {
        (true, _, false) => "A panel's headings and main nutrients print bold (21 CFR 101.9(d)(1)(iv)), and there is no face to print them in, so a label with it is refused. Set one, then change it as needed.",
        (true, _, true) => string.Empty,
        (_, true, false) => "The text has a bold run and no face to print it in, so a label with it is refused. Set one, then change it as needed.",
        (_, false, false) when MayBeBold => "Larder says which words of a statement are bold, and there is no face to print them in, so a label with such a statement is refused. Set one, then change it as needed.",
        (_, false, true) when Fields.StatementPlace.MayBeBold(Zone.Text) => string.Empty,
        (_, false, true) => "Nothing in the text is bold, so this face is not used. Put <b> and </b> around what should print in it, or remove it.",
        _ => string.Empty,
    };

    public bool HasBoldFaceNote => BoldFaceNote.Length > 0;

    /// <summary>Shows the bold face's section, or hides it, as the station now shown needs.</summary>
    public void ShowBoldFaceAgain()
    {
        if (IsText && Fields.StatementPlace.MayBeBold(Zone.Text))
        {
            foreach (string name in BoldNames)
            {
                OnPropertyChanged(name);
            }
        }
    }

    /// <summary>
    /// Give the element a bold face: the face above, at weight Bold, for the designer to
    /// change. The designer's choice, made by asking for it; the file never takes one by
    /// default (D21).
    /// </summary>
    [RelayCommand]
    public void UseBoldFace()
    {
        Apply(() => Zone.BoldFace = BoldOf(Zone.Face ??= NewFace()), BoldNames);
        BoldFace.Refresh();
    }

    [RelayCommand]
    public void RemoveBoldFace()
    {
        Apply(() => Zone.BoldFace = null, BoldNames);
        BoldFace.Refresh();
    }

    private static readonly string[] BoldNames = [nameof(HasBoldFace), nameof(LacksBoldFace), nameof(ShowsBoldFace), nameof(BoldFaceNote), nameof(HasBoldFaceNote)];

    internal static FaceConfig BoldOf(FaceConfig face) => new() { Family = face.Family, Source = face.Source, Stretch = face.Stretch, Weight = "Bold" };

    /// <summary>After a face's edit: what follows from it here, and the preview.</summary>
    private void Touched()
    {
        Error = null;
        foreach (string p in BoldNames)
        {
            OnPropertyChanged(p);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    // ---- Nutrition Facts ----

    /// <summary>The product field the finished panel is read from, e.g. <c>facts.panel</c>.</summary>
    public string Panel { get => Zone.Panel ?? string.Empty; set => Edit(value, Panel, () => Zone.Panel = Blank(value)?.Trim(), nameof(Panel)); }

    /// <summary>The graphics the panel's rules are drawn with, by name; none until the designer chooses (D22).</summary>
    public string? PanelGraphics
    {
        get => Zone.PanelGraphics;
        set => Edit(value, PanelGraphics, () => Zone.PanelGraphics = value, nameof(PanelGraphics), nameof(PanelGraphicsNote), nameof(HasPanelGraphicsNote));
    }

    /// <summary>Why the panel is refused while it names no graphics, or empty.</summary>
    public string PanelGraphicsNote => Zone.PanelGraphics is null
        ? "The law sets no thickness for a panel's bars, hairlines and box, so the design names the graphics they are drawn with. Until it does, a label with the panel is refused."
        : string.Empty;

    public bool HasPanelGraphicsNote => PanelGraphicsNote.Length > 0;

    // ---- image ----

    public string Image { get => Zone.Image ?? string.Empty; set => Edit(value, Image, () => Zone.Image = Blank(value), nameof(Image)); }

    public ImageStretch Stretch { get => Zone.Stretch; set => Edit(value, Stretch, () => Zone.Stretch = value, nameof(Stretch)); }

    public bool ImageRequired { get => Zone.ImageRequired; set => Edit(value, ImageRequired, () => Zone.ImageRequired = value, nameof(ImageRequired)); }

    // ---- barcode ----

    public BarcodeSymbology Symbology { get => Zone.Symbology; set => Edit(value, Symbology, () => Zone.Symbology = value, nameof(Symbology), nameof(IsGs1), nameof(Label), nameof(TurnNote)); }

    /// <summary>Whether the data is GS1's fields, which may have a line each (D35).</summary>
    public bool IsGs1 => Gs1Barcode.Is(Zone);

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
