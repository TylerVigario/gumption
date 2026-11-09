using System.Globalization;
using Gumption.Configuration;

namespace Gumption.Rendering;

/// <summary>
/// A design generated for any stock, for proving a printer: measure it with a ruler.
/// </summary>
/// <remarks>
/// <para>
/// It carries the stock's outline, a 1" square, a ruler ticked every quarter inch,
/// a Code 39 barcode and a line of regulated text at the legal floor. On paper it
/// shows whether the route prints at the right scale, where the label sits on the
/// stock (the station's calibration), and whether the barcode scans.
/// </para>
/// <para>
/// Nothing here is a label design; it is never saved with the designs.
/// </para>
/// </remarks>
public static class TestPattern
{
    public const string Id = "test-pattern";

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
            zones.Add(Box($"tick-{x.ToString("0.00", CultureInfo.InvariantCulture)}", x - (line / 2), 0, line, whole ? 0.18 : 0.09));
        }

        double square = Math.Min(1.0, Math.Min(w, h) - 0.5);
        zones.Add(Box("square", 0.25, 0.3, square, square, stroke: line));
        zones.Add(Text("square-label", 0.25, 0.3 + square + 0.02, Math.Max(1.2, square), 0.16,
            square >= 1.0 ? "1 inch square" : $"{square:0.##} inch square", 7));

        double right = 0.25 + square + 0.15;
        if (w - right > 0.8)
        {
            zones.Add(Text("title", right, 0.3, w - right - 0.15, 0.5,
                $"Gumption test pattern\n{stock.Name ?? stock.Id}: {stock.Width.Inches:0.###} x {stock.Height.Inches:0.###} in\n{dpi} dpi, {{packDate:yyyy-MM-dd}}", 8));
        }

        double y = 0.3 + square + 0.25;
        if (h - y > 0.6)
        {
            var regulated = Text("regulated", 0.25, y, w - 0.5, 0.3,
                "Regulated text at the legal floor: the lowercase o here is 1/16 inch tall.", null);
            regulated.Regulated = true;
            regulated.Face = new FaceConfig { Family = "Franklin Gothic", Weight = "SemiBold", Stretch = "Condensed", ExpectFile = "fradmcn.ttf" };
            regulated.MinSize = null;
            regulated.MaxSize = null;
            zones.Add(regulated);
            y += 0.4;
        }

        if (h - y > 0.45)
        {
            zones.Add(new ZoneSpec
            {
                Id = "barcode",
                Type = ZoneType.Barcode,
                X = Length.FromInches(0.25),
                Y = Length.FromInches(y),
                Width = Length.FromInches(Math.Min(2.5, w - 0.5)),
                Height = Length.FromInches(0.35),
                Text = "{itemNumber}",
                NarrowBar = Length.FromInches(0.0066),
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
        Face = new FaceConfig { Family = "Arial", ExpectFile = "arial.ttf" },
        MinSize = points is null ? null : Length.FromPoints(5),
        MaxSize = points is { } p ? Length.FromPoints(p) : null,
    };
}
