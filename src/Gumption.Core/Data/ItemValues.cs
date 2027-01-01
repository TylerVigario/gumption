using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>
/// A station's values for single items (<see cref="ProductSourceSpec.ItemValues"/>): what a
/// list lacks and no rule can find, such as the weight of an item whose name does not carry
/// one, or the whole name of one the register cut short (D17).
/// </summary>
public sealed class ItemValueTable
{
    private CsvTable? _table;

    private HashSet<string> _gives = new(StringComparer.OrdinalIgnoreCase);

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

    /// <summary>The file's own columns, as its first row names them; none while it cannot be read.</summary>
    public IReadOnlyList<string> Header => _table?.Header ?? [];

    /// <summary>Whether it has a column for <paramref name="field"/>, filled in for an item or not.</summary>
    public bool Gives(string field) => _gives.Contains(field);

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
    /// <param name="columns">
    /// Which column gives each field (<see cref="ProductSourceSpec.ItemValuesColumns"/>), and then no
    /// other column gives anything. None reads every column as the field of its own name.
    /// </param>
    public static ItemValueTable Load(string path, string? sheet, string shown, IReadOnlyDictionary<string, string>? columns = null)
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

        // A field's columns: one, or a|b for the first that is not empty, as the list's are.
        bool chosen = columns is { Count: > 0 };
        (string Field, string[] Columns)[] gives = chosen
            ? [.. columns!.Select(c => (c.Key, c.Value.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))]
            : [.. table.Header.Where(h => h.Length > 0).Select(h => (h, new[] { h }))];
        string[] numbers = gives.FirstOrDefault(g => IsItemNumber(g.Field)).Columns ?? [ItemNumber];
        (string Field, string[] Columns)[] fields = [.. gives.Where(g => !IsItemNumber(g.Field) && g.Columns.Length > 0)];
        string Value(string[] row, string[] from) => from.Select(c => table.Get(row, c).Trim()).FirstOrDefault(v => v.Length > 0) ?? string.Empty;

        if (!numbers.Any(table.HasColumn))
        {
            string none = !chosen ? "there is no itemNumber column"
                : numbers.Length == 0 ? "which column holds the item number is not chosen"
                : $"there is no column {Named(numbers)}, which holds the item number";
            problems.Add($"{shown}: {none}, so the item values give nothing");
            return new ItemValueTable(shown, items, problems, Unread(none)) { _table = table };
        }

        // A column that was chosen and is gone gives nothing, where it gave a correction.
        string? lost = null;
        foreach ((string field, string[] from) in fields.Where(f => !f.Columns.Any(table.HasColumn)))
        {
            string gone = $"there is no column {Named(from)}, which gives {field}";
            problems.Add($"{shown}: {gone}");
            lost ??= ItemRule.Regulated.Contains(field) ? gone : null;
        }

        int unread = 0;
        bool required = false; // whether a row for no known item gives a statement the law requires

        foreach (string[] row in table.Rows)
        {
            string code = Value(row, numbers);
            if (code.Length == 0)
            {
                problems.Add($"{shown}: a row has no item number and gives nothing");
                continue;
            }

            if (code.Contains(TextEncodings.Unreadable))
            {
                unread++;
                required |= fields.Any(f => ItemRule.Regulated.Contains(f.Field) && Value(row, f.Columns).Length > 0);
                continue;
            }

            if (items.ContainsKey(code))
            {
                problems.Add($"{shown}: item {code} is given more than once; only the first row is used");
                continue;
            }

            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string field, string[] from) in fields)
            {
                string value = Value(row, from);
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

        return new ItemValueTable(shown, items, problems, lost is not null ? Unread(lost) : required ? Unread(why!) : null)
        {
            _table = table,
            _gives = new(fields.Where(f => f.Columns.Any(table.HasColumn)).Select(f => f.Field), StringComparer.OrdinalIgnoreCase),
        };
    }

    /// <summary>
    /// The columns that look to hold the item numbers <paramref name="codes"/>, going by the
    /// values in them and not by what they are called: the one holding most of them first. A
    /// column is one when it holds at least half as many of them, each counted once, as it has
    /// filled rows, or as there are of them, whichever is fewer: so a list that also has items
    /// the station does not sell is found, and so is one of a few corrections. At least nine in
    /// ten of its values differ from each other, as item numbers do, where counts or weights
    /// that happen to be some items' numbers repeat; and it holds at least half as many as the
    /// first does, where a supplier's own numbers match only some (D71).
    /// </summary>
    public IReadOnlyList<(string Column, int Held)> ColumnsHolding(IEnumerable<string> codes)
    {
        var wanted = new HashSet<string>(codes, StringComparer.OrdinalIgnoreCase);
        var found = new List<(string Column, int Held)>();
        foreach (string column in Header.Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            string[] filled = [.. _table!.Rows.Select(r => _table.Get(r, column).Trim()).Where(v => v.Length > 0)];
            string[] different = [.. filled.Distinct(StringComparer.OrdinalIgnoreCase)];
            int held = different.Count(wanted.Contains);
            if (held > 0 && held * 2 >= Math.Min(filled.Length, wanted.Count) && different.Length * 10 >= filled.Length * 9)
            {
                found.Add((column, held));
            }
        }

        // One with far fewer than the first is another number that is also some of these, as a supplier's can be.
        int most = found.Select(f => f.Held).DefaultIfEmpty().Max();
        return [.. found.Where(f => f.Held * 2 >= most).OrderByDescending(f => f.Held)];
    }

    /// <summary>The field a row's item is known by.</summary>
    public const string ItemNumber = "itemNumber";

    private static bool IsItemNumber(string field) => field.Equals(ItemNumber, StringComparison.OrdinalIgnoreCase);

    private static string Named(string[] columns) => string.Join(" or ", columns.Select(c => $"\"{c}\""));

    private static string Unread(string why) => $"the item values could not be read, so what they correct is not known: {why}";
}
