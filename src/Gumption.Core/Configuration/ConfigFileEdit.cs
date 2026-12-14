using System.Text;
using System.Text.Json;

namespace Gumption.Configuration;

/// <summary>
/// The one change Gumption makes to a site's <c>gumption.jsonc</c> (D14): taking out a
/// station, once it has moved to a file of its own or been deleted, with the comments
/// inside it and directly above it. Every other byte of the file stays as it was written,
/// comments, layout and line ends included.
/// </summary>
/// <remarks>
/// <para>
/// The file is never written from a model, which would lose its comments: they are its
/// documentation. The station's span is found with the JSON reader, so a brace or comma
/// inside a string or a comment is never taken for one, and cut out.
/// </para>
/// <para>
/// What is left is read again before anything is written: the same settings, and the same
/// stations but the one taken out. If it is not, the file is left as it was.
/// </para>
/// </remarks>
public static class ConfigFileEdit
{
    private static readonly byte[] Bom = [0xEF, 0xBB, 0xBF];

    /// <summary>Takes the station <paramref name="id"/> out of the configuration file at <paramref name="path"/>.</summary>
    /// <exception cref="InvalidOperationException">The file has no such station, or could not be changed safely; it is left as it was.</exception>
    public static void RemoveStation(string path, string id)
    {
        byte[] before = File.ReadAllBytes(path);
        byte[] after = RemoveStation(before, id);

        // Write beside, then replace: a failed write never leaves half a configuration.
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, after);
        File.Move(temp, path, overwrite: true);
    }

    /// <summary>The configuration <paramref name="file"/> without the station <paramref name="id"/>.</summary>
    /// <exception cref="InvalidOperationException">The file has no such station, or could not be changed safely.</exception>
    public static byte[] RemoveStation(byte[] file, string id)
    {
        int offset = file.AsSpan().StartsWith(Bom) ? Bom.Length : 0;
        ReadOnlySpan<byte> json = file.AsSpan(offset);

        var after = new List<byte>(file.Length);
        after.AddRange(file.AsSpan(0, offset));
        int kept = 0;
        foreach ((int start, int end) in Find(json, id))
        {
            after.AddRange(json[kept..start]);
            kept = end;
        }

        after.AddRange(json[kept..]);
        byte[] result = [.. after];
        Check(file, result, id);
        return result;
    }

    private sealed record Element(int Start, int End, string? Id);

    /// <summary>The byte ranges to cut for station <paramref name="id"/>, in order: its lines, the comments directly above it, and one comma.</summary>
    private static List<(int Start, int End)> Find(ReadOnlySpan<byte> json, string id)
    {
        var reader = new Utf8JsonReader(json, new JsonReaderOptions
        {
            CommentHandling = JsonCommentHandling.Allow,
            AllowTrailingCommas = true,
        });

        var comments = new List<(int Start, int End)>();
        var elements = new List<Element>();
        int arrays = 0;
        bool inStations = false, nextIsStations = false, nextIsId = false;
        int elementStart = -1;
        string? elementId = null;

        while (reader.Read())
        {
            int start = (int)reader.TokenStartIndex;
            switch (reader.TokenType)
            {
                case JsonTokenType.Comment:
                    comments.Add((start, WithoutLineBreak(json, start, (int)reader.BytesConsumed)));
                    break;

                case JsonTokenType.PropertyName when reader.CurrentDepth == 1:
                    nextIsStations = string.Equals(reader.GetString(), "stations", StringComparison.OrdinalIgnoreCase);
                    break;

                case JsonTokenType.StartArray when nextIsStations:
                    nextIsStations = false;
                    if (++arrays > 1)
                    {
                        throw new InvalidOperationException("the configuration names \"stations\" more than once");
                    }

                    inStations = true;
                    break;

                case JsonTokenType.EndArray when inStations && reader.CurrentDepth == 1:
                    inStations = false;
                    break;

                case JsonTokenType.StartObject when inStations && reader.CurrentDepth == 2:
                    elementStart = start;
                    elementId = null;
                    break;

                case JsonTokenType.PropertyName when inStations && reader.CurrentDepth == 3:
                    nextIsId = string.Equals(reader.GetString(), "id", StringComparison.OrdinalIgnoreCase);
                    break;

                case JsonTokenType.String when nextIsId && reader.CurrentDepth == 3:
                    elementId = reader.GetString();
                    nextIsId = false;
                    break;

                case JsonTokenType.EndObject when inStations && reader.CurrentDepth == 2:
                    elements.Add(new Element(elementStart, (int)reader.BytesConsumed, elementId));
                    break;

                default:
                    // What follows "stations" or "id" was not the array or the string.
                    nextIsStations = false;
                    nextIsId = false;
                    break;
            }
        }

        int index = elements.FindIndex(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase));
        if (index < 0)
        {
            throw new InvalidOperationException($"the configuration has no station \"{id}\" to take out");
        }

        if (elements.Count(e => string.Equals(e.Id, id, StringComparison.OrdinalIgnoreCase)) > 1)
        {
            throw new InvalidOperationException($"the configuration has station \"{id}\" more than once");
        }

        Element target = elements[index];

        // The start: its own line, if nothing else is on it before the station, and then
        // each comment above it that is on lines of its own, with no blank line between.
        int cutStart = target.Start;
        int lineStart = LineStart(json, target.Start);
        bool ownLines = IsBlank(json[lineStart..target.Start]);
        if (ownLines)
        {
            cutStart = lineStart;
            while (comments.LastOrDefault(c => c.End <= cutStart) is { End: > 0 } above
                && LineStart(json, above.Start) is int commentLine
                && IsBlank(json[commentLine..above.Start])
                && IsOneLineBreak(json[above.End..cutStart]))
            {
                cutStart = commentLine;
            }
        }

        // The end: its comma, if one follows, and a comment after it on its last line.
        int cutEnd = target.End;
        int after = SkipSpaces(json, cutEnd);
        bool comma = after < json.Length && json[after] == (byte)',';
        if (comma)
        {
            cutEnd = after + 1;
        }

        if (comments.FirstOrDefault(c => c.Start >= cutEnd) is { End: > 0 } trailing && IsSpaces(json[cutEnd..trailing.Start]))
        {
            cutEnd = trailing.End;
        }

        if (ownLines && SkipSpaces(json, cutEnd) is int end && end < json.Length && json[end] is (byte)'\r' or (byte)'\n')
        {
            cutEnd = end + (json[end] == (byte)'\r' && end + 1 < json.Length && json[end + 1] == (byte)'\n' ? 2 : 1);
        }
        else if (!ownLines)
        {
            cutEnd = SkipSpaces(json, cutEnd);
        }

        // The last station has no comma after it: the one before it loses its own instead.
        var cuts = new List<(int Start, int End)>();
        if (!comma && index > 0)
        {
            int previousComma = SkipSpacesAndComments(json, elements[index - 1].End, comments);
            if (previousComma < cutStart && json[previousComma] == (byte)',')
            {
                cuts.Add((previousComma, previousComma + 1));
            }
        }

        cuts.Add((cutStart, cutEnd));
        return cuts;
    }

    /// <summary>Where a comment ends, not counting a line break the reader took with it.</summary>
    private static int WithoutLineBreak(ReadOnlySpan<byte> json, int start, int end)
    {
        while (end > start && json[end - 1] is (byte)'\r' or (byte)'\n')
        {
            end--;
        }

        return end;
    }

    private static int LineStart(ReadOnlySpan<byte> json, int at)
    {
        int newline = json[..at].LastIndexOf((byte)'\n');
        return newline + 1;
    }

    private static bool IsBlank(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            if (b is not ((byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsSpaces(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            if (b is not ((byte)' ' or (byte)'\t'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Only spaces and exactly one line break: the next line, not one after a blank.</summary>
    private static bool IsOneLineBreak(ReadOnlySpan<byte> bytes) =>
        IsBlank(bytes) && bytes.Count((byte)'\n') == 1;

    private static int SkipSpaces(ReadOnlySpan<byte> json, int at)
    {
        while (at < json.Length && json[at] is (byte)' ' or (byte)'\t')
        {
            at++;
        }

        return at;
    }

    private static int SkipSpacesAndComments(ReadOnlySpan<byte> json, int at, List<(int Start, int End)> comments)
    {
        while (at < json.Length)
        {
            if (json[at] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                at++;
            }
            else if (comments.FirstOrDefault(c => c.Start == at) is { End: > 0 } comment)
            {
                at = comment.End;
            }
            else
            {
                break;
            }
        }

        return at;
    }

    /// <summary>Reads both files as a configuration and refuses the change unless only the station went.</summary>
    internal static void Check(byte[] before, byte[] after, string id)
    {
        LabelConfig was = Read(before, "the configuration as it was");
        LabelConfig now;
        try
        {
            now = Read(after, "the configuration without the station");
        }
        catch (JsonException ex)
        {
            throw new InvalidOperationException($"taking station \"{id}\" out would leave the configuration unreadable ({ex.Message}); it is left as it was", ex);
        }

        string[] expected = [.. was.Stations.Where(s => !string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase)).Select(StationStore.Serialize)];
        string[] left = [.. now.Stations.Select(StationStore.Serialize)];
        was.Stations.Clear();
        now.Stations.Clear();
        if (!expected.SequenceEqual(left) || DesignStore.Serialize(was) != DesignStore.Serialize(now))
        {
            throw new InvalidOperationException($"taking station \"{id}\" out would have changed more than the station; the configuration is left as it was");
        }
    }

    private static LabelConfig Read(byte[] file, string what) =>
        JsonSerializer.Deserialize<LabelConfig>(Encoding.UTF8.GetString(file.AsSpan(file.AsSpan().StartsWith(Bom) ? Bom.Length : 0)), ConfigLoader.JsonOptions)
        ?? throw new InvalidOperationException($"{what} is empty");
}
