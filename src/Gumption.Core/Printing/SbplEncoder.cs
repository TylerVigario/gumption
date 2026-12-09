using System.Globalization;
using System.Text;
using Gumption.Configuration;
using Gumption.Rendering;

namespace Gumption.Printing;

/// <summary>
/// Wraps a 1-bit label image in an SBPL job for a SATO printer.
/// </summary>
/// <remarks>
/// <para>
/// Source: SATO, <i>CL4NX Plus / CL6NX Plus Programming Reference</i> (2020) --
/// <c>&lt;A&gt;</c>/<c>&lt;Z&gt;</c> pp.25-26, <c>&lt;A1&gt;</c> pp.329-331, <c>&lt;V&gt;</c>/<c>&lt;H&gt;</c>
/// pp.32-34, <c>&lt;G&gt;</c> pp.319-320, <c>&lt;Q&gt;</c> p.27, <c>&lt;#E&gt;</c> pp.327-328,
/// <c>&lt;CS&gt;</c> pp.323-324.
/// </para>
/// <para>
/// Status: <b>run on one printer</b>, a CL4NX Plus at 305 dpi on USB, 2026-12-08. With every
/// default below (STX/ETX on, hex graphic, the leftmost dot the highest bit, a 1 bit black,
/// the media size sent), the test pattern and product labels printed one label per job,
/// readable and at scale. Other SATO models and firmware are unrun.
/// </para>
/// <para>What the manual states and this relies on:</para>
/// <list type="bullet">
/// <item><c>&lt;A1&gt;VaaaaaHbbbb</c>: label height first, then width, in dots; width at most 1248.</item>
/// <item><c>&lt;G&gt;Hbbbccc</c>: bbb is the width in bytes of 8 dots (at most 156), ccc the height in 8-dot units (at most 600);
/// the data is bbb x ccc x 8 bytes. Rows top to bottom, a 1 bit printed -- from SATO's examples.</item>
/// <item><c>&lt;#E&gt;</c> darkness (1-5) and <c>&lt;CS&gt;</c> speed (2-14) <b>persist through power-off</b>, so they are sent
/// only when configured. The printers' current settings are unread.</item>
/// </list>
/// <para>
/// Inferred, not stated, and each a setting rather than a guess baked in. All three
/// defaults held on the CL4NX Plus above:
/// </para>
/// <list type="bullet">
/// <item>The most significant bit is the leftmost dot (SATO's older CT400 manual shows it; the CL4NX Plus manual is silent) --
/// see <see cref="SbplOptions.ReverseBitOrder"/>.</item>
/// <item>A 1 bit is black (SATO's examples) -- see <see cref="PrinterProfile.InvertGraphic"/>.</item>
/// <item>Whether STX/ETX framing is needed under the USB default protocol, Status4 -- see <see cref="SbplOptions.StxEtx"/>.</item>
/// </list>
/// <para>
/// Rotation is applied to the bitmap before encoding, not with <c>&lt;%&gt;</c>, whose 180 case
/// moves the anchor up and to the left of the given position. The image is placed at
/// V1 H1, the base reference point, and calibration lives in the station offset.
/// </para>
/// </remarks>
public static class SbplEncoder
{
    public const byte Esc = 0x1B;
    public const byte Stx = 0x02;
    public const byte Etx = 0x03;

    /// <summary>Largest graphic width the command accepts: 156 bytes, 1248 dots.</summary>
    public const int MaxWidthBytes = 156;

    /// <summary>Largest graphic height: 600 units of 8 dots, 4800 dots.</summary>
    public const int MaxHeightUnits = 600;

    public static byte[] Encode(MonoBitmap label, int quantity, PrinterProfile printer, int stockWidthDots, int stockHeightDots)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(quantity, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, 999_999);

        MonoBitmap image = label.PadTo(8);
        int widthBytes = image.Stride;
        int heightUnits = image.Height / 8;

        if (widthBytes > MaxWidthBytes || heightUnits > MaxHeightUnits)
        {
            throw new InvalidOperationException(
                $"the label is {image.Width} x {image.Height} dots; one SBPL graphic holds at most " +
                $"{MaxWidthBytes * 8} x {MaxHeightUnits * 8}");
        }

        if (stockWidthDots > printer.MaxWidthDots)
        {
            throw new InvalidOperationException(
                $"stock width {stockWidthDots} dots is over this printer's maximum of {printer.MaxWidthDots} (printer.maxWidthDots)");
        }

        SbplOptions options = printer.Sbpl;
        byte[] data = printer.InvertGraphic ? ZplEncoder.Invert(image.Data) : image.Data;
        if (options.ReverseBitOrder)
        {
            data = ReverseBits(data);
        }

        var job = new MemoryStream(data.Length * 2 + 128);

        if (options.StxEtx)
        {
            job.WriteByte(Stx);
        }

        Command(job, "A");

        if (options.SendMediaSize)
        {
            Command(job, $"A1V{stockHeightDots:00000}H{stockWidthDots:0000}");
        }

        if (printer.Darkness is { } darkness)
        {
            Command(job, $"#E{darkness}");
        }

        if (printer.Speed is { } speed)
        {
            Command(job, $"CS{speed:00}");
        }

        Command(job, "V00001");
        Command(job, "H0001");

        if (options.Graphic == SbplGraphicEncoding.Hex)
        {
            Command(job, $"GH{widthBytes:000}{heightUnits:000}");
            byte[] hex = Encoding.ASCII.GetBytes(Convert.ToHexString(data));
            job.Write(hex);
        }
        else
        {
            Command(job, $"GB{widthBytes:000}{heightUnits:000}");
            job.Write(data);
        }

        Command(job, $"Q{quantity:000000}");
        Command(job, "Z");

        if (options.StxEtx)
        {
            job.WriteByte(Etx);
        }

        return job.ToArray();
    }

    private static void Command(Stream s, string command)
    {
        s.WriteByte(Esc);
        s.Write(Encoding.ASCII.GetBytes(command));
    }

    /// <summary>Each byte with its bits in the opposite order, so the leftmost dot is the lowest bit.</summary>
    internal static byte[] ReverseBits(byte[] data)
    {
        byte[] reversed = new byte[data.Length];
        for (int i = 0; i < data.Length; i++)
        {
            byte b = data[i];
            byte r = 0;
            for (int bit = 0; bit < 8; bit++)
            {
                r = (byte)((r << 1) | ((b >> bit) & 1));
            }

            reversed[i] = r;
        }

        return reversed;
    }

    /// <summary>The job with ESC, STX and ETX made visible, for logs and inspection. Graphic data is elided.</summary>
    public static string Describe(byte[] job)
    {
        var sb = new StringBuilder();
        int i = 0;
        while (i < job.Length)
        {
            byte b = job[i];
            if (b == Esc)
            {
                sb.Append("<ESC>");
                i++;
                if (i + 1 < job.Length && job[i] == (byte)'G' && (job[i + 1] == (byte)'H' || job[i + 1] == (byte)'B'))
                {
                    string head = Encoding.ASCII.GetString(job, i, 8);
                    int bytes = int.Parse(head[2..5], CultureInfo.InvariantCulture) * int.Parse(head[5..8], CultureInfo.InvariantCulture) * 8;
                    int length = job[i + 1] == (byte)'H' ? bytes * 2 : bytes;
                    sb.Append(head).Append(CultureInfo.InvariantCulture, $"[{length} bytes of graphic data]");
                    i += 8 + length;
                }

                continue;
            }

            sb.Append(b switch
            {
                Stx => "<STX>",
                Etx => "<ETX>",
                _ => ((char)b).ToString(),
            });
            i++;
        }

        return sb.ToString();
    }
}
