using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gumption.Printing;

/// <summary>One product in a saved run (D40): how many labels of it, on which design.</summary>
/// <param name="Code">The item number.</param>
/// <param name="Name">The product's name when it was saved, to call it by once the list no longer has it.</param>
/// <param name="Design">The design's id.</param>
/// <param name="Quantity">How many labels.</param>
public sealed record SavedRunLine(string Code, string Name, string Design, int Quantity);

/// <summary>
/// A run kept by name, to print again another day (D40). It holds no day, lot or weight:
/// each belongs to one day's packing, and printed on another's would be wrong.
/// </summary>
public sealed record SavedRun(string Name, IReadOnlyList<SavedRunLine> Lines);

/// <summary>
/// A station's saved runs, in one file beside the machine's settings. A file that cannot be
/// read is said and left as it is, never written over: what is in it may still be recovered.
/// </summary>
public sealed class SavedRunStore(string path)
{
    public const string CurrentFormat = "gumption.saved-runs/1";

    /// <summary>The longest name, which a row of the list shows whole.</summary>
    public const int LongestName = 40;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private sealed record Kept(string Format, IReadOnlyList<SavedRun> Runs);

    /// <summary>The runs, by name. Throws <see cref="InvalidDataException"/> for a file that is not one of these, and <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for one that cannot be reached.</summary>
    public IReadOnlyList<SavedRun> Load()
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            using JsonDocument file = JsonDocument.Parse(File.ReadAllBytes(path));
            string? format = file.RootElement.ValueKind == JsonValueKind.Object && file.RootElement.TryGetProperty("format", out JsonElement f) && f.ValueKind == JsonValueKind.String ? f.GetString() : null;
            return format == CurrentFormat
                ? [.. file.Deserialize<Kept>(Json)!.Runs.OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)]
                : throw new InvalidDataException($"{path} is in format \"{format}\"; this version of Gumption reads \"{CurrentFormat}\"");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{path} is damaged: {ex.Message}", ex);
        }
    }

    /// <summary>Keeps <paramref name="run"/>, in place of one of the same name whatever its case.</summary>
    public void Save(SavedRun run) => Write([.. Load().Where(r => !Same(r.Name, run.Name)), run]);

    public void Delete(string name) => Write([.. Load().Where(r => !Same(r.Name, name))]);

    public static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    private void Write(IReadOnlyList<SavedRun> runs)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(new Kept(CurrentFormat, runs), Json));
        File.Move(temp, path, overwrite: true);
    }
}
