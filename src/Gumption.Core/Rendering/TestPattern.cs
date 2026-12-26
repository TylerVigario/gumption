using System.Globalization;
using Gumption.Configuration;
using Gumption.Typography;

namespace Gumption.Rendering;

/// <summary>
/// A design generated for any stock, for proving a printer: measure it with a ruler.
/// </summary>
/// <remarks>
/// <para>
/// It carries the stock's outline, a 1" square, a ruler ticked every quarter inch
/// along the top edge, a second down the right edge numbered in inches from the top,
/// a Code 39 barcode and a line of regulated text at the legal floor. On paper it
/// shows whether the route prints at the right scale, where the label sits on the
/// stock (the station's calibration), and whether the barcode scans.
/// </para>
/// <para>
/// It says where it belongs, because on pre-printed stock the right place is not the
/// obvious one. A pattern printed where it belongs runs over the artwork, and one that
/// has slipped onto a blank panel looks tidier. Stock die-cut in more than one part has
/// a gap inside each label, and a printer that starts at that gap prints the pattern
/// cleanly in the wrong place. Its numbered side ruler shows which part of the label
/// each inch landed on.
/// </para>
/// <para>
/// Nothing here is a label design; it is never saved with the designs.
/// </para>
/// </remarks>
public static class TestPattern
{
    public const string Id = "test-pattern";

    // The narrowest each wording of the regulated line is given, in inches. At the floor in
    // Gumption's own Noto Sans, measured: the long one fits its box 2.0 wide, the short one
    // 1.15 but not 1.1. The tests print the pattern at each of these widths.
    private const double LongClaimWidth = 2.25;
    private const double ShortClaimWidth = 1.25;

    public static TemplateSpec For(StockSpec stock, int dpi)
    {
        double w = stock.Width.Inches;
        double h = stock.Height.Inches;
        const double line = 0.01;
        var zones = new List<ZoneSpec>
        {
            Box("outline", 0, 0, w, h, stroke: line),
        };

        // Ruler along the top edge: quarter-inch ticks, longer at whole inches.
        for (double x = 0.25; x < w - 0.01; x += 0.25)
        {
            bool whole = Math.Abs(x - Math.Round(x)) < 1e-9;
            zones.Add(Box($"tick-{x.ToString("0.00", CultureInfo.InvariantCulture)}", x - (line / 2), 0, line, Math.Min(h, whole ? 0.18 : 0.09)));
        }

        // Ruler down the right edge, numbered at each whole inch from the top edge where the
        // stock is wide enough to hold the numbers beside it.
        bool numbered = h > 1.01 && w >= 0.6;
        for (double y = 0.25; y < h - 0.01; y += 0.25)
        {
            bool whole = Math.Abs(y - Math.Round(y)) < 1e-9;
            double length = Math.Min(w, whole ? 0.18 : 0.09);
            string at = y.ToString("0.00", CultureInfo.InvariantCulture);
            zones.Add(Box($"side-tick-{at}", w - length, y - (line / 2), length, line));
            if (whole && numbered)
            {
                ZoneSpec number = Text($"side-number-{at}", w - 0.42, y - 0.08, 0.2, 0.16,
                    y.ToString("0", CultureInfo.InvariantCulture), 7);
                number.Align = HorizontalAlign.Right;
                zones.Add(number);
            }
        }

        // What stays clear of the side ruler and its numbers, and the width left of them.
        double side = numbered ? 0.45 : 0.15;
        double inner = w - 0.25 - side;

        // The pattern prints on any stock, with what fits there: on the smallest, its outline
        // and rulers alone, which are what aligning the printer needs. Each part below is left
        // out where it has no room, rather than given a size it cannot have.
        double square = Math.Min(1.0, Math.Min(w, h) - 0.5);
        bool squared = square >= 0.25;
        if (squared)
        {
            zones.Add(Box("square", 0.25, 0.3, square, square, stroke: line));
            double label = Math.Min(Math.Max(1.2, square), inner);
            if (label >= 0.6)
            {
                zones.Add(Text("square-label", 0.25, 0.3 + square + 0.02, label, 0.16,
                    square >= 1.0 ? "1 inch square" : $"{square:0.##} inch square", 7));
            }
        }

        double right = squared ? 0.25 + square + 0.15 : 0.25;
        double next = squared ? 0.3 + square + 0.25 : 0.3;
        double height = Math.Min(0.95, h - 0.45);
        if (w - right - side > 0.65 && height >= 0.25)
        {
            // On a small stock the heading gives way and the line is said shorter, so what to
            // do with the ruler still fits.
            string about = height >= 0.8
                ? "Gumption test pattern\nThe ruler along the top belongs on the label's top edge, over any pre-printed art."
                : "The top ruler belongs on the label's top edge, over any art.";
            zones.Add(Text("title", right, 0.3, w - right - side, height,
                $"{about}\n{stock.Name ?? stock.Id}: {stock.Width.Inches:0.###} x {stock.Height.Inches:0.###} in, {dpi} dpi, {{packDate:yyyy-MM-dd}}", 8));
            next = Math.Max(next, 0.3 + height + 0.1);
        }

        // Regulated text cannot shrink below the floor to fit, so on a narrower stock the line
        // says less, and on the narrowest there is none.
        string? claim = inner >= LongClaimWidth ? "Regulated text at the legal floor: the lowercase o here is 1/16 inch tall."
            : inner >= ShortClaimWidth ? "The legal floor: o here is 1/16 inch tall."
            : null;
        if (claim is not null && h - next > 0.7)
        {
            var regulated = Text("regulated", 0.25, next, inner, 0.4, claim, null);
            regulated.Regulated = true;
            regulated.Face = new FaceConfig { Family = "Noto Sans", Source = FontSource.Gumption };
            // No minimum is the legal floor, and a maximum below it pins the line there,
            // which is what the line claims. Left to grow, it filled its box instead.
            regulated.MinSize = null;
            regulated.MaxSize = Length.FromPoints(1);
            zones.Add(regulated);
            next += 0.5;
        }

        // Code 39 of a six-digit item number is nearly 1.5 in wide with its clear space.
        if (h - next > 0.45 && inner >= 1.5)
        {
            zones.Add(new ZoneSpec
            {
                Id = "barcode",
                Type = ZoneType.Barcode,
                X = Length.FromInches(0.25),
                Y = Length.FromInches(next),
                Width = Length.FromInches(Math.Min(2.5, inner)),
                Height = Length.FromInches(0.35),
                Text = "{itemNumber}",
                NarrowBar = RegisterBarcode.StartingBar,
            });
        }

        var template = new TemplateSpec
        {
            Id = Id,
            Name = "Test pattern",
            StockId = stock.Id,
            Zones = zones,
            Notes = "Generated; never saved.",
        };
        template.Stock = stock;
        return template;
    }

    private static ZoneSpec Box(string id, double x, double y, double w, double h, double? stroke = null) => new()
    {
        Id = id,
        Type = ZoneType.Box,
        X = Length.FromInches(x),
        Y = Length.FromInches(y),
        Width = Length.FromInches(w),
        Height = Length.FromInches(h),
        Stroke = stroke is { } s ? Length.FromInches(s) : null,
    };

    private static ZoneSpec Text(string id, double x, double y, double w, double h, string text, double? points) => new()
    {
        Id = id,
        X = Length.FromInches(x),
        Y = Length.FromInches(y),
        Width = Length.FromInches(w),
        Height = Length.FromInches(h),
        Text = text,
        Face = new FaceConfig { Family = "Noto Sans", Source = FontSource.Gumption },
        MinSize = points is null ? null : Length.FromPoints(5),
        MaxSize = points is { } p ? Length.FromPoints(p) : null,
    };
}
