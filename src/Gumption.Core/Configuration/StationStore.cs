using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Gumption.Configuration;

/// <summary>
/// Stations as files: <c>stations/&lt;id&gt;.json</c> beside the configuration, one station
/// per file, which Gumption writes as it writes designs (D14).
/// </summary>
/// <remarks>
/// <para>
/// A station may still be written in <c>gumption.jsonc</c>'s <c>stations</c>, where every
/// station was before D14. Both load; an id in both is an error, because whoever edits one
/// by hand would trust the other.
/// </para>
/// <para>
/// A station's file is plain JSON written by <see cref="Serialize"/>, with only what
/// differs from the defaults, as a person writes one by hand; comments they add would be
/// lost on the next save. Paths in it resolve against the site, as they do in
/// <c>gumption.jsonc</c>.
/// </para>
/// </remarks>
public static class StationStore
{
    public const string Folder = "stations";

    /// <summary>
    /// A design's options, leaving out what a station's author left as it was: a property
    /// at its default, and also a section or map with nothing changed in it, such as an
    /// untouched <c>offline</c> or an empty <c>templateCodes</c>. A computer's own settings
    /// are written with the design's options, which keep every printer setting.
    /// </summary>
    public static JsonSerializerOptions WriteOptions { get; } = new(DesignStore.WriteOptions)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver { Modifiers = { OmitDefaults, UnknownSettings.Keep } },
    };

    /// <summary>A station's parts as they are when nothing is set, to compare against.</summary>
    private static readonly Dictionary<Type, object> Prototypes = new()
    {
        [typeof(StationProfile)] = new StationProfile
        {
            Id = string.Empty, Name = string.Empty, Template = string.Empty,
            Printer = new PrinterProfile(), Products = new ProductSourceSpec(),
        },
        [typeof(PrinterProfile)] = new PrinterProfile(),
        [typeof(SbplOptions)] = new SbplOptions(),
        [typeof(Calibration)] = new Calibration(),
        [typeof(ProductSourceSpec)] = new ProductSourceSpec(),
        [typeof(OdbcSpec)] = new OdbcSpec(),
        [typeof(OfflineSpec)] = new OfflineSpec(),
        [typeof(FactsSpec)] = new FactsSpec { Table = string.Empty },
        [typeof(ItemRule)] = new ItemRule { Step = RuleStep.Quantity },
        [typeof(RuleCase)] = new RuleCase(),
    };

    /// <summary>A station as its file holds it.</summary>
    public static string Serialize(StationProfile station) =>
        JsonSerializer.Serialize(station, WriteOptions) + Environment.NewLine;

    /// <summary>The folder a site's station files are in.</summary>
    public static string FolderPath(LabelConfig config) => config.ResolvePath(Folder);

    /// <summary>Read every station file of the site into its configuration.</summary>
    internal static void LoadInto(LabelConfig config, List<ConfigIssue> issues)
    {
        foreach (string file in DesignStore.Files(FolderPath(config)))
        {
            if (DesignStore.Read<StationProfile>(file, issues, Shown(config, file)) is { } station)
            {
                station.SourceFile = file;
                config.Stations.Add(station);
            }
        }
    }

    /// <summary>
    /// Writes <paramref name="station"/> to its file: the one it was read from, or
    /// <c>stations/&lt;id&gt;.json</c> for a new station. A station's id never changes once it
    /// is made (D14), so a save never renames or deletes a file, and a new station is never
    /// written over a file already there, whatever that file holds.
    /// </summary>
    /// <returns>The file written.</returns>
    public static string Save(LabelConfig config, StationProfile station)
    {
        string path = station.SourceFile ?? PathFor(config, station.Id);
        if (station.SourceFile is null && File.Exists(path))
        {
            throw new InvalidOperationException($"{Shown(config, path)} already exists, so the new station \"{station.Id}\" is not saved over it");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Write beside, then replace: a failed write never leaves a half-written station.
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(station));
        File.Move(temp, path, overwrite: true);

        station.SourceFile = path;
        return path;
    }

    /// <summary>
    /// Moves a station written in <c>gumption.jsonc</c> to its own file (D14): the file is
    /// written, then the station's entry, with the comments inside it and directly above
    /// it, leaves <c>gumption.jsonc</c>. Both are made ready before either is written; if
    /// <c>gumption.jsonc</c> still cannot be replaced, the new file is taken away again, so
    /// the station is never defined twice.
    /// </summary>
    /// <param name="station">The station as it is to be saved, which may differ from its entry in <c>gumption.jsonc</c>.</param>
    /// <returns>The station's file.</returns>
    public static string MoveOut(LabelConfig config, StationProfile station)
    {
        string configFile = config.SourceFile
            ?? throw new InvalidOperationException("the configuration was not read from a file, so its stations cannot be moved out of it");
        string path = PathFor(config, station.Id);
        if (File.Exists(path))
        {
            throw new InvalidOperationException($"{Shown(config, path)} already exists, so station \"{station.Id}\" cannot be moved there from {SiteFolder.ConfigFileName}");
        }

        byte[] without = ConfigFileEdit.RemoveStation(File.ReadAllBytes(configFile), station.Id);

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string stationTemp = path + ".tmp", configTemp = configFile + ".tmp";
        File.WriteAllText(stationTemp, Serialize(station));
        File.WriteAllBytes(configTemp, without);
        File.Move(stationTemp, path);
        try
        {
            File.Move(configTemp, configFile, overwrite: true);
        }
        catch
        {
            File.Delete(path);
            File.Delete(configTemp);
            throw;
        }

        station.SourceFile = path;
        return path;
    }

    /// <summary>
    /// Deletes a station: its file, or its entry in <c>gumption.jsonc</c> with the comments
    /// inside it and directly above it.
    /// </summary>
    public static void Remove(LabelConfig config, StationProfile station)
    {
        if (station.SourceFile is { } file)
        {
            DesignStore.Delete(file);
            return;
        }

        ConfigFileEdit.RemoveStation(
            config.SourceFile ?? throw new InvalidOperationException("the configuration was not read from a file, so a station cannot be taken out of it"),
            station.Id);
    }

    /// <summary>
    /// An id for a new station, from its name: lower case, words joined by hyphens, and
    /// made unique among <paramref name="taken"/>. It never changes after (D14).
    /// </summary>
    public static string IdFrom(string name, IEnumerable<string> taken)
    {
        var id = new System.Text.StringBuilder();
        foreach (char c in name.Trim().ToLowerInvariant())
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                id.Append(c);
            }
            else if (id.Length > 0 && id[^1] != '-')
            {
                id.Append('-');
            }
        }

        string stem = id.ToString().Trim('-') is { Length: > 0 } s ? s : "station";
        if (!Sharing.SiteSnapshot.IsSafe($"{Folder}/{stem}.json"))
        {
            stem += "-station"; // "con", "nul" and the like name devices, not files, on Windows
        }

        var used = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        string candidate = stem;
        for (int n = 2; used.Contains(candidate); n++)
        {
            candidate = $"{stem}-{n}";
        }

        return candidate;
    }

    /// <summary>
    /// The names of the files in the site's <c>stations</c> folder: ids a new station must
    /// not take, whatever station each file holds, since its file is named for its id.
    /// </summary>
    public static IEnumerable<string> FileIds(LabelConfig config) =>
        DesignStore.Files(FolderPath(config)).Select(f => Path.GetFileNameWithoutExtension(f) ?? string.Empty);

    /// <summary>Where a new station with <paramref name="id"/> is written.</summary>
    public static string PathFor(LabelConfig config, string id)
    {
        if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidOperationException($"\"{id}\" cannot be used as a file name");
        }

        return Path.Combine(FolderPath(config), id + ".json");
    }

    /// <summary>
    /// Where a check names <paramref name="station"/>: its file, as the site names it, or
    /// <c>stations[id]</c> in <c>gumption.jsonc</c>. A path within it follows, as
    /// <c>stations/north.json $.products</c> or <c>stations[north].products</c>.
    /// </summary>
    public static string Where(LabelConfig config, StationProfile station) =>
        station.SourceFile is { } file ? $"{Shown(config, file)} $" : $"stations[{station.Id}]";

    /// <summary>
    /// Leaves out each property of a station's parts that writes as it does when nothing is
    /// set. A null is written where the default is not null, such as a facts table's
    /// <c>statusColumn</c> or an offline copy's <c>warnAfterHours</c>, since there null
    /// turns something off.
    /// </summary>
    private static void OmitDefaults(JsonTypeInfo info)
    {
        if (!Prototypes.TryGetValue(info.Type, out object? prototype))
        {
            return;
        }

        foreach (JsonPropertyInfo property in info.Properties)
        {
            if (property.IsRequired || property.Get is not { } get)
            {
                continue;
            }

            object? fallback = get(prototype);
            Type type = property.PropertyType;
            property.ShouldSerialize = (_, value) => !WritesAs(value, fallback, type);
        }

        // A file list's path is written even before one is chosen, where a hand editor looks
        // for it; a database list has none.
        if (info.Type == typeof(ProductSourceSpec) && info.Properties.FirstOrDefault(p => p.Name == "path") is { } path)
        {
            path.ShouldSerialize = (spec, value) => ((ProductSourceSpec)spec).Kind == ProductSourceKind.Csv || !string.IsNullOrEmpty((string?)value);
        }
    }

    /// <summary>Whether <paramref name="value"/> writes as <paramref name="fallback"/> does: equal, or a section or map with the same contents.</summary>
    private static bool WritesAs(object? value, object? fallback, Type type) =>
        Equals(value, fallback)
        || (value is not null && fallback is not null && value is not string && !type.IsValueType
            && JsonSerializer.Serialize(value, type, WriteOptions) == JsonSerializer.Serialize(fallback, type, WriteOptions));

    /// <summary>A file as the site names it: relative to the site, with <c>/</c>.</summary>
    internal static string Shown(LabelConfig config, string file) =>
        Path.GetRelativePath(config.BaseDirectory, file).Replace(Path.DirectorySeparatorChar, '/');
}
