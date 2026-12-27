using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>
/// A station's values for single items (<see cref="ProductSourceSpec.ItemValues"/>): what a
/// list lacks and no rule can find, such as the weight of an item whose name does not carry
/// one, or the whole name of one the register cut short (D17).
/// </summary>
public sealed class ItemValueTable
{
    private readonly Dictionary<string, Dictionary<string, string>> _items;

    private ItemValueTable(string source, Dictionary<string, Dictionary<string, string>> items, IReadOnlyList<string> problems, string? hold = null)
    {
        Source = source;
        _items = items;
        Problems = problems;
        Hold = hold;
    }

    /// <summary>The file, as read.</summary>
    public string Source { get; }

    /// <summary>What was wrong with the file, for the preflight report: a row with no item number, an item given twice, a file not read.</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>
    /// Why every product is held, or null: the file, or which item each of its rows is for,
    /// could not be read. What it gives may correct an ingredient statement the list has
    /// wrong, and which products those are is known only from the file (D50).
    /// </summary>
    public string? Hold { get; }

    /// <summary>The item numbers it gives values for.</summary>
    public IEnumerable<string> Codes => _items.Keys;

    /// <summary>How many items it gives values for.</summary>
    public int Count => _items.Count;

    /// <summary>The values given for <paramref name="itemNumber"/>, each field with a value; null when it gives none.</summary>
    public IReadOnlyDictionary<string, string>? For(string itemNumber) =>
        _items.TryGetValue(itemNumber, out Dictionary<string, string>? values) ? values : null;

    /// <summary>
    /// Read the file at <paramref name="path"/>, a workbook's <paramref name="sheet"/> where
    /// it is one by its name, else UTF-8 separated by commas: an <c>itemNumber</c> column and
    /// one for each field it gives. A file that cannot be read gives nothing and says why, and
    /// holds every product (<see cref="Hold"/>).
    /// </summary>
    public static ItemValueTable Load(string path, string? sheet, string shown)
    {
        CsvTable table;
        try
        {
            table = FactsTableSource.Table(path, sheet, "itemValuesSheet", encoding: null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new ItemValueTable(shown, [], [$"{shown}: the item values could not be read ({ex.Message}), so they give nothing"], Unread(ex.Message));
        }

        var problems = new List<string>(table.Problems.Select(p => $"{shown}: {p}"));
        var items = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        if (table.Header.Count == 0 && table.Faults.Count > 0)
        {
            return new ItemValueTable(shown, items, problems, Unread(table.Faults[0]));
        }

        if (!table.HasColumn("itemNumber"))
        {
            problems.Add($"{shown}: there is no itemNumber column, so the item values give nothing");
            return new ItemValueTable(shown, items, problems, Unread("there is no itemNumber column"));
        }

        int unread = 0;
        bool required = false; // whether a row for no known item gives a statement the law requires

        string[] fields = [.. table.Header.Where(h => h.Length > 0 && !h.Equals("itemNumber", StringComparison.OrdinalIgnoreCase))];
        foreach (string[] row in table.Rows)
        {
            string code = table.Get(row, "itemNumber").Trim();
            if (code.Length == 0)
            {
                problems.Add($"{shown}: a row has no item number and gives nothing");
                continue;
            }

            if (code.Contains(TextEncodings.Unreadable))
            {
                unread++;
                required |= fields.Any(f => ItemRule.Regulated.Contains(f) && table.Get(row, f).Trim().Length > 0);
                continue;
            }

            if (items.ContainsKey(code))
            {
                problems.Add($"{shown}: item {code} is given more than once; only the first row is used");
                continue;
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string field in fields)
            {
                string value = table.Get(row, field).Trim();
                if (value.Length > 0)
                {
                    values[field] = value;
                }
            }

            items[code] = values;
        }

        string? why = unread == 0 ? null : $"{Counted.Of(unread, "item number")} cannot be read";
        if (why is not null)
        {
            problems.Add($"{shown}: {why}, so which products those rows correct is not known");
        }

        return new ItemValueTable(shown, items, problems, required ? Unread(why!) : null);
    }

    private static string Unread(string why) => $"the item values could not be read, so what they correct is not known: {why}";
}
