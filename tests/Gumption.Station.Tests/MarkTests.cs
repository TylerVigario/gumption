using System.Buffers.Binary;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// Gumption's icon (D13). Windows picks an icon's size by the display's scale, and scales a
/// size the file lacks from another, blurring it; so the file holds every size Windows asks
/// for, each drawn at that size. And Gumption.exe carries this file, not an older one: every
/// window shows its program's icon, so a stale one would be on every screen.
/// </summary>
public sealed class MarkTests
{
    private static readonly int[] Sizes = [16, 20, 24, 32, 40, 48, 64, 256];

    private static readonly byte[] PngSignature = [0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A];

    private sealed record Image(int Size, byte[] Png);

    /// <summary>An icon file's images: a header, a 16-byte entry each (a size of 256 written as 0), then the data.</summary>
    private static List<Image> Images(byte[] ico)
    {
        Assert.Equal(0, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(0)));
        Assert.Equal(1, BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2)));
        int count = BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4));
        var images = new List<Image>();
        for (int i = 0; i < count; i++)
        {
            ReadOnlySpan<byte> entry = ico.AsSpan(6 + 16 * i, 16);
            int width = entry[0] == 0 ? 256 : entry[0];
            int height = entry[1] == 0 ? 256 : entry[1];
            Assert.Equal(width, height);
            int length = (int)BinaryPrimitives.ReadUInt32LittleEndian(entry[8..]);
            int offset = (int)BinaryPrimitives.ReadUInt32LittleEndian(entry[12..]);
            images.Add(new Image(width, ico.AsSpan(offset, length).ToArray()));
        }
        return images;
    }

    private static List<Image> Icon() => Images(File.ReadAllBytes(Path.Combine(Repo.Root, "assets", "mark", "gumption.ico")));

    [Fact]
    public void TheIconHoldsEverySizeWindowsAsksForEachDrawnAtItsSize()
    {
        List<Image> images = Icon();

        Assert.Equal(Sizes, images.Select(image => image.Size));
        foreach (Image image in images)
        {
            // Each is a PNG, whose header gives the size it was drawn at.
            Assert.True(image.Png.AsSpan().StartsWith(PngSignature), $"The {image.Size} px image is not a PNG.");
            Assert.Equal(image.Size, (int)BinaryPrimitives.ReadUInt32BigEndian(image.Png.AsSpan(16)));
            Assert.Equal(image.Size, (int)BinaryPrimitives.ReadUInt32BigEndian(image.Png.AsSpan(20)));
        }
    }

    [Fact]
    public void GumptionExeCarriesTheIcon()
    {
        // The build stores each image whole among the program's resources.
        byte[] program = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Gumption.exe"));

        foreach (Image image in Icon())
        {
            Assert.True(program.AsSpan().IndexOf(image.Png) >= 0, $"Gumption.exe does not carry the icon's {image.Size} px image.");
        }
    }
}
