using System.Security.Cryptography;
using System.Text;
using System.Windows.Markup;
using System.Windows.Media;
using Gumption.Typography;

namespace Gumption.Configuration;

/// <summary>
/// A site's own fonts (D49): the font files in <c>fonts</c> beside its gumption.jsonc, which
/// a face takes with <c>"source": "site"</c> and a shared site publishes with the rest.
/// </summary>
/// <remarks>
/// WPF reads a folder's fonts once and never looks again, so a font added later is not found
/// until the program ends; and it keeps a font file it has used mapped, so the file cannot be
/// written over. So the site's folder is never given to it. The fonts are copied to a folder
/// named by their contents, whole before WPF is told of it and never changed after: another
/// set of fonts is another folder, and the site's own files stay free.
/// </remarks>
/// <param name="siteFolder">The site's folder, holding its gumption.jsonc.</param>
public sealed class SiteFonts(string siteFolder)
{
    public const string FolderName = "fonts";

    private const string Name = "this setup's fonts";

    private static readonly Lock Copying = new();

    /// <summary>The kinds of font file WPF reads from a folder.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [".ttf", ".otf", ".ttc"];

    /// <summary>Where the site keeps its fonts, whether or not it has any.</summary>
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetFullPath(siteFolder), FolderName);

    /// <summary>Where the copies WPF reads are, one folder for each set of fonts.</summary>
    internal static string CopiesFolder => System.IO.Path.Combine(System.IO.Path.GetTempPath(), "Gumption", "fonts");

    /// <summary>
    /// The site's fonts as faces look them up, holding none when the site has none or they
    /// cannot be read, with <paramref name="problem"/> saying why.
    /// </summary>
    public FontFolder Folder(out string? problem)
    {
        problem = null;
        try
        {
            Dictionary<string, string> files = Files().ToDictionary(f => System.IO.Path.GetFileName(f), FontFolder.Sha256, StringComparer.OrdinalIgnoreCase);
            if (files.Count > 0)
            {
                return new FontFolder(Name, Copy(files), files) { Source = FontSource.Site };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problem = ex.Message;
        }

        return new FontFolder(Name, System.IO.Path.Combine(CopiesFolder, "none"), new Dictionary<string, string>()) { Source = FontSource.Site };
    }

    /// <summary>The families a face can take from the site.</summary>
    public IReadOnlyList<string> Families()
    {
        FontFolder folder = Folder(out _);
        return folder.Files.Count == 0 ? [] : FamiliesIn(folder.Path + System.IO.Path.DirectorySeparatorChar);
    }

    /// <summary>
    /// Copy a font file into the site. False when the site has that very file already.
    /// </summary>
    /// <exception cref="IOException">The site has another file of that name, or the file could not be copied.</exception>
    public bool Add(string file)
    {
        string to = System.IO.Path.Combine(Path, System.IO.Path.GetFileName(file));
        if (File.Exists(to))
        {
            return FontFolder.Sha256(to) == FontFolder.Sha256(file)
                ? false
                : throw new IOException($"the setup has another font file named {System.IO.Path.GetFileName(to)}, which its designs may use; rename the new one first");
        }

        Directory.CreateDirectory(Path);
        string temp = $"{to}.{Guid.NewGuid():N}.tmp";
        try
        {
            File.Copy(file, temp);
            File.Move(temp, to);
        }
        finally
        {
            File.Delete(temp);
        }

        return true;
    }

    /// <summary>The families in a font file, or in a folder of them whose name ends in a separator, by their English names.</summary>
    internal static IReadOnlyList<string> FamiliesIn(string location) =>
        [.. Fonts.GetFontFamilies(location)
            .Select(f => f.FamilyNames.TryGetValue(XmlLanguage.GetLanguage("en-us"), out string? english) ? english : f.FamilyNames.Values.FirstOrDefault())
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)];

    private IEnumerable<string> Files() =>
        !Directory.Exists(Path) ? [] : Directory.EnumerateFiles(Path)
            .Where(f => Extensions.Contains(System.IO.Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folder of copies for these files, made if it is not there, and mended if something was cleared from it.</summary>
    private string Copy(Dictionary<string, string> files)
    {
        string set = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', files.Select(f => $"{f.Key.ToLowerInvariant()} {f.Value}")))));
        string folder = System.IO.Path.Combine(CopiesFolder, set[..32]);
        lock (Copying)
        {
            if (!Directory.Exists(folder))
            {
                string partial = $"{folder}.{Guid.NewGuid():N}";
                Directory.CreateDirectory(partial);
                foreach (string name in files.Keys)
                {
                    File.Copy(System.IO.Path.Combine(Path, name), System.IO.Path.Combine(partial, name));
                }

                try
                {
                    Directory.Move(partial, folder);
                }
                catch (IOException) when (Directory.Exists(folder))
                {
                    Directory.Delete(partial, recursive: true); // Another Gumption made it first.
                }
            }

            foreach (string name in files.Keys)
            {
                string copy = System.IO.Path.Combine(folder, name);
                if (!File.Exists(copy))
                {
                    File.Copy(System.IO.Path.Combine(Path, name), copy);
                }
            }
        }

        return folder;
    }
}

/// <summary>What a font file says of itself, for whoever is about to give it to other computers.</summary>
/// <param name="Path">The file.</param>
/// <param name="Name">The face, e.g. "Georgia Bold".</param>
/// <param name="Families">The families in it, as a face names them.</param>
/// <param name="Weight">Its weight, as a face names it.</param>
/// <param name="Stretch">Its width, as a face names it.</param>
/// <param name="Rights">What the font lets be done with it inside a document, in words (OS/2 fsType).</param>
/// <param name="License">Its licence, as the font has it, or null.</param>
public sealed record FontFile(string Path, string Name, IReadOnlyList<string> Families, string Weight, string Stretch, string Rights, string? License)
{
    /// <summary>Whether it is in Windows' own Fonts folder, where the fonts that come with Windows are, and others installed since.</summary>
    public bool IsFromWindows => SiteFolder.IsInside(Path, Environment.GetFolderPath(Environment.SpecialFolder.Fonts));

    /// <summary>Read a font file; null with <paramref name="problem"/> saying why when it is not one that can print.</summary>
    public static FontFile? Read(string path, out string? problem)
    {
        problem = null;
        string file = System.IO.Path.GetFileName(path);
        if (!SiteFonts.Extensions.Contains(System.IO.Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
        {
            problem = $"{file} is not a TrueType or OpenType font file ({string.Join(", ", SiteFonts.Extensions)})";
            return null;
        }

        try
        {
            string full = System.IO.Path.GetFullPath(path);
            var face = new GlyphTypeface(new Uri(full));
            IReadOnlyList<string> families = SiteFonts.FamiliesIn(full);
            if (families.Count > 0)
            {
                string family = face.Win32FamilyNames.Values.FirstOrDefault() ?? families[0];
                return new FontFile(
                    full,
                    $"{family} {face.Win32FaceNames.Values.FirstOrDefault()}".Trim(),
                    families,
                    face.Weight.ToString(),
                    face.Stretch.ToString(),
                    Say(face.EmbeddingRights),
                    face.LicenseDescriptions.Values.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l))?.Trim());
            }

            problem = $"{file} has no font Windows can print with";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or NotSupportedException or ArgumentException or NullReferenceException)
        {
            // WPF throws the last of these for a file it was once told of before it was there.
            problem = $"{file} cannot be read as a font: {ex.Message}";
        }

        return null;
    }

    private static string Say(FontEmbeddingRight right) => right switch
    {
        FontEmbeddingRight.Installable or FontEmbeddingRight.InstallableButNoSubsetting
            or FontEmbeddingRight.InstallableButWithBitmapsOnly or FontEmbeddingRight.InstallableButNoSubsettingAndWithBitmapsOnly =>
            "may be installed on other computers with a document, under the same licence",
        FontEmbeddingRight.RestrictedLicense => "must not be given to anyone without its owner's permission",
        _ => "may go to other computers only inside a document, for as long as it is open",
    };

    public override string ToString() => Name;
}
