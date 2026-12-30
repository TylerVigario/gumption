using System.Text.Json;
using Gumption.Configuration;
using Gumption.Rendering;

namespace Gumption.Sharing;

/// <summary>What one publish pertains to (D73): the screen it is made from.</summary>
public enum SiteScope
{
    /// <summary>The designs and their stocks, with their pictures and fonts: what the Design screen edits.</summary>
    Designs,

    /// <summary>The stations, with their lists, and the rest of the setup: what Stations edits.</summary>
    Stations,
}

public enum SiteChangeKind
{
    Added,
    Changed,
    Deleted,
}

/// <summary>A file of a working copy that is not as it was published.</summary>
/// <param name="Path">Its path in the site, with <c>/</c>.</param>
/// <param name="Kind">What was done to it here.</param>
/// <param name="Both">Whether someone else has published a change to it as well, since this copy of it was made.</param>
public sealed record SiteChange(string Path, SiteChangeKind Kind, bool Both);

/// <summary>What the screens call a file of a site.</summary>
/// <param name="What">What it is, such as <c>design</c>.</param>
/// <param name="Name">Its name, or null for the one there is only one of.</param>
public sealed record SitePart(string What, string? Name)
{
    /// <summary>More than one of it.</summary>
    public string Many => What.EndsWith('s') ? What : $"{What}s";

    /// <summary><c>the design "Shelf label"</c>.</summary>
    public override string ToString() => Name is null ? $"the {What}" : $"the {What} \"{Name}\"";
}

/// <summary>What each file of a site is: which screen publishes it, and what the screens call it.</summary>
public static class SiteParts
{
    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>
    /// The screen a file is published from. A picture is a design's, whether or not a design
    /// still names it, except the logo, which the station shows.
    /// </summary>
    public static SiteScope ScopeOf(string path, LabelConfig config) =>
        IsIn(path, SiteFonts.FolderName) || IsDesign(path, config) || (IsPicture(path) && !IsNamed(path, config, config.Branding?.Logo))
            ? SiteScope.Designs
            : SiteScope.Stations;

    /// <summary>What a file holds, as the screens name it.</summary>
    /// <param name="path">The file.</param>
    /// <param name="config">The site.</param>
    /// <param name="folders">Copies of the site to read the name from, the first that has the file.</param>
    public static SitePart PartOf(string path, LabelConfig config, params IEnumerable<string?> folders)
    {
        string file = path[(path.LastIndexOf('/') + 1)..];
        if (string.Equals(path, SiteFolder.ConfigFileName, StringComparison.OrdinalIgnoreCase))
        {
            return new SitePart("setup's own settings", null);
        }

        if (IsDesign(path, config))
        {
            bool stock = path.Split('/') is [.., var folder, _] && folder.Equals(DesignStore.StocksFolder, StringComparison.OrdinalIgnoreCase);
            return new SitePart(stock ? "stock" : "design", NameIn(path, folders));
        }

        if (IsStation(path))
        {
            return new SitePart("station", NameIn(path, folders));
        }

        string what =
            IsIn(path, SiteFonts.FolderName) ? "font"
            : IsPicture(path) ? "picture"
            : config.Stations.Any(s => IsNamed(path, config, s.Products.Path)) ? "product list"
            : config.Stations.Any(s => IsNamed(path, config, s.Products.ItemValues)) ? "item values"
            : "file";
        return new SitePart(what, file);
    }

    /// <summary>Whether a file is a station's.</summary>
    public static bool IsStation(string path) => IsIn(path, StationStore.Folder) && path.Split('/').Length == 2;

    private static bool IsDesign(string path, LabelConfig config) =>
        config.DesignFolderPath is { } folder && SiteFolder.IsInside(Full(path, config), folder);

    private static bool IsPicture(string path) => ImageFile.Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    private static bool IsIn(string path, string folder) => path.StartsWith(folder + "/", StringComparison.OrdinalIgnoreCase);

    private static bool IsNamed(string path, LabelConfig config, string? named) =>
        named is { Length: > 0 } && string.Equals(Path.GetFullPath(config.ResolvePath(named)), Full(path, config), StringComparison.OrdinalIgnoreCase);

    private static string Full(string path, LabelConfig config) => Path.GetFullPath(Path.Combine(config.BaseDirectory, path));

    private static string NameIn(string path, IEnumerable<string?> folders)
    {
        string id = Path.GetFileNameWithoutExtension(path);
        foreach (string folder in folders.OfType<string>())
        {
            string file = Path.Combine(folder, path);
            if (!File.Exists(file))
            {
                continue;
            }

            try
            {
                using JsonDocument json = JsonDocument.Parse(File.ReadAllBytes(file), Lenient);
                return json.RootElement.ValueKind == JsonValueKind.Object
                    && json.RootElement.EnumerateObject().FirstOrDefault(p => p.Name.Equals("name", StringComparison.OrdinalIgnoreCase)).Value is { ValueKind: JsonValueKind.String } name
                    && name.GetString() is { Length: > 0 } said ? said : id;
            }
            catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
            {
                return id;
            }
        }

        return id;
    }
}
