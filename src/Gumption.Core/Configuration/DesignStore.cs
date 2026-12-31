using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gumption.Configuration;

/// <summary>
/// Stocks and templates as files: <c>&lt;design folder&gt;/stocks/&lt;id&gt;.json</c> and
/// <c>&lt;design folder&gt;/templates/&lt;id&gt;.json</c>, one per file.
/// </summary>
/// <remarks>
/// One file per design so the designer can save a design without rewriting anything
/// else, and so a design can be copied between installations by copying a file.
/// Files are plain JSON written by <see cref="Serialize{T}"/>; comments a person adds
/// by hand would be lost on the next save, which is why every design type carries a
/// <c>notes</c> field instead.
/// </remarks>
public static class DesignStore
{
    public const string StocksFolder = "stocks";
    public const string TemplatesFolder = "templates";

    public static JsonSerializerOptions WriteOptions { get; } = new(ConfigLoader.JsonOptions)
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver
        {
            Modifiers = { OmitDefaults, UnknownSettings.Keep },
        },
    };

    /// <summary>
    /// Objects as they are when nothing is set, to compare against. Comparing with a
    /// constructed default -- not <c>default(T)</c> -- is what keeps a property whose
    /// default is true (<c>wrap</c>, <c>imageRequired</c>) when it is set to false.
    /// </summary>
    private static readonly Dictionary<Type, object> Prototypes = new()
    {
        [typeof(ZoneSpec)] = new ZoneSpec { Id = string.Empty, X = Length.Zero, Y = Length.Zero, Width = Length.Zero, Height = Length.Zero },
        [typeof(FaceConfig)] = new FaceConfig { Family = string.Empty },
    };

    /// <summary>Write only what differs from the default, so a design file says what its author chose.</summary>
    private static void OmitDefaults(System.Text.Json.Serialization.Metadata.JsonTypeInfo info)
    {
        if (!Prototypes.TryGetValue(info.Type, out object? prototype))
        {
            return;
        }

        foreach (System.Text.Json.Serialization.Metadata.JsonPropertyInfo property in info.Properties)
        {
            if (property.IsRequired || property.Get is not { } get)
            {
                continue;
            }

            object? fallback = get(prototype);
            property.ShouldSerialize = (_, value) => !Equals(value, fallback);
        }
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, WriteOptions) + Environment.NewLine;

    /// <summary>
    /// A deep copy, with every property as it is. Not through <see cref="WriteOptions"/>,
    /// which leave a null out: where null turns something off and the default does not,
    /// such as a facts table's <c>statusColumn</c> or an offline copy's
    /// <c>refuseAfterDays</c>, the copy would come back with the default.
    /// </summary>
    public static T Clone<T>(T value) =>
        JsonSerializer.SerializeToElement(value, CopyOptions).Deserialize<T>(CopyOptions)!;

    /// <summary>What reads the files, but for refusing null (D77): a copy is of what is here, whatever that is.</summary>
    private static readonly JsonSerializerOptions CopyOptions = new(ConfigLoader.JsonOptions)
    {
        TypeInfoResolver = new System.Text.Json.Serialization.Metadata.DefaultJsonTypeInfoResolver { Modifiers = { UnknownSettings.Keep } },
    };

    /// <summary>
    /// Makes <paramref name="design"/>, a stock or a design, what <paramref name="written"/>,
    /// from <see cref="Serialize{T}"/>, says, keeping the object: what refers to it still
    /// does. Its file, and the stock it is resolved to, are not in the text and stay.
    /// </summary>
    public static void Restore(object design, string written)
    {
        object read = JsonSerializer.Deserialize(written, design.GetType(), ConfigLoader.JsonOptions)!;
        foreach (PropertyInfo property in design.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (property.SetMethod is { IsPublic: true } && property.GetCustomAttribute<JsonIgnoreAttribute>() is null)
            {
                property.SetValue(design, property.GetValue(read));
            }
        }

        UnknownSettings.Copy(read, design);
    }

    /// <summary>A design from its file's text, or null if it is not one.</summary>
    public static TemplateSpec? ReadTemplate(string text)
    {
        try
        {
            return JsonSerializer.Deserialize<TemplateSpec>(text, ConfigLoader.JsonOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Read every design file under the configuration's design folder into it.</summary>
    internal static void LoadInto(LabelConfig config, List<ConfigIssue> issues)
    {
        if (config.DesignFolderPath is not { } root)
        {
            return;
        }

        if (!Directory.Exists(root))
        {
            issues.Add(new ConfigIssue(IssueSeverity.Warning, "designFolder", $"\"{root}\" does not exist yet; it will be created on the first save"));
            return;
        }

        foreach (string file in Files(Path.Combine(root, StocksFolder)))
        {
            if (Read<StockSpec>(file, issues) is { } stock)
            {
                stock.SourceFile = file;
                config.Stocks.Add(stock);
            }
        }

        foreach (string file in Files(Path.Combine(root, TemplatesFolder)))
        {
            if (Read<TemplateSpec>(file, issues) is { } template)
            {
                template.SourceFile = file;
                config.Templates.Add(template);
            }
        }
    }

    public static string Save(LabelConfig config, StockSpec stock) => Save(config, [stock], [], [])[0];

    public static string Save(LabelConfig config, TemplateSpec template) => Save(config, [], [template], [])[0];

    /// <summary>
    /// Writes <paramref name="stocks"/> and <paramref name="templates"/>, and takes away the
    /// files of those <paramref name="deleted"/>, as one save in which no design is written
    /// over another's file or loses its own:
    /// <list type="bullet">
    /// <item>two stocks, or two designs, of one name are refused, since a name is a file's,
    /// whatever its case;</item>
    /// <item>a file is written over only when it is the design's own or one this save takes
    /// away: never another design's, nor one that could not be read;</item>
    /// <item>the files a save takes away, of designs deleted and of those renamed from, go
    /// last, and never one it has just written: a new design given the name of one deleted,
    /// or designs renamed each to the next's old name.</item>
    /// </list>
    /// </summary>
    /// <param name="config">The configuration, whose design folder is saved into.</param>
    /// <param name="stocks">The stocks to write.</param>
    /// <param name="templates">The designs to write.</param>
    /// <param name="deleted">The files to take away.</param>
    /// <param name="keepEarlier">Keep the designs' files as they were, to go back to (<see cref="SavedDesigns"/>).</param>
    /// <returns>The files written, the stocks' first.</returns>
    public static IReadOnlyList<string> Save(LabelConfig config, IEnumerable<StockSpec> stocks, IEnumerable<TemplateSpec> templates, IEnumerable<string> deleted, bool keepEarlier = false)
    {
        string root = config.DesignFolderPath
            ?? throw new InvalidOperationException("the configuration has no designFolder to save designs into");

        if (Twice(config.Stocks.Select(s => s.Id)) is { } stock)
        {
            throw new InvalidOperationException($"two stocks are called {stock}; give one of them another name");
        }

        if (Twice(config.Templates.Select(t => t.Id)) is { } design)
        {
            throw new InvalidOperationException($"two designs are called {design}; give one of them another name");
        }

        List<Planned> planned =
        [
            .. stocks.Select(s => Plan(root, StocksFolder, s.Id, s.SourceFile, () => Serialize(s), f => s.SourceFile = f)),
            .. templates.Select(t => Plan(root, TemplatesFolder, t.Id, t.SourceFile, () => Serialize(t), f => t.SourceFile = f)),
        ];

        var leaving = new HashSet<string>(deleted.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        leaving.UnionWith(planned.Where(p => p.Previous is not null && !p.Own).Select(p => Path.GetFullPath(p.Previous!)));

        if (planned.FirstOrDefault(p => !p.Own && File.Exists(p.Path) && !leaving.Contains(p.Path)) is { } taken)
        {
            throw new InvalidOperationException($"{StationStore.Shown(config, taken.Path)} is there already, and no design this save changes was read from it, so \"{taken.Id}\" is not saved over it");
        }

        if (keepEarlier)
        {
            // Before anything is written: a copy that cannot be made stops the save.
            string designs = Path.GetFullPath(Path.Combine(root, TemplatesFolder));
            IEnumerable<string> changing = planned.Where(p => File.Exists(p.Path) && File.ReadAllText(p.Path) != p.Text()).Select(p => p.Path);
            foreach (string file in changing.Concat(leaving.Where(File.Exists)).Distinct(StringComparer.OrdinalIgnoreCase)
                .Where(f => string.Equals(Path.GetDirectoryName(f), designs, StringComparison.OrdinalIgnoreCase)))
            {
                SavedDesigns.Keep(root, file);
            }
        }

        foreach (Planned p in planned)
        {
            // Write beside, then replace: a failed write never leaves a half-written design.
            Directory.CreateDirectory(Path.GetDirectoryName(p.Path)!);
            SafeFile.Write(p.Path, p.Text());
            p.SetSource(p.Path);
        }

        var written = new HashSet<string>(planned.Select(p => p.Path), StringComparer.OrdinalIgnoreCase);
        foreach (string file in leaving.Where(f => !written.Contains(f)))
        {
            Delete(file);
        }

        return [.. planned.Select(p => p.Path)];
    }

    public static void Delete(string? sourceFile)
    {
        if (sourceFile is not null && File.Exists(sourceFile))
        {
            File.Delete(sourceFile);
        }
    }

    /// <summary>A stock or design to write: its file, the one it was read from, and whether they are one.</summary>
    private sealed record Planned(string Id, string Path, string? Previous, bool Own, Func<string> Text, Action<string> SetSource);

    private static Planned Plan(string root, string folder, string id, string? previous, Func<string> text, Action<string> setSource)
    {
        if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidOperationException($"\"{id}\" cannot be used as a file name");
        }

        string path = Path.GetFullPath(Path.Combine(root, folder, id + ".json"));
        bool own = previous is not null && string.Equals(Path.GetFullPath(previous), path, StringComparison.OrdinalIgnoreCase);
        return new Planned(id, path, previous, own, text, setSource);
    }

    /// <summary>A name two of <paramref name="ids"/> have, whatever its case, as they write it: "b", or "B" and "b".</summary>
    private static string? Twice(IEnumerable<string> ids) =>
        ids.GroupBy(id => id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1) is { } same
            ? string.Join(" and ", same.Distinct(StringComparer.Ordinal).Select(id => $"\"{id}\""))
            : null;

    internal static IEnumerable<string> Files(string dir) =>
        Directory.Exists(dir)
            ? Directory.EnumerateFiles(dir, "*.json").Concat(Directory.EnumerateFiles(dir, "*.jsonc")).Order(StringComparer.OrdinalIgnoreCase)
            : [];

    /// <param name="shown">How a problem names the file; its full path if null.</param>
    internal static T? Read<T>(string file, List<ConfigIssue> issues, string? shown = null)
        where T : class
    {
        try
        {
            if (JsonSerializer.Deserialize<T>(File.ReadAllText(file), ConfigLoader.JsonOptions) is { } read)
            {
                return read;
            }

            issues.Add(new ConfigIssue(IssueSeverity.Error, shown ?? file, "there is nothing in it"));
            return null;
        }
        catch (JsonException ex)
        {
            issues.Add(new ConfigIssue(IssueSeverity.Error, $"{shown ?? file} {ex.Path}".Trim(), ex.InnerException?.Message ?? ex.Message));
            return null;
        }
    }
}
