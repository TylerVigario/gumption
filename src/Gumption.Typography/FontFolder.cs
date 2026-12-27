using System.Collections.Concurrent;
using System.IO;
using System.Security.Cryptography;
using System.Windows.Media;

namespace Gumption.Typography;

/// <summary>Where a face's font comes from (D16).</summary>
public enum FontSource
{
    /// <summary>The fonts installed in Windows on this computer, whichever files they are.</summary>
    Windows,

    /// <summary>Gumption's own fonts, shipped beside it: the same file on every computer.</summary>
    Gumption,

    /// <summary>The fonts in the site's own folder, which go wherever the site is published (D49).</summary>
    Site,
}

/// <summary>
/// A folder of font files that faces are looked up in alone, never falling back to the
/// fonts Windows has, and the SHA-256 each file there must have.
/// </summary>
/// <remarks>
/// A folder's files are known byte for byte, so unlike a font Windows supplies, a changed
/// one can be refused: the face measured is then the face printed. WPF looks a family up
/// in the folder as a collection of its own, so a font Windows has under the same name
/// cannot take its place.
/// </remarks>
/// <param name="Name">How the folder is named in a message, e.g. "Gumption's own fonts".</param>
/// <param name="Path">The folder.</param>
/// <param name="Files">Each file's name and its SHA-256, in lower-case hex.</param>
public sealed record FontFolder(string Name, string Path, IReadOnlyDictionary<string, string> Files)
{
    /// <summary>Whose fonts these are.</summary>
    public FontSource Source { get; init; } = FontSource.Gumption;

    private static readonly ConcurrentDictionary<(string Path, long Length, DateTime Written), string> Hashes = new();

    /// <summary>A family looked up in this folder only.</summary>
    public FontFamily Family(string family) =>
        new(new Uri(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(Path)) + System.IO.Path.DirectorySeparatorChar), "./#" + family);

    /// <summary>
    /// Null when <paramref name="file"/> is one of this folder's files with the hash it
    /// must have; otherwise why not.
    /// </summary>
    public string? Check(string file)
    {
        string name = System.IO.Path.GetFileName(file);
        string folder = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(Path));
        if (!string.Equals(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(file)), folder, StringComparison.OrdinalIgnoreCase))
        {
            return $"it came from {file}, not from {Name} in {folder}";
        }

        // WPF reports a font's path in capitals; a message names the file as the folder does.
        if (Files.Keys.FirstOrDefault(known => string.Equals(known, name, StringComparison.OrdinalIgnoreCase)) is not { } known)
        {
            return $"{name} is not one of {Name}";
        }

        string actual = Sha256(file);
        return string.Equals(actual, Files[known], StringComparison.OrdinalIgnoreCase)
            ? null
            : $"{known} in {Name} has changed: it is not the file that was shipped, so it is not the face that was measured";
    }

    /// <summary>A file's SHA-256 in lower-case hex, read once while it is unchanged.</summary>
    public static string Sha256(string file)
    {
        var info = new FileInfo(file);
        return Hashes.GetOrAdd((info.FullName, info.Length, info.LastWriteTimeUtc), _ =>
        {
            using FileStream stream = File.OpenRead(info.FullName);
            return Convert.ToHexStringLower(SHA256.HashData(stream));
        });
    }
}

/// <summary>
/// Gumption's own fonts (D16), shipped in <c>fonts</c> beside it, unmodified:
/// third_party/noto-sans says what they are and from where.
/// </summary>
public static class GumptionFonts
{
    /// <summary>The families a face can take from Gumption.</summary>
    public static IReadOnlyList<string> Families { get; } = ["Noto Sans"];

    /// <summary>The folder, and the hash of each file in it. A file that differs is refused.</summary>
    public static FontFolder Folder { get; } = new(
        "Gumption's own fonts",
        System.IO.Path.Combine(AppContext.BaseDirectory, "fonts"),
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["NotoSans-Regular.ttf"] = "f3961a9cde016d41a4879aecda1474d3a36d6bf54fa0e4643de029cc2248b0e8",
            ["NotoSans-Bold.ttf"] = "87cb2d84472a7d66da659ee47b6cdb9552326e8c128245231f191b6ac72529d9",
        });
}
