using System.IO;
using System.Numerics;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Gumption.Rendering;

/// <summary>
/// A 1-bit image in printer dots: what a thermal head actually prints.
/// </summary>
/// <remarks>
/// Rows top to bottom, each <see cref="Stride"/> bytes, the most significant bit the
/// leftmost dot, <b>1 = black</b>. That is the layout SATO's examples for the
/// <c>&lt;G&gt;</c> graphic command imply, so an SBPL job is this array written out.
/// </remarks>
public sealed class MonoBitmap
{
    public MonoBitmap(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);
        Width = width;
        Height = height;
        Stride = (width + 7) / 8;
        Data = new byte[Stride * height];
    }

    public int Width { get; }

    public int Height { get; }

    public int Stride { get; }

    public byte[] Data { get; }

    public bool this[int x, int y]
    {
        get => (Data[(y * Stride) + (x >> 3)] & (0x80 >> (x & 7))) != 0;
        set
        {
            int i = (y * Stride) + (x >> 3);
            byte mask = (byte)(0x80 >> (x & 7));
            Data[i] = value ? (byte)(Data[i] | mask) : (byte)(Data[i] & ~mask);
        }
    }

    /// <summary>How many dots are black in only one of this and <paramref name="other"/>, which must be as large.</summary>
    public int DotsApart(MonoBitmap other)
    {
        if (Width != other.Width || Height != other.Height)
        {
            throw new ArgumentException($"{other.Width} x {other.Height} dots cannot be held against {Width} x {Height}", nameof(other));
        }

        int n = 0;
        for (int i = 0; i < Data.Length; i++)
        {
            n += BitOperations.PopCount((uint)(Data[i] ^ other.Data[i]));
        }

        return n;
    }

    public int BlackDots()
    {
        int n = 0;
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (this[x, y])
                {
                    n++;
                }
            }
        }

        return n;
    }

    /// <summary>Fill a rectangle with black, clipped to the bitmap.</summary>
    public void FillRect(int x, int y, int width, int height)
    {
        int x0 = Math.Max(0, x);
        int y0 = Math.Max(0, y);
        int x1 = Math.Min(Width, x + width);
        int y1 = Math.Min(Height, y + height);
        for (int yy = y0; yy < y1; yy++)
        {
            for (int xx = x0; xx < x1; xx++)
            {
                this[xx, yy] = true;
            }
        }
    }

    /// <summary>
    /// Threshold 32-bit BGRA pixels (premultiplied, over white) to black and white.
    /// Rendering is aliased, so almost every pixel is already pure; the threshold only
    /// decides the few that are not.
    /// </summary>
    public static MonoBitmap FromPbgra32(byte[] pixels, int width, int height, int threshold = 128)
    {
        var mono = new MonoBitmap(width, height);
        for (int y = 0; y < height; y++)
        {
            int row = y * width * 4;
            for (int x = 0; x < width; x++)
            {
                int p = row + (x * 4);
                int b = pixels[p];
                int g = pixels[p + 1];
                int r = pixels[p + 2];
                int a = pixels[p + 3];

                // Composite premultiplied colour over white.
                int lum = ((r * 299) + (g * 587) + (b * 114)) / 1000;
                int over = lum + (255 - a);
                if (over < threshold)
                {
                    mono[x, y] = true;
                }
            }
        }

        return mono;
    }

    /// <summary>Half a turn, for a printer that feeds labels upside down to the design.</summary>
    public MonoBitmap Rotate180()
    {
        var r = new MonoBitmap(Width, Height);
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                if (this[x, y])
                {
                    r[Width - 1 - x, Height - 1 - y] = true;
                }
            }
        }

        return r;
    }

    /// <summary>
    /// A copy padded with white to whole multiples of <paramref name="block"/> dots in
    /// both directions. SBPL graphics are sized in 8-dot units, so an unpadded height
    /// would make the byte count wrong.
    /// </summary>
    public MonoBitmap PadTo(int block)
    {
        int w = (Width + block - 1) / block * block;
        int h = (Height + block - 1) / block * block;
        if (w == Width && h == Height)
        {
            return this;
        }

        var padded = new MonoBitmap(w, h);
        for (int y = 0; y < Height; y++)
        {
            Buffer.BlockCopy(Data, y * Stride, padded.Data, y * padded.Stride, Stride);
        }

        // Clear any bits past the original width in the last source byte of each row.
        int spare = (Stride * 8) - Width;
        if (spare > 0)
        {
            byte keep = (byte)(0xFF << spare);
            for (int y = 0; y < Height; y++)
            {
                padded.Data[(y * padded.Stride) + Stride - 1] &= keep;
            }
        }

        return padded;
    }

    /// <summary>
    /// As a WPF image: black where printed, <paramref name="paper"/> elsewhere --
    /// transparent to lay over the stock artwork in a preview, white for a file.
    /// </summary>
    public BitmapSource ToBitmapSource(double dpi, Color paper)
    {
        var palette = new BitmapPalette([paper, Colors.Black]);
        var source = BitmapSource.Create(Width, Height, dpi, dpi, PixelFormats.Indexed1, palette, Data, Stride);
        source.Freeze();
        return source;
    }

    public void SavePng(string path, double dpi) => Sta.Run(() =>
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(ToBitmapSource(dpi, Colors.White)));
        using FileStream stream = File.Create(path);
        encoder.Save(stream);
        return path;
    });
}
