using System.Text.Json;
using System.Text.Json.Serialization;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>
/// The columns a person had one computer's list show besides the station's (D76), in a file
/// beside the machine's settings. A choice of what to look at, and no more: it changes no
/// label, and a file that cannot be read is as good as none.
/// </summary>
public sealed class ChosenColumnsStore(string path)
{
    public const string CurrentFormat = "gumption.columns-shown/1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private sealed record Kept(string Format, IReadOnlyList<string?> Columns);

    /// <summary>
    /// The columns, in the order they were chosen; none when nothing was. Throws
    /// <see cref="InvalidDataException"/> for a file that is not one of these, and
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for one that
    /// cannot be opened.
    /// </summary>
    public IReadOnlyList<string> Load()
    {
        if (!File.Exists(path))
        {
            return [];
        }

        try
        {
            Kept? kept = JsonSerializer.Deserialize<Kept>(File.ReadAllBytes(path), Json);
            return kept?.Format == CurrentFormat
                ? [.. ShownFields.Named(kept.Columns)]
                : throw new InvalidDataException($"{path} is in format \"{kept?.Format}\"; this version of Gumption reads \"{CurrentFormat}\"");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{path} is damaged: {ex.Message}", ex);
        }
    }

    public void Save(IReadOnlyList<string> columns)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        SafeFile.Write(path, JsonSerializer.SerializeToUtf8Bytes(new Kept(CurrentFormat, columns), Json));
    }
}
