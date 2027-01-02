using System.Globalization;
using Gumption.Configuration;

namespace Gumption.Rendering;

/// <summary>
/// Whether a UPC-A or an EAN-13 is the size a register is made to scan (D34).
/// </summary>
/// <remarks>
/// GS1 General Specifications 26.0, 5.12.3.1, table 1, and 5.12.6 for labels printed on
/// demand. It is a standard and not a law, and a barcode under it may scan, so this is
/// advice to whoever makes the design: it refuses nothing, and says nothing at the counter.
/// </remarks>
public static class RegisterBarcode
{
    /// <summary>The narrow bar a new barcode starts with: 0.0098 in or more at the resolutions label printers have.</summary>
    public static Length StartingBar { get; } = Length.FromInches(0.01);

    // Inches. Under 0.0104 only a label printer may go, and then not under 0.0098.
    private const double LeastBar = 0.0098;
    private const double LeastBarOtherwise = 0.0104;
    private const double MostBar = 0.0260;
    private const double LeastHeight = 0.720;

    /// <summary>The table's heights are one ratio to its bars: 0.720 to 0.0104, 0.900 to 0.0130, 1.800 to 0.0260.</summary>
    private const double HeightToBar = 0.900 / 0.0130;

    /// <summary>What a symbol of the smallest ordinary size takes with its clear space, which a smaller one keeps: 5.12.6.3.</summary>
    private const double LeastWidth = 1.175;

    /// <summary>A bar is a whole number of dots, so a height asked for by the table's own figures may come out this much short.</summary>
    private const double Slack = 0.02;

    /// <summary>How wide <paramref name="zone"/>'s narrow bars, or the squares of a 2-D code, print: whole dots, whatever was asked.</summary>
    public static string BarSize(ZoneSpec zone, int dpi)
    {
        int dots = Barcodes.Module(zone, dpi);
        string what = zone.Symbology is BarcodeSymbology.QrCode or BarcodeSymbology.DataMatrix or BarcodeSymbology.Gs1DataMatrix ? "Squares" : "Narrow bars";
        return $"{what} print {Counted.Of(dots, "dot")} wide at {dpi} dpi: {Inches((double)dots / dpi)} in.";
    }

    /// <summary>Why a register may not scan <paramref name="zone"/> as it prints at <paramref name="dpi"/>, or null: GS1's table for registers has no size for the other kinds Gumption draws.</summary>
    public static string? Advice(ZoneSpec zone, int dpi)
    {
        if (zone is not { Type: ZoneType.Barcode, Symbology: BarcodeSymbology.UpcA or BarcodeSymbology.Ean13, NarrowBar: not null })
        {
            return null;
        }

        var why = new List<string>();
        int least = (int)Math.Ceiling(LeastBar * dpi), most = Math.Max(least, (int)Math.Floor(MostBar * dpi));
        int dots = Barcodes.Module(zone, dpi);
        if (dots < least)
        {
            why.Add($"Its narrow bars print {Inches((double)dots / dpi)} in wide, and GS1 allows a label printer no less than {Inches(LeastBar)} in: " +
                $"set the narrow bar to {Inches(Math.Ceiling(1000.0 * least / dpi) / 1000)}in or more.");
        }
        else if (dots > most)
        {
            why.Add($"Its narrow bars print {Inches((double)dots / dpi)} in wide, and GS1 allows no more than {Inches(MostBar)} in: " +
                $"set the narrow bar to {Inches(Math.Floor(1000.0 * most / dpi) / 1000)}in or less.");
        }

        // The height and width are said for the bars as they should be, so one change does not ask for another.
        double bar = (double)Math.Clamp(dots, least, most) / dpi;
        (Length along, Length tall) = Barcodes.Room(zone);
        bool turned = Barcodes.IsTurned(zone);
        double height = Math.Max(LeastHeight, bar * HeightToBar);
        if (tall.Inches < height * (1 - Slack))
        {
            string narrowest = height > LeastHeight * (1 + Slack) ? $", or {Inches(LeastHeight)} in at the narrowest" : string.Empty;
            why.Add($"The bars are {Hundredths(tall.Inches)} in tall{(turned ? ", which is the element's width, since it is turned" : string.Empty)}. GS1 asks for {Up(height)} in where the narrow ones are {Inches(bar)} in wide{narrowest}, " +
                "so that a register reads them whichever way the package is turned.");
        }

        // Clear space either side, in the element's own box: nothing here knows what is beside it.
        double symbol = 95 * bar;
        double width = Math.Max(symbol + (2 * bar * (zone.Symbology == BarcodeSymbology.Ean13 ? 11 : 9)), bar < LeastBarOtherwise ? LeastWidth : 0);
        if (along.Inches < width * (1 - (Slack / 2)))
        {
            why.Add($"The element is {Hundredths(along.Inches)} in {(turned ? "tall" : "wide")}, and the bars with the clear space a scanner needs beside them take {Up(width)} in.");
        }

        return why.Count == 0 ? null : "A register may not scan this barcode. " + string.Join(' ', why);
    }

    private static string Inches(double inches) => inches.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Hundredths(double inches) => inches.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Rounded up to a hundredth, so what is asked for is enough.</summary>
    private static string Up(double inches) => Inches(Math.Ceiling((inches * 100) - 0.0001) / 100);
}
