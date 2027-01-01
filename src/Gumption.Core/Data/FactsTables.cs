using System.Text;
using System.Text.RegularExpressions;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>
/// What a station's facts files hold, for whoever sets them up (D82): the sheets, columns and
/// values there are to choose from, and which columns match the product list's. What prints is
/// <see cref="FactsTableSource"/>'s.
/// </summary>
/// <param name="Facts">The facts table's file.</param>
/// <param name="Keys">The linking file, or null where the station names none.</param>
public sealed record FactsTables(FactsFile Facts, FactsFile? Keys)
{
    /// <summary>Larder's file (D84), whichever store it is for; null where the station reads a table, or it could not be read.</summary>
    public LarderFile? Larder { get; private init; }

    /// <summary>The files <paramref name="spec"/> names, read now. One that cannot be read says why, and is not thrown.</summary>
    public static FactsTables Read(LabelConfig config, FactsSpec spec)
    {
        if (spec.IsLarder)
        {
            return ReadLarder(config.ResolvePath(spec.Table));
        }

        Encoding? encoding = TextEncodings.Find(spec.Encoding);
        return new FactsTables(
            FactsFile.Read(config.ResolvePath(spec.Table), spec.Sheet, encoding),
            string.IsNullOrWhiteSpace(spec.Keys) ? null : FactsFile.Read(config.ResolvePath(spec.Keys), spec.KeysSheet, encoding));
    }

    private static FactsTables ReadLarder(string path)
    {
        try
        {
            return new FactsTables(new FactsFile([], null, null), null) { Larder = LarderFileSource.Open(path) };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            return new FactsTables(new FactsFile([], null, ex.Message), null);
        }
    }

    /// <summary>
    /// The products with several rows in use, of which a label reads the first: old rows kept in
    /// the file while nothing is set to tell them apart, or a new one not yet put in the old
    /// one's place.
    /// </summary>
    public IReadOnlyList<string> InUseTwice(FactsSpec facts) =>
        Facts.Table is not { } table || !table.HasColumn(facts.KeyColumn)
            ? []
            :
            [
                .. InUse(table, facts).Select(row => table.Get(row, facts.KeyColumn).Trim()).Where(p => p.Length > 0 && !p.Contains(TextEncodings.Unreadable))
                    .GroupBy(p => p, StringComparer.OrdinalIgnoreCase).Where(g => g.Skip(1).Any()).Select(g => g.Key),
            ];

    /// <summary>The rows in use as <paramref name="facts"/> tells them, as <see cref="FactsTableSource.Read"/> does.</summary>
    private static IEnumerable<string[]> InUse(CsvTable table, FactsSpec facts)
    {
        (string Column, Regex Pattern)[] include = [.. FactsTableSource.Patterns(facts.Include.Where(f => SitePattern.Problem(f.Value) is null))];
        return table.Rows.Where(row =>
            (facts.StatusColumn is not { } status || !table.HasColumn(status) || table.Get(row, status).Trim().Equals(facts.CurrentStatus, StringComparison.OrdinalIgnoreCase))
            && include.All(f => SitePattern.IsMatch(f.Pattern, table.Get(row, f.Column), $"the facts include filter on {f.Column}")));
    }

    /// <summary>
    /// The columns of the facts and of the product list that hold the same products, the best
    /// first, to link the two by. The facts' names a product: nearly every row in use has a
    /// value of its own there. The list's has at least half as many of those products as there
    /// are of either, so a department's few numbers are not taken for products, and half as
    /// many as the best pair, as <see cref="ItemValueTable.ColumnsHolding"/> asks of item
    /// numbers. It may name a product on several rows, for each size it is sold in.
    /// </summary>
    public IReadOnlyList<FactsPair> Pairs(ProductSourceSpec spec, ItemList items)
    {
        if (Facts.Table is not { } table || spec.Facts is not { } facts)
        {
            return [];
        }

        var selection = new RowSelection(spec);
        string[][] read = [.. items.Rows.Where(row => selection.Of(items, row) == RowReading.Read)];
        string[][] inUse = [.. InUse(table, facts)];
        string[] numbers = (spec.Columns.GetValueOrDefault("itemNumber") ?? "itemNumber").Split('|', StringSplitOptions.TrimEntries);

        var found = new List<(FactsPair Pair, int Products)>();
        foreach (string column in Facts.Header)
        {
            string[] filled = [.. inUse.Select(row => table.Get(row, column).Trim()).Where(v => v.Length > 0)];
            var names = new HashSet<string>(filled, StringComparer.OrdinalIgnoreCase);
            if (names.Count * 10 < filled.Length * 9)
            {
                continue;
            }

            for (int i = 0; i < items.Header.Count; i++)
            {
                string[] matched = [.. read.Where(row => i < row.Length).Select(row => row[i].Trim()).Where(names.Contains)];
                int products = matched.Distinct(StringComparer.OrdinalIgnoreCase).Count();
                if (items.Header[i].Length > 0 && products > 0 && products * 2 >= Math.Min(names.Count, read.Length))
                {
                    found.Add((new FactsPair(column, items.Header[i], matched.Length, read.Length), products));
                }
            }
        }

        int most = found.Select(f => f.Products).DefaultIfEmpty().Max();
        return
        [
            .. found.Where(f => f.Products * 2 >= most)
                .OrderByDescending(f => f.Products)
                .ThenByDescending(f => numbers.Contains(f.Pair.List, StringComparer.OrdinalIgnoreCase))
                .ThenByDescending(f => f.Pair.Matched)
                .Select(f => f.Pair),
        ];
    }
}

/// <summary>One file of a station's facts, as it was read to be set up.</summary>
/// <param name="Sheets">A workbook's sheets with anything on them; none for a file of text.</param>
/// <param name="Table">What it holds, or null where it could not be read.</param>
/// <param name="Failed">Why it could not be read, or null.</param>
public sealed record FactsFile(IReadOnlyList<string> Sheets, CsvTable? Table, string? Failed)
{
    public IReadOnlyList<string> Header { get; } = [.. (Table?.Header ?? []).Where(h => h.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Whether it has a column, or has none at all to say so by.</summary>
    public bool Lacks(string column) => Header.Count > 0 && !Header.Contains(column, StringComparer.OrdinalIgnoreCase);

    /// <summary>The different values in a column, in the order they come, for a person to choose from: no more than <paramref name="most"/>.</summary>
    public IReadOnlyList<string> Values(string column, int most = 50) =>
        Table is not { } table || !table.HasColumn(column)
            ? []
            : [.. table.Rows.Select(row => table.Get(row, column).Trim()).Where(v => v.Length > 0 && !v.Contains(TextEncodings.Unreadable)).Distinct(StringComparer.OrdinalIgnoreCase).Take(most)];

    internal static FactsFile Read(string path, string? sheet, Encoding? encoding)
    {
        IReadOnlyList<string> sheets = [];
        try
        {
            if (ExcelWorkbook.IsNamed(path))
            {
                sheets = ExcelWorkbook.Open(path).Sheets;
                if (sheets.Count > 1 && string.IsNullOrWhiteSpace(sheet))
                {
                    return new FactsFile(sheets, null, null); // which to read is to be chosen, which is no failure
                }
            }

            CsvTable table = FactsTableSource.Table(path, sheet, "the sheet", encoding);
            return table.Header.Count == 0 && table.Problems.Count > 0
                ? new FactsFile(sheets, null, table.Problems[0]) // such as a sheet that is not there
                : new FactsFile(sheets, table, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            return new FactsFile(sheets, null, ex.Message);
        }
    }
}

/// <summary>A column of the facts and one of the product list that hold the same values.</summary>
/// <param name="Matched">How many of the list's products are in the facts by it.</param>
/// <param name="Of">How many products the station reads from the list.</param>
public sealed record FactsPair(string Facts, string List, int Matched, int Of);
