using System.Text.Json;
using System.Text.Json.Serialization;

namespace Gumption.Data;

/// <summary>
/// The whole of a facts source's content for one station, in a form of Gumption's own:
/// what every facts source reads into, what lookups run on, and what a station keeps
/// as its offline copy.
/// </summary>
/// <remarks>
/// <para>
/// Format 1 holds what a facts table carries: each product's columns as they print, and the
/// map from this station's item codes to products. Format 2 holds Larder's file as it was
/// read, whole (D84), since which recipe and which day a label is for decide what it says.
/// </para>
/// <para>
/// Anything a lookup would report about a product (several current rows, a value the
/// station did not expect) is worked out when the copy is made and kept with it, so a
/// copy read back offline reports exactly what the source would have.
/// </para>
/// </remarks>
public sealed class FactsCopy : IKeptCopy<FactsCopy>
{
    public const string CurrentFormat = "gumption.facts-copy/1";

    /// <summary>The format of a copy of Larder's file.</summary>
    public const string LarderFormat = "gumption.facts-copy/2";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string Format { get; init; } = CurrentFormat;

    /// <summary>What was read, for reports: the facts table's path, a service's address.</summary>
    public required string Source { get; init; }

    /// <summary>
    /// The item-list column that carries the product id itself, matched by exact header,
    /// or null when the source keeps its own map (<see cref="Map"/>). When the item list
    /// has the column, its value is authoritative, empty included.
    /// </summary>
    public string? ItemKeyColumn { get; init; }

    /// <summary>Each product's facts, by product id.</summary>
    public Dictionary<string, FactsCopyProduct> Products { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>This station's item codes, to the product each one is.</summary>
    public Dictionary<string, FactsCopyMapping> Map { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What went wrong while reading the source: ragged rows, duplicate keys and the like.</summary>
    public List<string> Problems { get; init; } = [];

    /// <summary>
    /// Why the content read is not a whole table: empty, cut short, a record of the wrong
    /// length, a column it needs missing. Each is among <see cref="Problems"/> too. Empty
    /// when the read is whole; null when the source does not check, and in a copy made
    /// before Gumption checked, which is not known to be whole. A read with faults does not
    /// replace a whole copy (<see cref="OfflineFactsSource"/>).
    /// </summary>
    public List<string>? Faults { get; init; }

    /// <summary>Larder's file as it was read; null for any other source, and where no whole one could be read.</summary>
    [JsonPropertyName("larder")]
    public JsonElement? LarderContent { get; init; }

    /// <summary>The same, to look things up in.</summary>
    [JsonIgnore]
    public LarderFile? Larder { get; private init; }

    /// <summary>Whether the facts are Larder's, whether or not its file could be read.</summary>
    [JsonIgnore]
    public bool IsLarder => Format == LarderFormat;

    /// <summary>When Larder read the facts in its file (D86); null for a table, which does not say.</summary>
    [JsonIgnore]
    public DateTimeOffset? MadeAt => Larder?.MadeAt;

    /// <summary>A copy of Larder's file, or of a read that gave none.</summary>
    public static FactsCopy OfLarder(string source, LarderFile? file, List<string> faults) => new()
    {
        Format = LarderFormat,
        Source = source,
        LarderContent = file?.Content,
        Larder = file,
        Problems = [.. faults, .. (file?.Problems ?? []).Select(p => $"{source}: {p}")],
        Faults = faults,
    };

    /// <summary>The facts for one item.</summary>
    /// <param name="code">The item's code.</param>
    /// <param name="keyed">The product id the item list carries in <see cref="ItemKeyColumn"/>, or null when it has no such column.</param>
    public FactsMatch Find(string code, string? keyed)
    {
        // An item list that carries the product id is authoritative: a keys file can
        // leave a code unmapped on purpose, and a fallback site would map it wrongly.
        if (keyed is not null)
        {
            return keyed.Contains(TextEncodings.Unreadable)
                ? FactsMatch.None($"the item list's {ItemKeyColumn} cannot be read, so it has no facts")
                : keyed.Length == 0
                ? FactsMatch.None("no facts key in the item list")
                : Match(keyed, []);
        }

        if (!Map.TryGetValue(code, out FactsCopyMapping? mapping))
        {
            return FactsMatch.None("no facts mapping for this code");
        }

        // Listed with no product: no product here, which the keys file says on purpose.
        if (mapping.Product.Length == 0)
        {
            return FactsMatch.None(mapping.Note ?? "the keys file names no product for this code");
        }

        return Match(mapping.Product, mapping.Note is { } note ? [note] : []);
    }

    private FactsMatch Match(string product, List<string> notes)
    {
        if (!Products.TryGetValue(product, out FactsCopyProduct? facts))
        {
            notes.Add($"the facts table has no current row for {product}");
            return FactsMatch.None([.. notes]);
        }

        notes.AddRange(facts.Notes);
        return new FactsMatch(product, facts.Columns, notes);
    }

    /// <summary>The hash of what the labels come from. Two files from Larder that differ only in when they were made have the same one.</summary>
    public string ContentHash() => OfflineCopies.Hash(LarderContent is not { ValueKind: JsonValueKind.Object } content ? ToJson()
        : JsonSerializer.SerializeToUtf8Bytes(content.EnumerateObject().Where(p => p.Name != LarderFile.MadeAtName).ToDictionary(p => p.Name, p => p.Value)));

    /// <summary>The copy as stored: indented JSON, UTF-8. Its SHA-256 names the copy.</summary>
    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, Json);

    public static FactsCopy FromJson(byte[] json)
    {
        FactsCopy copy = JsonSerializer.Deserialize<FactsCopy>(json, Json)
            ?? throw new InvalidDataException("the facts copy is empty");
        if (copy.IsLarder)
        {
            return OfLarder(copy.Source, copy.LarderContent is { } content ? LarderFile.Of(content) : null, copy.Faults ?? []);
        }

        if (!string.Equals(copy.Format, CurrentFormat, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"the facts copy is in format \"{copy.Format}\"; this version of Gumption reads \"{CurrentFormat}\" and \"{LarderFormat}\"");
        }

        // Read back with the comparers a lookup needs; the order is kept.
        return new FactsCopy
        {
            Format = copy.Format,
            Source = copy.Source,
            ItemKeyColumn = copy.ItemKeyColumn,
            Products = new(
                copy.Products.Select(kv => KeyValuePair.Create(kv.Key, new FactsCopyProduct(new(kv.Value.Columns, StringComparer.OrdinalIgnoreCase), kv.Value.Notes))),
                StringComparer.OrdinalIgnoreCase),
            Map = new(copy.Map, StringComparer.OrdinalIgnoreCase),
            Problems = copy.Problems,
            Faults = copy.Faults,
        };
    }
}

/// <summary>One product's facts: its columns as they print, and what to report about them.</summary>
public sealed record FactsCopyProduct(Dictionary<string, string> Columns, List<string> Notes);

/// <summary>Which product an item code is, and anything to report about how that was decided.</summary>
/// <param name="Product">The product id; empty when the keys file lists the code with none, as no product at this site.</param>
/// <param name="Note">What to report about how it was decided, if anything.</param>
public sealed record FactsCopyMapping(string Product, string? Note = null);
