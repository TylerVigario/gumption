using System.Text.Json;

namespace Gumption.Data;

/// <summary>
/// Where a station's items come from: the codes, names and prices that a register or an
/// item list holds. <see cref="ProductLoader"/> depends on this, never on a particular
/// register, file or service.
/// </summary>
/// <remarks>
/// Every item source reads its whole list into an <see cref="ItemList"/>, so a station can
/// keep it and print from it when the source cannot be read (<see cref="OfflineItemSource"/>).
/// </remarks>
public interface IItemSource
{
    /// <summary>What it reads, as its lists and copies name it: a file's path, a query's name.</summary>
    string Source { get; }

    /// <summary>Reads the source. Throws when it cannot be read at all.</summary>
    ItemList Load();
}

/// <summary>
/// Where a station's facts come from: the statements for each product, and which
/// product each of a site's item codes is. <see cref="ProductLoader"/> depends on this,
/// never on a particular table or service.
/// </summary>
/// <remarks>
/// Every facts source reads its whole content for the site into a <see cref="FactsCopy"/>,
/// and lookups run on that copy, never on the source. So a station can keep the copy
/// and print from it when the source cannot be reached (<see cref="OfflineFactsSource"/>).
/// </remarks>
public interface IFactsSource
{
    /// <summary>What it reads, as its copies name it: the facts table's path, a service's address.</summary>
    string Source { get; }

    /// <summary>Reads the source. Throws when it cannot be read at all.</summary>
    FactsLoad Load();
}

/// <summary>
/// What a facts source gave: the copy, anything to report about how it was got, and
/// whether the station must hold every label.
/// </summary>
/// <param name="Copy">The facts.</param>
/// <param name="Problems">The copy's own problems, and any about how it was got, e.g. that it came from the offline copy.</param>
/// <param name="Hold">When set, no label prints, and this says why, e.g. the offline copy is too old.</param>
/// <param name="CopyConfirmed">When the facts came from the offline copy: when that copy was last confirmed current. Null when the source was read.</param>
/// <param name="NotTaken">When the source was read but what it held was not taken, since it is not a whole table: its faults. The facts are then the offline copy's. Null otherwise.</param>
/// <param name="AsOf">When the facts were so: when they were last read, or, for Larder's file, when it was made (D86). Null from a source with no offline copy behind it.</param>
public sealed record FactsLoad(
    FactsCopy Copy,
    IReadOnlyList<string> Problems,
    string? Hold = null,
    DateTimeOffset? CopyConfirmed = null,
    IReadOnlyList<string>? NotTaken = null,
    DateTimeOffset? AsOf = null)
{
    public static FactsLoad Read(FactsCopy copy) => new(copy, copy.Problems);
}

/// <summary>
/// What an item source gave: the list, anything to report about how it was got, and
/// whether the station must hold every label.
/// </summary>
/// <param name="Items">The items.</param>
/// <param name="Problems">The list's own problems, and any about how it was got, e.g. that it came from the offline copy.</param>
/// <param name="Hold">When set, no label prints, and this says why, e.g. the offline copy is too old.</param>
/// <param name="CopyConfirmed">When the items came from the offline copy: when that copy was last confirmed current. Null when the source was read.</param>
/// <param name="NotTaken">When the source was read but what it held was not taken, since it is not a whole list: its faults. The items are then the offline copy's. Null otherwise.</param>
/// <param name="SignIn">When the items came from the offline copy because this computer could not sign in to their database: what stopped it. Null otherwise.</param>
public sealed record ItemsLoad(
    ItemList Items,
    IReadOnlyList<string> Problems,
    string? Hold = null,
    DateTimeOffset? CopyConfirmed = null,
    IReadOnlyList<string>? NotTaken = null,
    DatabaseSignIn? SignIn = null)
{
    public static ItemsLoad Read(ItemList items) => new(items, items.Problems);
}

/// <summary>
/// The facts found for one item: the product they belong to, its columns (available to
/// designs as <c>facts.&lt;column&gt;</c>), and anything about the match the preflight
/// should report. No product means no facts, and the notes say why.
/// </summary>
public sealed record FactsMatch(string? Product, IReadOnlyDictionary<string, string> Columns, IReadOnlyList<string> Notes)
{
    public static FactsMatch None(params string[] notes) =>
        new(null, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), notes);
}

/// <summary>
/// A site's items as a source gives them: a header and one row per item, every row the
/// source holds. Also what a station keeps as its offline copy of them, in format
/// <c>gumption.items-copy/1</c>.
/// </summary>
public sealed class ItemList : IKeptCopy<ItemList>
{
    public const string CurrentFormat = "gumption.items-copy/1";

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    private readonly Dictionary<string, int> _index = new(StringComparer.OrdinalIgnoreCase);

    public ItemList(string source, IReadOnlyList<string> header, IReadOnlyList<string[]> rows, IReadOnlyList<string> problems)
    {
        Source = source;
        Header = header;
        Rows = rows;
        Problems = problems;
        for (int i = 0; i < header.Count; i++)
        {
            _index.TryAdd(header[i], i);
        }
    }

    /// <summary>What was read, for reports: a file's path, a query's name, an address.</summary>
    public string Source { get; }

    public IReadOnlyList<string> Header { get; }

    public IReadOnlyList<string[]> Rows { get; }

    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// Why what was read is not a whole list: empty, cut short inside a quoted field, a
    /// record of the wrong length, a doubled column, text not in its encoding. Each is among
    /// <see cref="Problems"/> too. Empty when the read is whole. The columns a station is set
    /// up to read are checked apart from this (<see cref="ProductLoader.ColumnFaults"/>),
    /// since they are the station's, not the source's.
    /// </summary>
    public IReadOnlyList<string> Faults { get; init; } = [];

    /// <summary>Whether a column is present, ignoring case.</summary>
    public bool HasColumn(string name) => _index.ContainsKey(name);

    /// <summary>A row's value in a column, ignoring case; the first such column if several.</summary>
    public string Get(string[] row, string column) =>
        _index.TryGetValue(column, out int i) && i < row.Length ? row[i] : string.Empty;

    /// <summary>The index of the column headed exactly <paramref name="header"/>, or -1.</summary>
    public int ExactColumn(string header)
    {
        for (int i = 0; i < Header.Count; i++)
        {
            if (string.Equals(Header[i], header, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Null: a list does not say when it was so, and is as old as its last read.</summary>
    public DateTimeOffset? MadeAt => null;

    public string ContentHash() => OfflineCopies.Hash(ToJson());

    /// <summary>The list as stored: indented JSON, UTF-8.</summary>
    public byte[] ToJson() =>
        JsonSerializer.SerializeToUtf8Bytes(new Stored(CurrentFormat, Source, [.. Header], [.. Rows], [.. Problems], [.. Faults]), Json);

    public static ItemList FromJson(byte[] json)
    {
        Stored stored = JsonSerializer.Deserialize<Stored>(json, Json)
            ?? throw new InvalidDataException("the item list's copy is empty");
        if (!string.Equals(stored.Format, CurrentFormat, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"the item list's copy is in format \"{stored.Format}\"; this version of Gumption reads \"{CurrentFormat}\"");
        }

        if (stored.Source is null || stored.Header is null || stored.Rows is null || stored.Rows.Any(r => r is null) || stored.Problems is null || stored.Faults is null)
        {
            throw new InvalidDataException("the item list's copy is missing part of its content");
        }

        return new ItemList(stored.Source, stored.Header, stored.Rows, stored.Problems) { Faults = stored.Faults };
    }

    private sealed record Stored(string Format, string Source, List<string> Header, List<string[]> Rows, List<string> Problems, List<string> Faults);
}
