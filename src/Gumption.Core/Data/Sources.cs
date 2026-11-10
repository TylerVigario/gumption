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
public interface IFactsSource
{
    /// <summary>
    /// The item-list column that carries the product id itself, matched by exact header,
    /// or null when the source keeps its own map from item codes to products. When the
    /// item list has the column, its value is authoritative, empty included.
    /// </summary>
    string? ItemKeyColumn { get; }

    IFactsLookup Load();
}

/// <summary>A facts source, loaded: what went wrong while loading it, and a lookup per item.</summary>
public interface IFactsLookup
{
    IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// The facts for one item. <paramref name="keyed"/> is the product id the item list
    /// carries in <see cref="IFactsSource.ItemKeyColumn"/>, or null when it has no such
    /// column.
    /// </summary>
    FactsMatch Find(string code, string? keyed);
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
