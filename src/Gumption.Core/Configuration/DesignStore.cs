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
            Modifiers = { OmitDefaults },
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
        JsonSerializer.SerializeToElement(value, ConfigLoader.JsonOptions).Deserialize<T>(ConfigLoader.JsonOptions)!;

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

    public static string Save(LabelConfig config, StockSpec stock) =>
        Write(config, stock, StocksFolder, stock.Id, stock.SourceFile, f => stock.SourceFile = f);

    public static string Save(LabelConfig config, TemplateSpec template) =>
        Write(config, template, TemplatesFolder, template.Id, template.SourceFile, f => template.SourceFile = f);

    public static void Delete(string? sourceFile)
    {
        if (sourceFile is not null && File.Exists(sourceFile))
        {
            File.Delete(sourceFile);
        }
    }

    private static string Write<T>(LabelConfig config, T value, string folder, string id, string? previous, Action<string> setSource)
    {
        string root = config.DesignFolderPath
            ?? throw new InvalidOperationException("the configuration has no designFolder to save designs into");

        if (id.Length == 0 || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidOperationException($"\"{id}\" cannot be used as a file name");
        }

        string dir = Path.Combine(root, folder);
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, id + ".json");

        // Write beside, then replace: a failed write never leaves a half-written design.
        string temp = path + ".tmp";
        File.WriteAllText(temp, Serialize(value));
        File.Move(temp, path, overwrite: true);

        if (previous is not null && !string.Equals(Path.GetFullPath(previous), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
        {
            Delete(previous); // renamed
        }

        setSource(path);
        return path;
    }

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
            return JsonSerializer.Deserialize<T>(File.ReadAllText(file), ConfigLoader.JsonOptions);
        }
        catch (JsonException ex)
        {
            issues.Add(new ConfigIssue(IssueSeverity.Error, $"{shown ?? file} {ex.Path}".Trim(), ex.InnerException?.Message ?? ex.Message));
            return null;
        }
    }
}
