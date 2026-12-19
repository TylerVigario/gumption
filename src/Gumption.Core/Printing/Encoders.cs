using System.Globalization;
using System.Text;
using Gumption.Configuration;
using Gumption.Rendering;

namespace Gumption.Printing;

/// <summary>
/// Turns a rendered label into one printer language's job. Every encoder sends the
/// same thing -- the label as a 1-bit graphic -- so what prints is exactly what was
/// rendered and checked, whatever the printer.
/// </summary>
public interface ILabelEncoder
{
    PrinterLanguage Language { get; }

    /// <summary>Extension for job files, e.g. <c>.zpl</c>.</summary>
    string FileExtension { get; }

    /// <summary>The darkness values the language accepts, or null if this encoder never sends one.</summary>
    (int Min, int Max)? DarknessRange { get; }

    /// <summary>The speed values the language accepts, or null if this encoder never sends one.</summary>
    (int Min, int Max)? SpeedRange { get; }

    /// <summary>Where the vendor reference for this encoder is, and what is unverified.</summary>
    string Provenance { get; }

    /// <summary>The widest graphic the language can carry, in dots, or null if only the printer limits it.</summary>
    int? MaxWidthDots => null;

    byte[] Encode(MonoBitmap image, int quantity, PrinterProfile printer, int stockWidthDots, int stockHeightDots);

    /// <summary>The job with control bytes made visible and graphic data elided, for logs and tests.</summary>
    string Describe(byte[] job);
}

public static class LabelEncoders
{
    private static readonly Dictionary<PrinterLanguage, ILabelEncoder> All = new()
    {
        [PrinterLanguage.Sbpl] = new SbplLabelEncoder(),
        [PrinterLanguage.Zpl] = new ZplEncoder(),
        [PrinterLanguage.Epl] = new EplEncoder(),
        [PrinterLanguage.Tspl] = new TsplEncoder(),
        [PrinterLanguage.Ezpl] = new EzplEncoder(),
        [PrinterLanguage.Dpl] = new DplEncoder(),
    };

    public static IReadOnlyCollection<PrinterLanguage> Supported => All.Keys;

    public static bool TryGet(PrinterLanguage language, out ILabelEncoder? encoder) => All.TryGetValue(language, out encoder);

    public static ILabelEncoder For(PrinterLanguage language) =>
        All.TryGetValue(language, out ILabelEncoder? e)
            ? e
            : throw new NotSupportedException(
                $"{language.Name()} is not implemented yet. Print through the printer's Windows driver instead (output \"driver\").");

    internal static string Hex(byte[] data) => Convert.ToHexString(data);
}

/// <summary>SATO SBPL. The encoder itself is <see cref="SbplEncoder"/>.</summary>
internal sealed class SbplLabelEncoder : ILabelEncoder
{
    public PrinterLanguage Language => PrinterLanguage.Sbpl;

    public string FileExtension => ".sbpl";

    public (int Min, int Max)? DarknessRange => (1, 5);

    public (int Min, int Max)? SpeedRange => (2, 14);

    public string Provenance => "SATO CL4NX Plus / CL6NX Plus Programming Reference (2020). Printed on a CL4NX Plus at 305 dpi on USB, 2026-12-08, with the defaults; other models unrun.";

    public byte[] Encode(MonoBitmap image, int quantity, PrinterProfile printer, int stockWidthDots, int stockHeightDots) =>
        SbplEncoder.Encode(image, quantity, printer, stockWidthDots, stockHeightDots);

    public string Describe(byte[] job) => SbplEncoder.Describe(job);
}

/// <summary>
/// Zebra ZPL II -- Zebra's own printers and the many that emulate ZPL.
/// </summary>
/// <remarks>
/// <para>
/// Source: Zebra, <i>ZPL II ... Programming Guide</i>. <c>^GFA,b,c,d,data</c> (pp.215-216):
/// ASCII hex, d bytes per row, the most significant bit the leftmost dot, a 1 bit black
/// (p.176). <c>^PW</c>/<c>^LL</c> (pp.329, 294) set width and length for the job, and are
/// not saved without <c>^JUS</c>.
/// </para>
/// <para>
/// <b>One <c>^GF</c> holds at most 99,999 bytes</b> (p.215: out-of-range values are set
/// to the nearest limit -- the graphic would be cut short). A 3" x 5.3" label at 305 dpi
/// is 186,300 bytes, so the label is sent as horizontal strips, each its own graphic
/// field at its own <c>^FO</c>.
/// </para>
/// <para>
/// Darkness is <c>^MD</c> (relative to the printer's setting, -30 to 30, back to 0 at
/// power-up, p.301); speed <c>^PR</c> (1-14, p.326). Both only when configured.
/// </para>
/// </remarks>
internal sealed class ZplEncoder : ILabelEncoder
{
    /// <summary>The largest byte count one <c>^GF</c> takes.</summary>
    public const int MaxFieldBytes = 99_999;

    public PrinterLanguage Language => PrinterLanguage.Zpl;

    public string FileExtension => ".zpl";

    public (int Min, int Max)? DarknessRange => (-30, 30);

    public (int Min, int Max)? SpeedRange => (1, 14);

    public string Provenance => "Zebra ZPL II Programming Guide (^GF pp.215-216, ^PW p.329, ^LL p.294, ^MD p.301, ^PR p.326). Byte layout tested; not yet run on a printer.";

    public byte[] Encode(MonoBitmap image, int quantity, PrinterProfile printer, int stockWidthDots, int stockHeightDots)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, 99_999_999);

        int bytesPerRow = image.Stride;
        byte[] data = printer.InvertGraphic ? Invert(image.Data) : image.Data;
        int rowsPerStrip = Math.Max(1, MaxFieldBytes / bytesPerRow);

        var sb = new StringBuilder((data.Length * 2) + 512);
        sb.Append("^XA\n");
        if (printer.SendMediaSize)
        {
            sb.Append(CultureInfo.InvariantCulture, $"^PW{stockWidthDots}\n");
            sb.Append(CultureInfo.InvariantCulture, $"^LL{stockHeightDots}\n");
        }

        sb.Append("^LH0,0\n");
        if (printer.Darkness is { } darkness)
        {
            sb.Append(CultureInfo.InvariantCulture, $"^MD{darkness}\n");
        }

        if (printer.Speed is { } speed)
        {
            sb.Append(CultureInfo.InvariantCulture, $"^PR{speed}\n");
        }

        for (int top = 0; top < image.Height; top += rowsPerStrip)
        {
            int rows = Math.Min(rowsPerStrip, image.Height - top);
            int bytes = rows * bytesPerRow;
            sb.Append(CultureInfo.InvariantCulture, $"^FO0,{top}^GFA,{bytes},{bytes},{bytesPerRow},");
            sb.Append(Convert.ToHexString(data, top * bytesPerRow, bytes));
            sb.Append("^FS\n");
        }

        sb.Append(CultureInfo.InvariantCulture, $"^PQ{quantity}\n");
        sb.Append("^XZ\n");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    public string Describe(byte[] job)
    {
        var sb = new StringBuilder();
        string text = Encoding.ASCII.GetString(job);
        int at = 0;
        while (true)
        {
            int gf = text.IndexOf("^GFA,", at, StringComparison.Ordinal);
            if (gf < 0)
            {
                sb.Append(text, at, text.Length - at);
                return sb.ToString();
            }

            int dataStart = Nth(text, ',', gf, 4) + 1;
            int dataEnd = text.IndexOf("^FS", dataStart, StringComparison.Ordinal);
            sb.Append(text, at, dataStart - at).Append(CultureInfo.InvariantCulture, $"[{dataEnd - dataStart} hex]");
            at = dataEnd;
        }
    }

    private static int Nth(string s, char c, int from, int n)
    {
        int i = from;
        for (int k = 0; k < n; k++)
        {
            i = s.IndexOf(c, i + 1);
        }

        return i;
    }

    internal static byte[] Invert(byte[] data)
    {
        byte[] inverted = new byte[data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            inverted[i] = (byte)~data[i];
        }

        return inverted;
    }
}

/// <summary>
/// Zebra/Eltron EPL2 -- older desktop Zebras (LP/TLP 2844 and kin).
/// </summary>
/// <remarks>
/// <para>
/// Source: Zebra, <i>EPL Programming Guide</i> 14245L-003. <c>GWx,y,bytes,rows,DATA</c>
/// (p.110): raw binary, the printer reads bytes x rows of it. Each command ends in LF,
/// and a LF goes before <c>N</c> (pp.23, 122). Sizing (<c>q</c>, <c>Q</c>) or clearing
/// (<c>N</c>) the buffer removes graphics, so the order is q, N, GW, P.
/// </para>
/// <para>
/// <b>Polarity is not stated in the guide.</b> An indexed Zebra knowledge-base page
/// (no longer online) gives 0 = black, MSB leftmost; that is the default here, and
/// <see cref="PrinterProfile.InvertGraphic"/> flips it if a test pattern prints as a
/// negative. <c>q</c>, <c>D</c> and <c>S</c> are "stored" commands (written to flash when
/// they change), so darkness and speed go only when configured, and the label length
/// (<c>Q</c>, which also needs the gap) is left to the printer's own calibration.
/// </para>
/// </remarks>
internal sealed class EplEncoder : ILabelEncoder
{
    public PrinterLanguage Language => PrinterLanguage.Epl;

    public string FileExtension => ".epl";

    public (int Min, int Max)? DarknessRange => (0, 15);

    public (int Min, int Max)? SpeedRange => (1, 6);

    public string Provenance => "Zebra EPL Programming Guide 14245L-003 (GW p.110, N p.122, q p.137, P p.135, D p.88, S p.144). Polarity from a Zebra KB page, unconfirmed. Not yet run on a printer.";

    public byte[] Encode(MonoBitmap image, int quantity, PrinterProfile printer, int stockWidthDots, int stockHeightDots)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, 65_535);

        // 0 = black, unless the printer turns out to print a negative.
        byte[] data = printer.InvertGraphic ? image.Data : ZplEncoder.Invert(image.Data);

        var job = new MemoryStream(data.Length + 128);
        void Line(string s) => job.Write(Encoding.ASCII.GetBytes(s + "\n"));

        job.WriteByte((byte)'\n');
        if (printer.SendMediaSize)
        {
            Line(string.Create(CultureInfo.InvariantCulture, $"q{stockWidthDots}"));
        }

        if (printer.Darkness is { } d)
        {
            Line(string.Create(CultureInfo.InvariantCulture, $"D{d}"));
        }

        if (printer.Speed is { } s)
        {
            Line(string.Create(CultureInfo.InvariantCulture, $"S{s}"));
        }

        Line("N");
        job.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"GW0,0,{image.Stride},{image.Height},")));
        job.Write(data);
        job.WriteByte((byte)'\n');
        Line(string.Create(CultureInfo.InvariantCulture, $"P{quantity}"));
        return job.ToArray();
    }

    public string Describe(byte[] job) => Binary.Describe(job, "GW", 4);
}

/// <summary>
/// TSC TSPL/TSPL2 -- TSC printers, and others that speak it.
/// </summary>
/// <remarks>
/// <para>
/// Source: TSC, <i>TSPL/TSPL2 Programming Manual</i>. <c>BITMAP X,Y,width,height,mode,data</c>
/// (pp.67-69): width in bytes, height in dots, mode 0 overwrite, raw binary. Commands end
/// in CR LF; <c>CLS</c> goes after <c>SIZE</c>; <c>PRINT</c> takes the quantity.
/// </para>
/// <para>
/// <b>Polarity is shown, not stated:</b> the manual's figure prints the 0 cells as the
/// black arrow, so 0 = black is the default, flipped by
/// <see cref="PrinterProfile.InvertGraphic"/>. <c>SIZE</c> is sent in millimetres, which
/// every firmware accepts (the dot form needs V6.27 EZ or later). <c>GAP</c> is left to
/// the printer's own calibration; <c>DIRECTION</c> is never sent because the printer
/// stores it -- rotation is applied to the image instead.
/// </para>
/// </remarks>
internal sealed class TsplEncoder : ILabelEncoder
{
    public PrinterLanguage Language => PrinterLanguage.Tspl;

    public string FileExtension => ".tspl";

    public (int Min, int Max)? DarknessRange => (0, 15);

    public (int Min, int Max)? SpeedRange => (1, 12);

    public string Provenance => "TSC TSPL/TSPL2 Programming Manual (BITMAP pp.67-69, SIZE p.1, CLS p.26, PRINT p.31, DENSITY p.16, SPEED p.13). Polarity read from the manual's figure. Not yet run on a printer.";

    public byte[] Encode(MonoBitmap image, int quantity, PrinterProfile printer, int stockWidthDots, int stockHeightDots)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, 999_999_999);

        byte[] data = printer.InvertGraphic ? image.Data : ZplEncoder.Invert(image.Data);
        var job = new MemoryStream(data.Length + 160);
        void Line(string s) => job.Write(Encoding.ASCII.GetBytes(s + "\r\n"));

        if (printer.SendMediaSize)
        {
            double wmm = stockWidthDots * 25.4 / printer.Dpi;
            double hmm = stockHeightDots * 25.4 / printer.Dpi;
            Line(string.Create(CultureInfo.InvariantCulture, $"SIZE {wmm:0.0} mm,{hmm:0.0} mm"));
        }

        if (printer.Darkness is { } d)
        {
            Line(string.Create(CultureInfo.InvariantCulture, $"DENSITY {d}"));
        }

        if (printer.Speed is { } s)
        {
            Line(string.Create(CultureInfo.InvariantCulture, $"SPEED {s}"));
        }

        Line("CLS");
        job.Write(Encoding.ASCII.GetBytes(string.Create(CultureInfo.InvariantCulture, $"BITMAP 0,0,{image.Stride},{image.Height},0,")));
        job.Write(data);
        job.Write("\r\n"u8);
        Line(string.Create(CultureInfo.InvariantCulture, $"PRINT {quantity}"));
        return job.ToArray();
    }

    public string Describe(byte[] job) => Binary.Describe(job, "BITMAP ", 5);
}

/// <summary>
/// GoDEX EZPL -- GoDEX's own printers.
/// </summary>
/// <remarks>
/// <para>
/// Source: GoDEX, <i>EZPL Programmer's Manual</i>, Rev. J, 2018-02-26, P/N 920-013412-01.
/// <c>~G</c> sets "image-receiving mode. The image data is sent directly from host to the
/// printing buffer" (p.27). Each row is then <c>G</c>, one byte giving the row's length in
/// bytes ("if the image file is 50 bytes, the command is G2xxx. (2: ASCII is 50 decimal)"),
/// and that many bytes of raw binary (p.48). The rows stack down the label, one dot each
/// ("Total 14 lines, so the graphics height is 1.75mm (14 dots)", p.80), and <c>E</c>
/// prints (pp.46-47). The manual's jobs in graphic mode have no <c>^L</c> (pp.48, 80).
/// A row is at most 255 bytes, so a label at most 2040 dots wide.
/// </para>
/// <para>
/// <b>Polarity is shown, not stated:</b> on p.80, rows of "A" (0x41, 01000001) print as
/// thin black lines on white. So a 1 bit is black, as in ZPL and unlike EPL and TSPL; the
/// leftmost dot is taken to be the highest bit, as the pattern figure on p.81 draws it.
/// <see cref="PrinterProfile.InvertGraphic"/> flips it.
/// </para>
/// <para>
/// A CR ends every command (p.1), and the manual's jobs are text files copied to the
/// printer (p.75), so each line ends CR LF, each graphic row too, as p.80 sets them out.
/// Whether the printer needs the CR LF after a row's counted bytes is not stated.
/// </para>
/// <para>
/// <c>^C</c>, copies of each label, is "Permanent", and multiplies <c>^P</c> ("^C2 ^P3,
/// the printer will print 6 pieces", p.2), so every job sends <c>^C1</c>, its default:
/// otherwise a count other software left would multiply every quantity. <c>^P</c> is the
/// quantity, 1 to 32767 (p.9); that it applies in graphic mode is taken from the order on
/// p.75, setup commands before the label, since no example shows <c>^P</c> with
/// <c>~G</c>. <c>^W</c> is the width in whole millimetres (p.12), rounded up so nothing
/// is cut off. <c>^Q</c>, the length, also needs the gap (p.10), which is the stock's, so
/// like EPL's <c>Q</c> it is left to the printer. Darkness <c>^H</c> (0 to 19, p.5) and
/// speed <c>^S</c> (1 to 7 by model, p.11) go only when configured: the printer keeps
/// them among its settings (<c>^XGET,CONFIG</c>, p.12). Rotation (<c>~R</c>, p.32;
/// <c>^XSET,ROTATION</c>, p.18) is left alone, and applied to the image instead.
/// </para>
/// </remarks>
internal sealed class EzplEncoder : ILabelEncoder
{
    /// <summary>The longest row one <c>G</c> takes: its length is one byte.</summary>
    public const int MaxRowBytes = 255;

    public PrinterLanguage Language => PrinterLanguage.Ezpl;

    public string FileExtension => ".ezpl";

    public (int Min, int Max)? DarknessRange => (0, 19);

    public (int Min, int Max)? SpeedRange => (1, 7);

    public int? MaxWidthDots => MaxRowBytes * 8;

    public string Provenance => "GoDEX EZPL Programmer's Manual Rev. J, 2018-02-26 (~G p.27, G p.48, graphic job p.80, E pp.46-47, ^C p.2, ^P p.9, ^W p.12, ^H p.5, ^S p.11). Polarity read from the example on p.80; speed's top is by model. Not yet run on a printer.";

    public byte[] Encode(MonoBitmap image, int quantity, PrinterProfile printer, int stockWidthDots, int stockHeightDots)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, 32_767);
        if (image.Stride > MaxRowBytes)
        {
            throw new ArgumentException(
                $"EZPL carries a label at most {MaxRowBytes * 8} dots wide, and this one is {image.Width}. Print through the printer's Windows driver instead (output \"driver\").",
                nameof(image));
        }

        byte[] data = printer.InvertGraphic ? ZplEncoder.Invert(image.Data) : image.Data;
        var job = new MemoryStream(data.Length + (image.Height * 4) + 64);
        void Line(string s) => job.Write(Encoding.ASCII.GetBytes(s + "\r\n"));

        Line("^C1");
        Line(string.Create(CultureInfo.InvariantCulture, $"^P{quantity}"));
        if (printer.SendMediaSize)
        {
            int mm = (int)Math.Ceiling(stockWidthDots * 25.4 / printer.Dpi);
            Line(string.Create(CultureInfo.InvariantCulture, $"^W{mm}"));
        }

        if (printer.Darkness is { } d)
        {
            Line(string.Create(CultureInfo.InvariantCulture, $"^H{d}"));
        }

        if (printer.Speed is { } s)
        {
            Line(string.Create(CultureInfo.InvariantCulture, $"^S{s}"));
        }

        Line("~G");
        for (int row = 0; row < image.Height; row++)
        {
            job.WriteByte((byte)'G');
            job.WriteByte((byte)image.Stride);
            job.Write(data, row * image.Stride, image.Stride);
            job.Write("\r\n"u8);
        }

        Line("E");
        return job.ToArray();
    }

    /// <summary>The job as text, its graphic rows counted rather than shown.</summary>
    public string Describe(byte[] job)
    {
        int start = job.AsSpan().IndexOf("~G\r\n"u8);
        if (start < 0)
        {
            return Encoding.Latin1.GetString(job);
        }

        int at = start + 4;
        int rows = 0;
        int width = 0;
        while (at + 1 < job.Length && job[at] == (byte)'G')
        {
            width = job[at + 1];
            at += 2 + width + 2;
            rows++;
        }

        return Encoding.Latin1.GetString(job, 0, start + 4)
            + string.Create(CultureInfo.InvariantCulture, $"[{rows} rows of {width} bytes]\r\n")
            + Encoding.Latin1.GetString(job, at, job.Length - at);
    }
}

/// <summary>
/// Datamax / Honeywell DPL -- Datamax-O'Neil's E, A, M, H and I-Class printers, and
/// Honeywell's that speak it.
/// </summary>
/// <remarks>
/// <para>
/// Source: Datamax-O'Neil, <i>Class Series II Programmer's Manual</i>, P/N 88-2341-01,
/// Revision L, 2013. DPL has no graphic inside a label format: an image is stored in a
/// memory module with <c>&lt;STX&gt;I</c> (p.21) and placed by an image record (p.158).
/// The image goes to module D, which is DRAM on every model in Table K-4 (p.274), so no
/// job writes flash. Its format is the Datamax 7-bit ASCII file (Appendix N, p.279): one
/// record a dot row, <c>80</c>, the row's byte count as two hex digits, the row in hex,
/// CR; then <c>FFFF</c> CR. A count of two hex digits is at most 255 bytes, so a label
/// at most 2040 dots wide.
/// </para>
/// <para>
/// <b>Polarity is shown, not stated:</b> in the sample on p.280 every row begins with
/// ones and the rows above and below the word are all FF, and the label it prints is
/// black letters on white. So 0 is black, as in EPL and TSPL, flipped by
/// <see cref="PrinterProfile.InvertGraphic"/>. That the first record is the image's top
/// row is taken from the records' order, not stated.
/// </para>
/// <para>
/// The label: <c>&lt;STX&gt;L</c> (p.23), <c>D11</c> (p.128: "D22 is the default value
/// for all 203 DPI printer models", which would print every dot twice the size), the
/// image record <c>1Y1100000000000</c> and its name (rotation 1, which images require,
/// and row and column 0, from the label's lower left corner, pp.151-153), <c>Q</c> and
/// the quantity (p.134), and <c>E</c> (p.129). The quantity stops at 9998: "Specifying
/// 9999 as the four-digit quantity results in continuous printing" (p.134). Heat
/// <c>H</c> (00 to 30, p.131) and speed <c>P</c> (a letter, p.133; Table L-1, p.275)
/// go only when set; the speed setting is in whole inches a second, 1 to 20.
/// </para>
/// <para>
/// Each job first deletes the image the last one left (<c>&lt;STX&gt;x</c>, p.34) and
/// packs the module to reclaim its space (<c>&lt;STX&gt;z</c>, p.36). The manual says a
/// deleted file's space is reclaimed only by packing, and that packing is "Valid for
/// I-Class and A-Class only, ignored by all others", so whether a long day of jobs fills
/// module D on other printers is not known. The label's size is the printer's own: DPL
/// sets the printable width in its stored configuration, and finds the length from the
/// gap.
/// </para>
/// </remarks>
internal sealed class DplEncoder : ILabelEncoder
{
    /// <summary>The longest row one record takes: its byte count is two hex digits.</summary>
    public const int MaxRowBytes = 255;

    /// <summary>The name the image is stored under in module D.</summary>
    public const string ImageName = "GUMPTION";

    private const char Stx = '\u0002';

    /// <summary>Table L-1's speeds, A (1 inch a second) to e (20), by half inches to W (12), then by inches.</summary>
    private const string Speeds = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcde";

    public PrinterLanguage Language => PrinterLanguage.Dpl;

    public string FileExtension => ".dpl";

    public (int Min, int Max)? DarknessRange => (0, 30);

    public (int Min, int Max)? SpeedRange => (1, 20);

    public int? MaxWidthDots => MaxRowBytes * 8;

    public string Provenance => "Datamax-O'Neil Class Series II Programmer's Manual 88-2341-01 Rev. L, 2013 (<STX>I p.21, image file Appendix N pp.279-280, image record p.158, record header pp.150-153, <STX>L p.23, D p.128, E p.129, H p.131, P p.133, Q p.134, <STX>x p.34, <STX>z p.36, speeds p.275, modules p.274). Polarity read from the sample on p.280. Not yet run on a printer.";

    /// <summary>The speed letter for a whole number of inches a second.</summary>
    public static char SpeedLetter(int inchesPerSecond) =>
        Speeds[inchesPerSecond <= 12 ? (2 * inchesPerSecond) - 2 : inchesPerSecond + 10];

    public byte[] Encode(MonoBitmap image, int quantity, PrinterProfile printer, int stockWidthDots, int stockHeightDots)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, 9_998);
        if (image.Stride > MaxRowBytes)
        {
            throw new ArgumentException(
                $"DPL carries a label at most {MaxRowBytes * 8} dots wide, and this one is {image.Width}. Print through the printer's Windows driver instead (output \"driver\").",
                nameof(image));
        }

        // 0 = black, unless the printer turns out to print a negative.
        byte[] data = printer.InvertGraphic ? image.Data : ZplEncoder.Invert(image.Data);
        var sb = new StringBuilder((data.Length * 2) + (image.Height * 5) + 256);
        void Line(string s) => sb.Append(s).Append('\r');

        Line($"{Stx}xDG{ImageName}");
        Line($"{Stx}zD");
        Line($"{Stx}IDAF{ImageName}");
        for (int row = 0; row < image.Height; row++)
        {
            sb.Append(CultureInfo.InvariantCulture, $"80{image.Stride:X2}");
            sb.Append(Convert.ToHexString(data, row * image.Stride, image.Stride));
            sb.Append('\r');
        }

        Line("FFFF");
        Line($"{Stx}L");
        Line("D11");
        if (printer.Darkness is { } d)
        {
            Line(string.Create(CultureInfo.InvariantCulture, $"H{d:00}"));
        }

        if (printer.Speed is { } s)
        {
            Line($"P{SpeedLetter(s)}");
        }

        Line($"1Y1100000000000{ImageName}");
        Line(string.Create(CultureInfo.InvariantCulture, $"Q{quantity}"));
        Line("E");
        return Encoding.ASCII.GetBytes(sb.ToString());
    }

    /// <summary>The job with <c>&lt;STX&gt;</c> and <c>&lt;CR&gt;</c> made visible, its image's rows counted rather than shown.</summary>
    public string Describe(byte[] job)
    {
        string text = Encoding.ASCII.GetString(job);
        string start = $"{Stx}IDAF{ImageName}\r";
        int at = text.IndexOf(start, StringComparison.Ordinal);
        if (at >= 0)
        {
            int from = at + start.Length;
            int i = from;
            int rows = 0;
            while (i + 4 <= text.Length && text.AsSpan(i, 2).SequenceEqual("80"))
            {
                i += 4 + (2 * Convert.ToInt32(text.Substring(i + 2, 2), 16)) + 1;
                rows++;
            }

            text = text[..from] + string.Create(CultureInfo.InvariantCulture, $"[{rows} rows]\r") + text[i..];
        }

        return text.Replace(Stx.ToString(), "<STX>", StringComparison.Ordinal).Replace("\r", "<CR>", StringComparison.Ordinal);
    }
}

/// <summary>Describing jobs whose graphic is raw binary: everything else is text.</summary>
internal static class Binary
{
    /// <summary>
    /// Show the job as text with the graphic's bytes elided. The graphic starts after
    /// <paramref name="command"/> and <paramref name="commas"/> commas; its length is
    /// the product of the two numbers before the last of them that are byte width and rows.
    /// </summary>
    public static string Describe(byte[] job, string command, int commas)
    {
        string text = Encoding.Latin1.GetString(job);
        int at = text.IndexOf(command, StringComparison.Ordinal);
        if (at < 0)
        {
            return text;
        }

        int dataStart = at;
        for (int k = 0; k < commas; k++)
        {
            dataStart = text.IndexOf(',', dataStart + 1);
        }

        dataStart++;
        string[] fields = text[(at + command.Length)..(dataStart - 1)].Split(',');
        int width = int.Parse(fields[2], CultureInfo.InvariantCulture);
        int rows = int.Parse(fields[3], CultureInfo.InvariantCulture);
        int length = width * rows;
        return text[..dataStart] + $"[{length} bytes]" + text[(dataStart + length)..];
    }
}
