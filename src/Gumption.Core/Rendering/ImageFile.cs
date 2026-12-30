using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Windows.Media.Imaging;

namespace Gumption.Rendering;

/// <summary>
/// Reads an image file a configuration names: a logo, an image zone, a stock's artwork.
/// One that is missing, or that WPF cannot decode, is reported with its reason rather than
/// thrown, so a wrong file costs its picture and never the screen or the label.
/// </summary>
/// <remarks>
/// WPF decodes PNG, JPEG, BMP, GIF, TIFF and the other formats Windows has a codec for. An
/// SVG, a PDF or a damaged file is refused with <see cref="NotSupportedException"/>, a
/// <see cref="FormatException"/> (<c>FileFormatException</c>), or a COM error from the codec.
/// </remarks>
public static class ImageFile
{
    /// <summary>What a configuration may name.</summary>
    public const string Formats = "PNG, JPEG, BMP, GIF or TIFF";

    /// <summary>What files of those formats are called.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff"];

    private static readonly ConcurrentDictionary<string, ((long Length, DateTime Written) Stamp, string? Problem)> Checked =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The image at <paramref name="path"/>, decoded to at most
    /// <paramref name="decodePixelWidth"/> pixels wide when given; null with
    /// <paramref name="problem"/> saying why when it cannot be read.
    /// </summary>
    public static BitmapSource? TryLoad(string path, out string? problem, int? decodePixelWidth = null)
    {
        problem = null;
        if (!File.Exists(path))
        {
            problem = $"\"{path}\" does not exist";
            return null;
        }

        try
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (decodePixelWidth is { } width)
            {
                image.DecodePixelWidth = width;
            }

            image.UriSource = new Uri(path);
            image.EndInit();
            image.Freeze();
            return image;
        }
        catch (Exception ex) when (ex is NotSupportedException or FormatException or IOException
                                       or UnauthorizedAccessException or COMException or ArgumentException)
        {
            problem = $"\"{path}\" is not an image Gumption can read ({Formats}): {ex.Message}";
            return null;
        }
    }

    /// <summary>Why the image at <paramref name="path"/> cannot be read, or null when it can.</summary>
    /// <remarks>
    /// Decoded small, which reads the whole file without holding a full-size picture. The
    /// Design screen checks the configuration after every edit, so the answer is kept for as
    /// long as the file's size and time of writing stay the same.
    /// </remarks>
    public static string? Problem(string path)
    {
        var file = new FileInfo(path);
        if (!file.Exists)
        {
            Checked.TryRemove(path, out _);
            return $"\"{path}\" does not exist";
        }

        (long Length, DateTime Written) stamp = (file.Length, file.LastWriteTimeUtc);
        if (Checked.TryGetValue(path, out ((long Length, DateTime Written) Stamp, string? Problem) known) && known.Stamp == stamp)
        {
            return known.Problem;
        }

        _ = TryLoad(path, out string? problem, decodePixelWidth: 16);
        Checked[path] = (stamp, problem);
        return problem;
    }
}
