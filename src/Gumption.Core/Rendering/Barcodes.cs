using Gumption.Configuration;
using Gumption.Fields;
using ZXing;
using ZXing.Common;
using ZXing.Datamatrix;
using ZXing.OneD;
using ZXing.QrCode.Internal;

namespace Gumption.Rendering;

/// <summary>
/// Barcodes, drawn after rasterising, in printer dots.
/// </summary>
/// <remarks>
/// <para>
/// Every module is a whole number of dots, so every bar of a width prints the same --
/// the property a barcode scaled by a non-integer factor does not have. A barcode that
/// does not fit its zone with its quiet zones is refused, like text.
/// </para>
/// <para>
/// Code 39 uses this project's own encoder (<see cref="Code39"/>), because it needs a
/// wide-to-narrow ratio. The rest are encoded by ZXing.Net and drawn here; the tests
/// read every symbology back from the drawn bitmap with ZXing's decoders.
/// </para>
/// </remarks>
internal static class Barcodes
{
    /// <summary>The printer dots in a narrow bar, or in a 2-D code's square.</summary>
    public static int Module(ZoneSpec zone, int dpi) => Math.Max(1, zone.NarrowBar!.Value.ToDots(dpi));

    /// <summary>Whether <paramref name="zone"/> is turned a quarter, either way, so its bars lie across the label and not up it (D89).</summary>
    public static bool IsTurned(ZoneSpec zone) => zone.Rotate is 90 or 270;

    /// <summary>
    /// The room <paramref name="zone"/> has for a barcode: along its bars, one after another,
    /// and for how tall they are. Those are its width and height until it is turned.
    /// </summary>
    public static (Length Along, Length Tall) Room(ZoneSpec zone) => IsTurned(zone) ? (zone.Height, zone.Width) : (zone.Width, zone.Height);

    /// <summary>
    /// A zone's dots as the barcode in it sees them: along its bars, then down them, from the
    /// corner where they start. Turned 90, that is the label's top right; 270, its bottom left.
    /// </summary>
    private readonly record struct Surface(MonoBitmap? Bitmap, int X, int Y, int Width, int Height, int Rotate)
    {
        public int Along => Rotate is 90 or 270 ? Height : Width;

        public int Tall => Rotate is 90 or 270 ? Width : Height;

        public void Fill(int along, int down, int width, int height)
        {
            switch (Rotate)
            {
                case 90:
                    Bitmap?.FillRect(X + Width - down - height, Y + along, height, width);
                    break;
                case 270:
                    Bitmap?.FillRect(X + down, Y + Height - along - width, height, width);
                    break;
                default:
                    Bitmap?.FillRect(X + along, Y + down, width, height);
                    break;
            }
        }
    }

    /// <summary>
    /// Draws <paramref name="data"/>, or says why it cannot. <paramref name="message"/> is the
    /// same as the bars hold it, which for GS1's fields is not how a person reads them.
    /// </summary>
    public static ZoneOutcome Draw(MonoBitmap? bitmap, ZoneSpec zone, string data, string message, int x, int y, int width, int height, int dpi)
    {
        int module = Module(zone, dpi);
        var on = new Surface(bitmap, x, y, width, height, zone.Rotate);

        try
        {
            return zone.Symbology switch
            {
                BarcodeSymbology.Code39 => DrawCode39(on, zone, data, module),
                BarcodeSymbology.Code128 => DrawLinear(on, zone, data, new Code128Writer().encode(data), 10, module),
                BarcodeSymbology.Ean13 => DrawLinear(on, zone, data, new EAN13Writer().encode(data), 11, module),
                BarcodeSymbology.UpcA => DrawLinear(on, zone, data, UpcA(data), 11, module),
                BarcodeSymbology.QrCode => DrawMatrix(on, zone, data, Qr(data), 4, module),
                BarcodeSymbology.DataMatrix => DrawMatrix(on, zone, data, DataMatrix(data), 1, module),
                BarcodeSymbology.Gs1Code128 => DrawGs1Code128(on, zone, data, message, module, dpi),
                BarcodeSymbology.Gs1DataMatrix => DrawMatrix(on, zone, data, Gs1DataMatrix.Encode(message), 1, module),
                _ => Refused(zone, data, $"{BarcodeNames.Of(zone.Symbology)} is not supported"),
            };
        }
        catch (Exception ex) when (ex is ArgumentException or WriterException or System.FormatException or InvalidOperationException)
        {
            return Refused(zone, data, $"\"{data}\" cannot be encoded as {BarcodeNames.Of(zone.Symbology)}: {ex.Message}");
        }
    }

    private static ZoneOutcome DrawCode39(Surface on, ZoneSpec zone, string data, int narrow)
    {
        if (!Code39.CanEncode(data, out char? bad))
        {
            return Refused(zone, data, $"'{bad}' cannot be encoded in Code 39");
        }

        int wide = (int)Math.Round(narrow * zone.WideRatio, MidpointRounding.AwayFromZero);
        int quiet = (zone.QuietZone ?? 10) * narrow;
        int symbol = Code39.SymbolWidth(data, narrow, wide);

        if (symbol + (2 * quiet) > on.Along)
        {
            return Refused(zone, data,
                $"Code 39 of \"{data}\" needs {symbol + (2 * quiet)} dots with quiet zones (narrow {narrow}, wide {wide}); {Has(on)}");
        }

        Code39.Draw(on.Fill, data, (on.Along - symbol) / 2, 0, on.Tall, narrow, wide);

        return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Drawn, $"{symbol} dots wide, narrow {narrow}, wide {wide}", data);
    }

    /// <summary>
    /// GS1-128: a Code 128 that starts with FNC1, which also ends a field. GS1 General
    /// Specifications 26.0, 5.4.4.3: at most 48 characters and 6.5 in with its clear space.
    /// </summary>
    private static ZoneOutcome DrawGs1Code128(
        Surface on, ZoneSpec zone, string data, string message, int module, int dpi)
    {
        const char Fnc1 = '\u00F1'; // ZXing.Net's stand-in for it.
        if (message.Length > 48)
        {
            return Refused(zone, data,
                $"\"{data}\" is {message.Length} characters, and a GS1-128 holds 48: put some of it in a second barcode, or use a GS1 DataMatrix");
        }

        bool[] modules = new Code128Writer().encode(Fnc1 + message.Replace(Gs1Barcode.Separator, Fnc1));
        double inches = (double)(modules.Length + (2 * (zone.QuietZone ?? 10))) * module / dpi;
        return inches > 6.5
            ? Refused(zone, data, $"GS1-128 of \"{data}\" is {inches:0.##} in long with its clear space, and GS1 allows 6.5: use a narrower bar, or put some of it in a second barcode")
            : DrawLinear(on, zone, data, modules, 10, module);
    }

    private static ZoneOutcome DrawLinear(
        Surface on, ZoneSpec zone, string data, bool[] modules, int defaultQuiet, int module)
    {
        int quiet = (zone.QuietZone ?? defaultQuiet) * module;
        int symbol = modules.Length * module;
        if (symbol + (2 * quiet) > on.Along)
        {
            return Refused(zone, data,
                $"{BarcodeNames.Of(zone.Symbology)} of \"{data}\" needs {symbol + (2 * quiet)} dots with quiet zones at {module}-dot modules; {Has(on)}");
        }

        int left = (on.Along - symbol) / 2;
        for (int i = 0; i < modules.Length; i++)
        {
            if (modules[i])
            {
                on.Fill(left + (i * module), 0, module, on.Tall);
            }
        }

        return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Drawn, $"{symbol} dots wide, {modules.Length} modules of {module}", data);
    }

    private static ZoneOutcome DrawMatrix(
        Surface on, ZoneSpec zone, string data, bool[,] cells, int defaultQuiet, int module)
    {
        int cols = cells.GetLength(0);
        int rows = cells.GetLength(1);
        int quiet = (zone.QuietZone ?? defaultQuiet) * module;
        int w = cols * module;
        int h = rows * module;

        if (w + (2 * quiet) > on.Along || h + (2 * quiet) > on.Tall)
        {
            return Refused(zone, data,
                $"{BarcodeNames.Of(zone.Symbology)} of \"{data}\" is {cols}x{rows} modules: {w + (2 * quiet)}x{h + (2 * quiet)} dots with its quiet zone " +
                $"at {module}-dot modules; the zone is {on.Along}x{on.Tall}{(IsTurned(zone) ? ", turned" : string.Empty)}");
        }

        int left = (on.Along - w) / 2;
        int top = (on.Tall - h) / 2;
        for (int cy = 0; cy < rows; cy++)
        {
            for (int cx = 0; cx < cols; cx++)
            {
                if (cells[cx, cy])
                {
                    on.Fill(left + (cx * module), top + (cy * module), module, module);
                }
            }
        }

        return new ZoneOutcome(zone.Id, zone.Type, ZoneStatus.Drawn, $"{cols}x{rows} modules of {module} dots", data);
    }

    /// <summary>UPC-A is EAN-13 with a leading zero; 11 digits get their check digit computed, 12 are checked.</summary>
    private static bool[] UpcA(string data)
    {
        if (data.Length is not (11 or 12) || !data.All(char.IsAsciiDigit))
        {
            throw new ArgumentException("UPC-A takes 11 digits, or 12 with the check digit");
        }

        return new EAN13Writer().encode("0" + data);
    }

    private static bool[,] Qr(string data)
    {
        ByteMatrix matrix = Encoder.encode(data, ErrorCorrectionLevel.M).Matrix;
        var cells = new bool[matrix.Width, matrix.Height];
        for (int yy = 0; yy < matrix.Height; yy++)
        {
            for (int xx = 0; xx < matrix.Width; xx++)
            {
                cells[xx, yy] = matrix[xx, yy] == 1;
            }
        }

        return cells;
    }

    private static bool[,] DataMatrix(string data)
    {
        BitMatrix matrix = new DataMatrixWriter().encode(data, BarcodeFormat.DATA_MATRIX, 0, 0);
        var cells = new bool[matrix.Width, matrix.Height];
        for (int yy = 0; yy < matrix.Height; yy++)
        {
            for (int xx = 0; xx < matrix.Width; xx++)
            {
                cells[xx, yy] = matrix[xx, yy];
            }
        }

        return cells;
    }

    /// <summary>What a barcode too long for its zone has: how tall the zone is, once it is turned to run that way.</summary>
    private static string Has(Surface on) => on.Rotate is 90 or 270 ? $"it is turned, and the zone is {on.Along} tall" : $"the zone is {on.Along}";

    private static ZoneOutcome Refused(ZoneSpec zone, string data, string why) =>
        new(zone.Id, zone.Type, ZoneStatus.Refused, why, data);
}
