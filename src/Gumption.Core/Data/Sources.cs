namespace Gumption.Data;

/// <summary>
/// Where a station's items come from: the codes, names and prices that a register or an
/// item list holds. <see cref="ProductLoader"/> depends on this, never on a particular
/// register, file or service.
/// </summary>
public interface IItemSource
{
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
public sealed record FactsLoad(
    FactsCopy Copy,
    IReadOnlyList<string> Problems,
    string? Hold = null,
    DateTimeOffset? CopyConfirmed = null,
    IReadOnlyList<string>? NotTaken = null)
{
    public static FactsLoad Read(FactsCopy copy) => new(copy, copy.Problems);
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

/// <summary>A site's items as a source gives them: a header and one row per item.</summary>
public sealed class ItemList
{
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
}
