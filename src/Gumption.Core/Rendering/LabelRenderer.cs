using System.Collections.Concurrent;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Nutrition;
using Gumption.Typography;
using Gumption.Typography.Rules;

namespace Gumption.Rendering;

public enum ZoneStatus
{
    /// <summary>Drawn as configured.</summary>
    Drawn,

    /// <summary>Not drawn because its condition or its text was empty. Not a problem.</summary>
    Hidden,

    /// <summary>Would not fit at a legal or configured size. The label must not print.</summary>
    Refused,

    /// <summary>Something it needs is absent: an image file, a font. The label must not print.</summary>
    Missing,
}

/// <summary>What happened to one zone.</summary>
/// <param name="Words">All a Nutrition Facts panel says, where <paramref name="Text"/> sums it up.</param>
public sealed record ZoneOutcome(
    string ZoneId,
    ZoneType Type,
    ZoneStatus Status,
    string? Detail = null,
    string? Text = null,
    Points? Size = null,
    Points? Floor = null,
    bool Regulated = false,
    string? Words = null)
{
    /// <summary>The least height it could print in as it is wide, at the smallest type it may use (D67). Null where it was not measured.</summary>
    public Diu? NeedsHeight { get; init; }

    /// <summary>The same of its width, for text on one line, and for text turned on its side, whose lines stack across the label.</summary>
    public Diu? NeedsWidth { get; init; }

    /// <summary>What is worth a look in an element that printed, for the preflight (<see cref="Preflight.Findings"/>). Null for nothing.</summary>
    public string? Advice { get; init; }
}

/// <summary>A rendered label, or the reasons it cannot be printed.</summary>
public sealed class LabelRender
{
    internal LabelRender(
        StationProfile station,
        TemplateSpec template,
        Product product,
        DateTime packDate,
        IReadOnlyDictionary<string, string>? answers,
        MonoBitmap? bitmap,
        IReadOnlyList<ZoneOutcome> zones,
        IReadOnlyList<string> warnings)
    {
        Station = station;
        Template = template;
        Product = product;
        PackDate = packDate;
        Answers = answers;
        Bitmap = bitmap;
        Zones = zones;
        Warnings = warnings;
        Holds =
        [
            .. product.Holds,
            .. StatementPlace.Refusals(template, product, zones),
            .. Approval.Refusal(new FieldContext(product, station, template, packDate) { Answers = answers }) is { } unapproved ? [unapproved] : Array.Empty<string>(),
        ];
    }

    public StationProfile Station { get; }

    public TemplateSpec Template { get; }

    /// <summary>The product as this label has it: with Larder's words, at a station that reads its file (D84).</summary>
    public Product Product { get; }

    /// <summary>The day the label says its food was packed.</summary>
    public DateTime PackDate { get; }

    /// <summary>What staff entered for the questions the design asks (D26), by question; null where no one was asked.</summary>
    public IReadOnlyDictionary<string, string>? Answers { get; }

    /// <summary>Which label of its print this is, for a design that numbers them (D41); null otherwise.</summary>
    public LabelNumber? Number { get; internal init; }

    public int Dpi => Station.Printer.Dpi;

    /// <summary>The label in reading orientation, before any rotation for the printer. Null when only fitting was asked for.</summary>
    public MonoBitmap? Bitmap { get; }

    public IReadOnlyList<ZoneOutcome> Zones { get; }

    /// <summary>Things worth knowing that do not stop the print, e.g. a fallback face.</summary>
    public IReadOnlyList<string> Warnings { get; }

    /// <summary>
    /// What stops the label whatever its elements do: what holds the product
    /// (<see cref="Product.Holds"/>), a statement the design has no place for
    /// (<see cref="StatementPlace"/>), and statements nobody has approved (<see cref="Approval"/>).
    /// </summary>
    public IReadOnlyList<string> Holds { get; }

    /// <summary>Every zone drew, and nothing holds the label.</summary>
    public bool Printable => Holds.Count == 0 && Zones.All(z => z.Status is ZoneStatus.Drawn or ZoneStatus.Hidden);

    public IEnumerable<ZoneOutcome> Problems => Zones.Where(z => z.Status is ZoneStatus.Refused or ZoneStatus.Missing);

    /// <summary>
    /// What the label says, from the top down and the left across, for whoever cannot see it
    /// (D55): the words and figures as they print, a barcode's data, and which pictures.
    /// </summary>
    public string Words => string.Join(' ', Template.Zones
        .Zip(Zones)
        .Where(z => z.Second.Status == ZoneStatus.Drawn && z.First.Type != ZoneType.Box)
        .OrderBy(z => z.First.Y.ToDiu().Value)
        .ThenBy(z => z.First.X.ToDiu().Value)
        .Select(z => Sentence(z.First.Type switch
        {
            ZoneType.Image => $"Picture: {z.First.Id}",
            ZoneType.Barcode => $"Barcode {z.Second.Text}",
            _ => z.Second.Words ?? z.Second.Text ?? string.Empty,
        })));

    /// <summary>On one line, and ended, or two elements would be read as one.</summary>
    internal static string Sentence(string words)
    {
        string line = string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return line.Length > 0 && line[^1] is not ('.' or '!' or '?' or ':' or ';' or ',') ? $"{line}." : line;
    }

    /// <summary>
    /// What stops the label printing, said once: what holds it, else the first
    /// element that cannot be drawn. Null when it prints.
    /// </summary>
    public string? WhyNotPrintable => Printable
        ? null
        : Holds.FirstOrDefault() ?? Problems.Select(p => $"{p.ZoneId}: {p.Detail}").FirstOrDefault();
}

/// <summary>Picks a product's template: its own code if a template claims it, else the station's default.</summary>
public static class TemplateSelection
{
    public static TemplateSpec For(LabelConfig config, StationProfile station, Product product) =>
        Find(config, station, product)
            ?? throw new InvalidOperationException($"station {station.Id} names template \"{station.Template}\", which does not exist");

    /// <summary>As <see cref="For"/>, or null where the station names no design there is, as one being set up may not.</summary>
    public static TemplateSpec? Find(LabelConfig config, StationProfile station, Product product)
    {
        string code = product.TemplateCode;
        return code.Length > 0 && station.TemplateCodes.TryGetValue(code, out string? id) && config.FindTemplate(id) is { } match
            ? match
            : config.FindTemplate(station.Template);
    }
}

/// <summary>
/// Draws a label: configuration plus product, to printer dots.
/// </summary>
/// <remarks>
/// <para>
/// WPF renders at the printer's resolution directly -- a <see cref="RenderTargetBitmap"/>
/// at the station's dpi, so the 96-to-305 scale factor is applied by WPF once and is
/// not a number anyone has to get right by hand. Text and edges are aliased so the
/// result is already black and white; the threshold only settles the image pixels.
/// </para>
/// <para>
/// <b>Regulated zones are fitted by <see cref="TextFitter"/></b> from the legal floor up,
/// with the floor rounded up to whole dots at the station's resolution. If the text
/// does not fit, the zone is <see cref="ZoneStatus.Refused"/> and the label is not
/// printable. Nothing here shrinks below the floor.
/// </para>
/// </remarks>
public sealed class LabelRenderer
{
    /// <summary>Why a text element did not print: everything it names is empty, so it hides itself.</summary>
    public const string EmptyText = "text is empty";

    private static readonly CultureInfo TextCulture = CultureInfo.InvariantCulture;

    /// <summary>
    /// Why an element whose text holds a character its data could not read is refused: a byte
    /// that is not text in the file's encoding, or a workbook's cell whose value cannot be told.
    /// </summary>
    private const string Unreadable =
        "holds \uFFFD, where its data could not be read: the list's problems say which line or cell, and what to do";

    private readonly LabelConfig _config;
    private readonly Dictionary<FaceConfig, ResolvedFace?> _faces = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, (BitmapSource? Image, string? Problem)> _images = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public LabelRenderer(LabelConfig config) => _config = config;

    /// <summary>
    /// Render <paramref name="product"/>. With <paramref name="rasterize"/> false only
    /// the fitting runs -- every refusal is still found, no bitmap is made. That is
    /// what the preflight report uses. Without <paramref name="answers"/> no one has been
    /// asked what the design asks (<see cref="CounterQuestions"/>), and it is left empty; with
    /// them, a required one missing refuses its element. Without <paramref name="number"/> a
    /// design that numbers its labels shows the longest number there is (<see cref="LabelNumbers.Longest"/>).
    /// </summary>
    public LabelRender Render(
        StationProfile station,
        TemplateSpec template,
        Product product,
        DateTime packDate,
        bool rasterize = true,
        IReadOnlyDictionary<string, string>? answers = null,
        LabelNumber? number = null)
    {
        product = LarderLabel.For(product, template, packDate, answers);
        lock (_gate)
        {
            return Sta.Run(() => RenderCore(station, template, product, packDate, rasterize, answers, number));
        }
    }

    private LabelRender RenderCore(StationProfile station, TemplateSpec template, Product product, DateTime packDate, bool rasterize, IReadOnlyDictionary<string, string>? answers, LabelNumber? number)
    {
        int dpi = station.Printer.Dpi;
        var context = new FieldContext(product, station, template, packDate) { Answers = answers, Number = number };
        var outcomes = new List<ZoneOutcome>(template.Zones.Count);
        var warnings = new List<string>();
        var barcodes = new List<(ZoneSpec Zone, string Data, string Message)>();

        (Length calX, Length calY) = station.Printer.OffsetFor(template.Stock.Id);
        double offsetX = calX.ToDiu().Value;
        double offsetY = calY.ToDiu().Value;

        var visual = new DrawingVisual();
        TextOptions.SetTextFormattingMode(visual, TextFormattingMode.Ideal);
        TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Aliased);
        RenderOptions.SetEdgeMode(visual, EdgeMode.Aliased);
        RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);

        double stockW = template.Stock.Width.ToDiu().Value;
        double stockH = template.Stock.Height.ToDiu().Value;

        Points? statement = StatementSize(template, context, dpi, offsetX, offsetY);

        using (DrawingContext dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, stockW, stockH));

            foreach (ZoneSpec zone in template.Zones)
            {
                // A placeholder the design cannot write for this product refuses its zone,
                // as a text that does not fit does, rather than stopping the whole label.
                try
                {
                    if (IngredientList.Refusal(zone, context) is { } unlisted)
                    {
                        outcomes.Add(new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, unlisted, Regulated: zone.Regulated));
                        continue;
                    }

                    if (!FieldFormatter.IsTruthy(zone.When, context))
                    {
                        outcomes.Add(new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Hidden, (zone.Type == ZoneType.NutritionFacts ? NotNeeded(context.Product) : null) ?? "condition is false"));
                        continue;
                    }

                    if (Unfinished(zone) is { } wanting)
                    {
                        outcomes.Add(new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, wanting, Regulated: zone.Regulated));
                        continue;
                    }

                    Rect box = BoxOf(zone, offsetX, offsetY);

                    switch (zone.Type)
                    {
                        case ZoneType.Text:
                            outcomes.Add(DrawText(dc, zone, box, context, dpi, warnings,
                                AllergenStatement.Prints(zone, AllergenStatement.IngredientsField, product) ? statement : null));
                            break;
                        case ZoneType.Image:
                            outcomes.Add(DrawImage(dc, zone, box));
                            break;
                        case ZoneType.Box:
                            outcomes.Add(DrawBox(dc, zone, box));
                            break;
                        case ZoneType.NutritionFacts:
                            outcomes.Add(DrawPanel(dc, zone, box, context, dpi, warnings));
                            break;
                        case ZoneType.Barcode:
                            // Part of a barcode's data is not a barcode to check.
                            if (answers is null && CounterQuestions.In(zone.Text).Any())
                            {
                                outcomes.Add(new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Hidden, "asked for at the counter"));
                                break;
                            }

                            bool gs1 = Gs1Barcode.Is(zone) && !BarcodePrice.In(zone.Text);
                            IReadOnlyList<Gs1Element> elements = gs1 ? Gs1Barcode.Elements(zone, context) : [];
                            string data = gs1 ? string.Concat(elements) : FieldFormatter.Expand(zone.Text ?? string.Empty, context);
                            if (data.Length == 0)
                            {
                                outcomes.Add(new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Hidden, "no data"));
                            }
                            else if (BarcodePrice.Refusal(zone, data) is { } price)
                            {
                                outcomes.Add(new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, price, data));
                            }
                            else
                            {
                                barcodes.Add((zone, data, gs1 ? Gs1Barcode.Message(elements) : data));
                                outcomes.Add(new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Drawn, Text: data)); // checked below
                            }

                            break;
                    }
                }
                catch (FieldFormatException ex)
                {
                    outcomes.Add(new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, ex.Message, Regulated: zone.Regulated));
                }
            }
        }

        MonoBitmap? bitmap = null;
        int pixelW = template.Stock.Width.ToDots(dpi);
        int pixelH = template.Stock.Height.ToDots(dpi);

        if (rasterize)
        {
            var target = new RenderTargetBitmap(pixelW, pixelH, dpi, dpi, PixelFormats.Pbgra32);
            target.Render(visual);
            byte[] pixels = new byte[pixelW * pixelH * 4];
            target.CopyPixels(pixels, pixelW * 4, 0);
            bitmap = MonoBitmap.FromPbgra32(pixels, pixelW, pixelH);
        }

        foreach ((ZoneSpec zone, string data, string message) in barcodes)
        {
            int index = outcomes.FindIndex(o => o.ZoneId == zone.Id);
            int zoneX = (zone.X + calX).ToDots(dpi);
            int zoneY = (zone.Y + calY).ToDots(dpi);
            outcomes[index] = data.Contains(TextEncodings.Unreadable)
                ? new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, Unreadable, data)
                : Barcodes.Draw(bitmap, zone, data, message, zoneX, zoneY, zone.Width.ToDots(dpi), zone.Height.ToDots(dpi), dpi);
        }

        return new LabelRender(station, template, product, packDate, answers, bitmap, outcomes, warnings) { Number = number };
    }

    private static Rect BoxOf(ZoneSpec zone, double offsetX, double offsetY) => new(
        zone.X.ToDiu().Value + offsetX,
        zone.Y.ToDiu().Value + offsetY,
        zone.Width.ToDiu().Value,
        zone.Height.ToDiu().Value);

    /// <summary>
    /// The type size of the label's "Contains" statement, which the ingredient list may not
    /// exceed (21 U.S.C. 343(w)(1)(A), D36). Null where nothing is to be held to it: no such
    /// statement, or one that shares its element, and so its size, with the ingredients.
    /// </summary>
    private Points? StatementSize(TemplateSpec template, FieldContext context, int dpi, double offsetX, double offsetY)
    {
        ZoneSpec[] statements = [.. template.Zones.Where(z => AllergenStatement.IsStatement(z, context.Product))];
        if (statements.Length == 0
            || statements.Any(z => AllergenStatement.Prints(z, AllergenStatement.IngredientsField, context.Product))
            || !template.Zones.Any(z => AllergenStatement.Prints(z, AllergenStatement.IngredientsField, context.Product)))
        {
            return null;
        }

        // Fitted here, ahead of the label, because the list may be drawn first.
        Points? largest = null;
        using DrawingContext nowhere = new DrawingVisual().RenderOpen();
        foreach (ZoneSpec zone in statements)
        {
            try
            {
                if (FieldFormatter.IsTruthy(zone.When, context)
                    && DrawText(nowhere, zone, BoxOf(zone, offsetX, offsetY), context, dpi, [], null) is { Status: ZoneStatus.Drawn, Size: { } size }
                    && !(largest?.Value >= size.Value))
                {
                    largest = size;
                }
            }
            catch (FieldFormatException)
            {
                // Said when the element itself is drawn.
            }
        }

        return largest;
    }

    /// <summary>
    /// What an element still lacks to be drawn at all, and what to give it; null when nothing.
    /// No station loads such a design, but the Design screen shows one while it is made, and
    /// the rest of the label can be seen meanwhile. A Nutrition Facts element says its own.
    /// </summary>
    public static string? Unfinished(ZoneSpec zone) => zone.Type switch
    {
        ZoneType.Text when zone.Face is null => "no font: choose the one it prints in",
        ZoneType.Text when !zone.Regulated && zone.Size is null && zone.MinSize is null =>
            "no type size: give a fixed size, or the smallest it may be fitted at",
        ZoneType.Image when string.IsNullOrWhiteSpace(zone.Image) => "no picture: choose the image file",
        ZoneType.Barcode when zone.NarrowBar is null => "no narrow bar width: give one, such as 0.01in",
        _ => null,
    };

    /// <param name="limit">The largest type this element may have; it is refused where it cannot be that small.</param>
    private ZoneOutcome DrawText(DrawingContext dc, ZoneSpec zone, Rect box, FieldContext context, int dpi, List<string> warnings, Points? limit)
    {
        if (NetQuantity.Refusal(zone.Text, context) is { } netQuantity)
        {
            return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, netQuantity, Regulated: zone.Regulated);
        }

        if (DateLabelWords.Refusal(zone, context) is { } dateWords)
        {
            return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, dateWords, Regulated: zone.Regulated);
        }

        (string text, IReadOnlyList<TextSpan> bold) = BoldRuns.Split(FieldFormatter.ExpandText(zone.Text ?? string.Empty, context));
        if (text.Contains(TextEncodings.Unreadable))
        {
            return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, Unreadable, text, Regulated: zone.Regulated);
        }

        if (text.Length == 0)
        {
            return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Hidden, EmptyText, Regulated: zone.Regulated);
        }

        ResolvedFace? face = Face(zone.Face!);
        if (face is null || (zone.Regulated && (!face.Measurable || face.UsedFallback)))
        {
            return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Missing,
                face?.Unmeasurable ?? face?.Note ?? "the face could not be built", text, Regulated: zone.Regulated);
        }

        if (face.Note is not null)
        {
            warnings.Add($"{zone.Id}: {face.Note}");
        }

        Emphasis? emphasis = null;
        FaceMetrics? boldMetrics = null;
        if (bold.Count > 0)
        {
            if (zone.BoldFace is null)
            {
                return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused,
                    $"the text has a bold run and no face to print it in: give the element a bold face, as its face is given", text, Regulated: zone.Regulated);
            }

            ResolvedFace? boldFace = Face(zone.BoldFace);
            if (boldFace is null || (zone.Regulated && (!boldFace.Measurable || boldFace.UsedFallback)))
            {
                return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Missing,
                    $"bold face: {boldFace?.Unmeasurable ?? boldFace?.Note ?? "the face could not be built"}", text, Regulated: zone.Regulated);
            }

            if (boldFace.Note is not null)
            {
                warnings.Add($"{zone.Id}: bold face: {boldFace.Note}");
            }

            emphasis = new Emphasis(boldFace.Spec, bold);
            boldMetrics = boldFace.Metrics;
        }

        TextAlignment alignment = zone.Align switch
        {
            HorizontalAlign.Center => TextAlignment.Center,
            HorizontalAlign.Right => TextAlignment.Right,
            _ => TextAlignment.Left,
        };

        if (zone.Regulated)
        {
            return DrawRegulated(dc, zone, box, text, face, emphasis, boldMetrics, alignment, context, dpi, limit);
        }

        if (zone.Rotate == 0)
        {
            return DrawUnregulated(dc, zone, box, text, face, emphasis, alignment, limit);
        }

        // Fit to the box as the reader sees it -- width and height swapped -- then turn it
        // about the zone's centre.
        var upright = new Rect(-box.Height / 2, -box.Width / 2, box.Height, box.Width);
        dc.PushTransform(new TranslateTransform(box.X + (box.Width / 2), box.Y + (box.Height / 2)));
        dc.PushTransform(new RotateTransform(zone.Rotate));
        try
        {
            ZoneOutcome turned = DrawUnregulated(dc, zone, upright, text, face, emphasis, alignment, limit);
            return turned with { NeedsHeight = turned.NeedsWidth, NeedsWidth = turned.NeedsHeight };
        }
        finally
        {
            dc.Pop();
            dc.Pop();
        }
    }

    private static ZoneOutcome DrawRegulated(
        DrawingContext dc, ZoneSpec zone, Rect box, string text, ResolvedFace face, Emphasis? emphasis, FaceMetrics? boldMetrics,
        TextAlignment alignment, FieldContext context, int dpi, Points? limit)
    {
        if (LetterMinimum.For(zone, context.Template, context.Product, out string? unreadable) is not { } minimum)
        {
            return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, unreadable, text, Regulated: true);
        }

        // The floor in whole printer dots, raised where the face's hinting would draw its
        // letter a row short of it (DrawnLetter). Text in two faces takes the higher of their
        // floors, each for the case of its own letters, so every letter reaches the height (D21).
        var parts = new List<(FaceMetrics Metrics, string Letters)> { (face.Metrics!, emphasis?.Outside(text) ?? text) };
        if (emphasis is not null)
        {
            parts.Add((boldMetrics!, emphasis.Inside(text)));
        }

        Points floor = new(0);
        foreach ((FaceMetrics metrics, string letters) in parts.Where(p => emphasis is null || !string.IsNullOrWhiteSpace(p.Letters)))
        {
            if (TextFitter.Rejects(metrics) is { } rejected)
            {
                return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, rejected.Reason, text, Regulated: true);
            }

            LetterCase letterCase = ComplianceRule.LetterCaseOf(letters);
            Points letterHeight = ComplianceRule.LetterHeightAsDrawn(metrics, letterCase, minimum.Height, dpi);
            Points least = ComplianceRule.MinimumPointSize(metrics, letterCase, letterHeight);
            floor = least.Value > floor.Value ? least : floor;
        }

        if (floor.Value > limit?.Value)
        {
            return OverLimit(zone, text, floor, limit.Value);
        }

        var fitter = new TextFitter { MaximumSize = Least(zone.MaxSize?.ToPoints() ?? new Points(72), limit) };
        FitResult result = fitter.FitFrom(text, face.Metrics!.Face, emphasis, new Diu(box.Width), new Diu(box.Height), floor);

        switch (result)
        {
            case FitResult.Fitted fitted:
                FormattedText ft = Format(text, face.Spec.Typeface, fitted.Size, box.Width, alignment, emphasis);
                dc.DrawText(ft, new Point(box.X, VerticalOrigin(zone.VAlign, box, ft.Height)));
                return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Drawn, null, text, fitted.Size, fitted.Floor, Regulated: true) { NeedsHeight = fitted.HeightAtFloor };

            case FitResult.Refused refused:
                return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused,
                    $"{refused.Reason} Needs {refused.RequiredHeight.ToInches():0.000}\" of {refused.AvailableHeight.ToInches():0.000}\" " +
                    $"({refused.Overflow:0.00}x).{Because(minimum)}",
                    text, null, refused.Floor, Regulated: true) { NeedsHeight = refused.RequiredHeight };

            case FitResult.FaceRejected rejected:
                return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Refused, rejected.Reason, text, Regulated: true);

            default:
                throw new InvalidOperationException($"unexpected fit result {result}");
        }
    }

    private static Points Least(Points size, Points? limit) => limit is { } most && most.Value < size.Value ? most : size;

    /// <summary>Why a net quantity's letters are as tall as they are, where its package's front is why: the box may be tall enough for smaller ones.</summary>
    private static string Because(LetterMinimum minimum) => minimum.Front is { } front
        ? $" The package's front, {front.Description}, needs letters at least {LetterMinimum.FractionOn(front)}\" tall (21 CFR 101.7(i))."
        : string.Empty;

    private static ZoneOutcome OverLimit(ZoneSpec zone, string text, Points size, Points limit) =>
        new(zone.Id, zone.Type, ZoneStatus.Refused,
            $"the \"Contains\" statement would be smaller than the ingredients, which it may not be; they would print at {size} or more and it at {limit} " +
            $"({AllergenRules.Us.TypeSize.Cite}): give the statement more room or larger type, or print both in one element",
            text, size, Regulated: zone.Regulated);

    private static ZoneOutcome DrawUnregulated(
        DrawingContext dc, ZoneSpec zone, Rect box, string text, ResolvedFace face, Emphasis? emphasis, TextAlignment alignment, Points? limit)
    {
        Typeface typeface = face.Spec.Typeface;
        double? maxWidth = zone.Wrap ? box.Width : null;

        FormattedText Probe(Points size) => Format(text, typeface, size, maxWidth, TextAlignment.Left, emphasis);
        bool Holds(FormattedText probe) => probe.Height <= box.Height + Slack(zone) && (zone.Wrap || probe.Width <= box.Width + Slack(zone));
        bool Fits(Points size) => Holds(Probe(size));

        Points smallest = (zone.Size ?? zone.MinSize)!.Value.ToPoints();
        if (smallest.Value > limit?.Value)
        {
            return OverLimit(zone, text, smallest, limit.Value);
        }

        FormattedText least = Probe(smallest);
        ZoneOutcome Said(ZoneStatus status, string? detail, Points size) => new(zone.Id, zone.Type, status, detail, text, size)
        {
            NeedsHeight = new Diu(least.Height),
            NeedsWidth = zone.Wrap ? null : new Diu(least.Width),
        };

        Points chosen;
        if (zone.Size is { } fixedSize)
        {
            chosen = fixedSize.ToPoints();
            if (!Holds(least))
            {
                return Said(ZoneStatus.Refused, $"does not fit at its fixed size of {chosen}", chosen);
            }
        }
        else
        {
            Points min = zone.MinSize!.Value.ToPoints();
            Points max = Least(zone.MaxSize?.ToPoints() ?? new Points(72), limit);
            if (!Holds(least))
            {
                return Said(ZoneStatus.Refused, $"does not fit even at its minimum of {min}", min);
            }

            double lo = min.Value;
            double hi = max.Value;
            if (Fits(max))
            {
                lo = hi;
            }

            while (hi - lo > 0.1)
            {
                double mid = (lo + hi) / 2;
                if (Fits(new Points(mid)))
                {
                    lo = mid;
                }
                else
                {
                    hi = mid;
                }
            }

            chosen = new Points(Math.Floor(lo * 10) / 10);
            if (chosen.Value < min.Value)
            {
                chosen = min;
            }
        }

        FormattedText ft = Format(text, typeface, chosen, maxWidth ?? box.Width, alignment, emphasis);
        if (!zone.Wrap)
        {
            // A single line: keep it on one line by giving it room, and place it by hand.
            ft = Format(text, typeface, chosen, null, TextAlignment.Left, emphasis);
            double x = zone.Align switch
            {
                HorizontalAlign.Center => box.X + ((box.Width - ft.Width) / 2),
                HorizontalAlign.Right => box.Right - ft.Width,
                _ => box.X,
            };
            dc.DrawText(ft, new Point(x, VerticalOrigin(zone.VAlign, box, ft.Height)));
        }
        else
        {
            dc.DrawText(ft, new Point(box.X, VerticalOrigin(zone.VAlign, box, ft.Height)));
        }

        return Said(ZoneStatus.Drawn, null, chosen);
    }

    /// <summary>
    /// How far past its box an element may measure and still fit, in DIU: a hundredth, for the
    /// rounding of a measure, and none for regulated text.
    /// </summary>
    internal static double Slack(ZoneSpec zone) => zone.Regulated && zone.Type == ZoneType.Text ? 0 : 0.01;

    /// <summary>Why a product at a station that reads Larder's file prints no panel, where the file says it needs none.</summary>
    private static string? NotNeeded(Product product) =>
        product.OfLarder?.Panel is { IsNotNeeded: true } none ? $"Larder's file says this package needs no panel: {none.Says}" : null;

    /// <summary>
    /// A Nutrition Facts panel, from the product's finished panel (D22). Regulated throughout:
    /// both faces are measured, and a panel that does not fit is refused, never shrunk.
    /// </summary>
    private ZoneOutcome DrawPanel(DrawingContext dc, ZoneSpec zone, Rect box, FieldContext context, int dpi, List<string> warnings)
    {
        ZoneOutcome Refused(string reason, string? text = null) =>
            new(zone.Id, zone.Type, ZoneStatus.Refused, reason, text, Regulated: true);

        // Larder's panel has its words and figures, and no layout: that is chosen below (D85).
        LarderNutritionFacts? larder = null;
        string json = string.Empty;
        if (context.Product.OfLarder is { } label)
        {
            if (NotNeeded(context.Product) is { } none)
            {
                return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Hidden, none, Regulated: true);
            }

            if (label.Panel is not { IsReady: true, Panel: { } words })
            {
                // Why is among the product's holds, which stop the label, and is not said twice.
                const string None = "Larder's file has no Nutrition Facts panel to print here";
                return context.Product.Holds.Count > 0 ? new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Hidden, None, Regulated: true) : Refused(None);
            }

            larder = words;
        }
        else
        {
            string field = zone.Panel ?? string.Empty;
            json = field.Length == 0 ? string.Empty : context.Product.Get(field);
            if (json.Trim().Length == 0)
            {
                return Refused(field.Length == 0
                    ? "the element names no product field holding the panel: give panel, e.g. \"facts.panel\""
                    : $"the product has no Nutrition Facts panel in {field}: give it one, or hide the element with a condition for products that need none");
            }
        }

        if (zone.PanelGraphics is null)
        {
            return Refused($"the element names no graphics for the panel's rules, which the law leaves to the design: name \"{PanelGraphicsNames.AppendixB}\", Appendix B's");
        }

        if (!PanelGraphicsNames.All.Contains(zone.PanelGraphics, StringComparer.Ordinal))
        {
            return Refused($"\"{zone.PanelGraphics}\" is not graphics Gumption draws a panel with; use {string.Join(" or ", PanelGraphicsNames.All.Select(n => $"\"{n}\""))}");
        }

        NutritionPanel? panel = null;
        if (larder is null)
        {
            panel = NutritionPanel.Parse(json, out string? unreadable);
            if (panel is null)
            {
                return Refused(unreadable!);
            }

            if (panel.Problem() is { } problem)
            {
                return Refused(problem, panel.Heading);
            }
        }

        if (PanelPackage.Of(context.Template, context.Product, out string? unmeasured) is not { } package)
        {
            return Refused(unmeasured!);
        }

        string? heading = panel?.Heading ?? larder?.Headings.Title;

        var faces = new List<ResolvedFace>();
        foreach ((string name, FaceConfig? config) in new[] { ("face", zone.Face), ("bold face", zone.BoldFace) })
        {
            if (config is null)
            {
                return Refused($"the element has no {name}: a panel prints in a face and its bold, given as any element's are");
            }

            ResolvedFace? resolved = Face(config);
            if (resolved is null || !resolved.Measurable || resolved.UsedFallback)
            {
                return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Missing,
                    $"{name}: {resolved?.Unmeasurable ?? resolved?.Note ?? "the face could not be built"}", heading, Regulated: true);
            }

            if (TextFitter.Rejects(resolved.Metrics!) is { } rejected)
            {
                return Refused($"{name}: {rejected.Reason}", heading);
            }

            if (resolved.Note is not null)
            {
                warnings.Add($"{zone.Id}: {name}: {resolved.Note}");
            }

            faces.Add(resolved);
        }

        PanelGraphicsRules graphics = RulePack.UsFda.NutritionFacts.AppendixB;
        PanelDrawer.Layout? layout;
        string? refusal, advice;
        double? height;
        if (larder is null)
        {
            (layout, refusal) = PanelDrawer.Lay(panel!, faces[0].Metrics!, faces[1].Metrics!, box, dpi, graphics, out height);
            advice = package.Misuse(panel!.Display);
        }
        else
        {
            var stock = new Size(context.Template.Stock.Width.ToDiu().Value, context.Template.Stock.Height.ToDiu().Value);
            (panel, layout, refusal, height, advice) = new PanelChoice(faces[0].Metrics!, faces[1].Metrics!, dpi, graphics).For(larder, package, box, stock);
        }

        Diu? needs = height is { } tall ? new Diu(tall) : null;
        if (layout is null)
        {
            return Refused(refusal!, heading) with { NeedsHeight = needs };
        }

        foreach (Rect rule in layout.Rules)
        {
            dc.DrawRectangle(Brushes.Black, null, rule);
        }

        foreach ((FormattedText text, Point origin) in layout.Texts)
        {
            dc.DrawText(text, origin);
        }

        string columns = panel!.Columns is { Count: > 0 } c ? $", in {c.Count} columns ({string.Join(", ", c.Select(column => column.Heading))})" : string.Empty;
        string chosen = larder is null ? string.Empty : $", in {PanelDisplays.NameOf(panel.Display!)}";
        string summary = $"{panel.Heading}{chosen}: {panel.Nutrients.Count} nutrients, {panel.VitaminsAndMinerals.Count} vitamins and minerals{columns}";
        return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Drawn, null, summary, layout.SmallestSize, layout.SmallestFloor, Regulated: true, Words: PanelDrawer.Words(layout)) { NeedsHeight = needs, Advice = advice };
    }

    private ZoneOutcome DrawImage(DrawingContext dc, ZoneSpec zone, Rect box)
    {
        (BitmapSource? image, string? problem) = Image(zone.Image!);
        if (image is null)
        {
            return zone.ImageRequired
                ? new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Missing, $"image {problem}")
                : new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Hidden, $"optional image {problem}");
        }

        Rect target = box;
        if (zone.Stretch == ImageStretch.Uniform)
        {
            double scale = Math.Min(box.Width / image.PixelWidth, box.Height / image.PixelHeight);
            double w = image.PixelWidth * scale;
            double h = image.PixelHeight * scale;
            target = new Rect(box.X + ((box.Width - w) / 2), box.Y + ((box.Height - h) / 2), w, h);
        }

        dc.DrawImage(image, target);
        return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Drawn);
    }

    private static ZoneOutcome DrawBox(DrawingContext dc, ZoneSpec zone, Rect box)
    {
        if (zone.Stroke is { } stroke)
        {
            double t = stroke.ToDiu().Value;
            var inset = new Rect(box.X + (t / 2), box.Y + (t / 2), Math.Max(0, box.Width - t), Math.Max(0, box.Height - t));
            dc.DrawRectangle(null, new Pen(Brushes.Black, t), inset);
        }
        else
        {
            dc.DrawRectangle(Brushes.Black, null, box);
        }

        return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Drawn);
    }

    private static FormattedText Format(string text, Typeface typeface, Points size, double? maxWidth, TextAlignment alignment, Emphasis? emphasis = null)
    {
        // pixelsPerDip 1.0 and Ideal formatting, exactly as TextFitter measures, so a
        // size that was measured to fit is the size that is drawn.
        var ft = new FormattedText(text, TextCulture, FlowDirection.LeftToRight, typeface, size.ToDiu().Value, Brushes.Black, 1.0)
        {
            TextAlignment = alignment,
            Trimming = TextTrimming.None,
        };

        if (maxWidth is { } w)
        {
            ft.MaxTextWidth = w;
        }

        emphasis?.ApplyTo(ft);
        return ft;
    }

    private static double VerticalOrigin(VerticalAlign align, Rect box, double height) => align switch
    {
        VerticalAlign.Center => box.Y + ((box.Height - height) / 2),
        VerticalAlign.Bottom => box.Bottom - height,
        _ => box.Y,
    };

    private ResolvedFace? Face(FaceConfig config)
    {
        if (!_faces.TryGetValue(config, out ResolvedFace? face))
        {
            face = FaceResolver.Resolve(config, _config.SiteFonts, out _);
            _faces[config] = face;
        }

        return face;
    }

    private (BitmapSource? Image, string? Problem) Image(string path)
    {
        string full = _config.ResolvePath(path);
        if (!_images.TryGetValue(full, out (BitmapSource? Image, string? Problem) loaded))
        {
            BitmapSource? image = ImageFile.TryLoad(full, out string? problem);
            loaded = (image, problem);
            _images[full] = loaded;
        }

        return loaded;
    }
}

/// <summary>
/// Runs WPF work on a single-threaded apartment, whatever thread asks, on threads kept for it.
/// </summary>
/// <remarks>
/// WPF registers two window classes on each thread that draws, and a thread that ends leaves
/// them registered until the program does. Their names come from one table of 16,384 that
/// every program in the Windows session shares, so a thread for each label would fill it in
/// some 8,000 (D88). A kept thread has to go on answering Windows, since one of its windows is
/// sent what is sent to all.
/// </remarks>
internal static class Sta
{
    private static readonly ConcurrentBag<Dispatcher> Idle = [];

    public static T Run<T>(Func<T> work)
    {
        if (Thread.CurrentThread.GetApartmentState() == ApartmentState.STA)
        {
            return work();
        }

        // One each for as many as draw at once, so none waits for another.
        Dispatcher thread = Idle.TryTake(out Dispatcher? kept) ? kept : Start();
        try
        {
            return thread.Invoke(work, DispatcherPriority.Send);
        }
        finally
        {
            Idle.Add(thread);
        }
    }

    private static Dispatcher Start()
    {
        var started = new TaskCompletionSource<Dispatcher>();
        var thread = new Thread(() =>
        {
            try
            {
                started.SetResult(Dispatcher.CurrentDispatcher);
            }
            catch (Exception ex)
            {
                started.SetException(ex);
                return;
            }

            Dispatcher.Run();
        })
        {
            IsBackground = true,
            Name = "Gumption render",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return started.Task.GetAwaiter().GetResult();
    }
}
