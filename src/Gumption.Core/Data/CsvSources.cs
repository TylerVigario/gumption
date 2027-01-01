using System.Text.RegularExpressions;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>The sources a station's configuration names.</summary>
public static class ProductSources
{
    /// <summary>
    /// The source of <paramref name="spec"/>'s item list. Throws <see cref="InvalidDataException"/>
    /// for a station with no list named, rather than read an empty path as the site's folder.
    /// </summary>
    public static IItemSource Items(LabelConfig config, ProductSourceSpec spec) => !spec.HasList
        ? throw new InvalidDataException("the station has no product list yet: its guided setup, or Stations, names one")
        : spec.Kind switch
    {
        ProductSourceKind.Csv => new CsvItemSource(config.ResolvePath(spec.Path), Encoding(spec.Encoding, "products.encoding"), Delimiter(spec.Delimiter)),
        ProductSourceKind.Excel => new ExcelItemSource(config.ResolvePath(spec.Path), spec.Sheet),
        ProductSourceKind.Odbc => new OdbcItemSource(spec.Odbc ?? throw new InvalidDataException("products.odbc: a database list needs its connection and query")),
        _ => throw new NotSupportedException($"item source {spec.Kind}"),
    };

    public static IFactsSource? Facts(LabelConfig config, ProductSourceSpec spec) =>
        spec.Facts is not { } facts ? null
            : facts.IsLarder ? new LarderFileSource(config.ResolvePath(facts.Table), facts.Site)
            : new FactsTableSource(facts, config.ResolvePath(facts.Table), facts.Keys is { } keys ? config.ResolvePath(keys) : null, Encoding(facts.Encoding, "products.facts.encoding"), spec.Columns);

    /// <summary>
    /// Whether reading this station's item list waits on something besides this computer: a
    /// database, or a file on another computer's share. One that does not answer holds
    /// whoever reads it, for 20 seconds and more, so a screen reads it away from its window.
    /// </summary>
    public static bool ItemsAreElsewhere(LabelConfig config, ProductSourceSpec spec) =>
        spec.HasList && (spec.Kind == ProductSourceKind.Odbc || IsElsewhere(config.ResolvePath(spec.Path)));

    /// <summary>Whether the station's facts table, or its keys file, is on another computer's share, as <see cref="ItemsAreElsewhere"/> asks of the list.</summary>
    public static bool FactsAreElsewhere(LabelConfig config, ProductSourceSpec spec) =>
        spec.Facts is { } facts && (IsElsewhere(config.ResolvePath(facts.Table)) || facts.Keys is { } keys && IsElsewhere(config.ResolvePath(keys)));

    /// <summary>Whether a full path leads to another computer: a share by its own name, or by a drive letter mapped to one. Asks Windows about the drive, never the share.</summary>
    public static bool IsElsewhere(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            bool device = path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal);
            return !device || path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase);
        }

        return Path.GetPathRoot(path) is { Length: >= 2 } root && root[1] == ':' && new DriveInfo(root[..1]).DriveType == DriveType.Network;
    }

    /// <summary>The keys file <paramref name="facts"/> names, read now; null when it names none.</summary>
    public static CsvTable? Keys(LabelConfig config, FactsSpec facts) =>
        !facts.IsLarder && facts.Keys is { } keys ? FactsTableSource.Table(config.ResolvePath(keys), facts.KeysSheet, "facts.keysSheet", Encoding(facts.Encoding, "products.facts.encoding")) : null;

    /// <summary>The station's item values, read now; null when it names none (D17).</summary>
    public static ItemValueTable? ItemValues(LabelConfig config, ProductSourceSpec spec) =>
        string.IsNullOrWhiteSpace(spec.ItemValues) ? null : ItemValueTable.Load(config.ResolvePath(spec.ItemValues), spec.ItemValuesSheet, spec.ItemValues, spec.ItemValuesColumns);

    // The configuration's checks refuse an unknown name; this is for a source made without them.
    private static System.Text.Encoding Encoding(string? name, string at) =>
        TextEncodings.Find(name) ?? throw new InvalidDataException($"{at}: \"{name}\" is not an encoding this computer knows");

    private static ListDelimiter Delimiter(string? name) =>
        ListDelimiters.Find(name) ?? throw new InvalidDataException($"products.delimiter: \"{name}\" is not a separator Gumption reads; use {ListDelimiters.Names}");
}

/// <summary>
/// An item list in a CSV file, in <paramref name="encoding"/> unless a byte-order mark says
/// otherwise, its values separated by <paramref name="delimiter"/> (commas when null).
/// </summary>
/// <remarks>
/// What makes the file not a whole list -- empty, cut short inside a quoted field, a
/// record of the wrong length, a doubled column, text not in its encoding, a header that
/// holds another separator -- is a fault (<see cref="ItemList.Faults"/>).
/// </remarks>
public sealed class CsvItemSource(string path, System.Text.Encoding? encoding = null, ListDelimiter? delimiter = null) : IItemSource
{
    public string Source => path;

    public ItemList Load()
    {
        CsvTable table = CsvTable.Load(path, encoding, delimiter);
        return new ItemList(table.Source, table.Header, table.Rows, table.Problems) { Faults = table.Problems };
    }
}

/// <summary>
/// Facts in a table, one row per product or per version of one, reached from a
/// site's item codes through a keys file (<c>site,code,product</c>) or a product column
/// in the item list. Each is a CSV file, or a sheet of an Excel workbook (D39). See
/// <see cref="FactsSpec"/>.
/// </summary>
/// <param name="columns">The station's fields and the columns they are mapped to, those of this table among them.</param>
public sealed class FactsTableSource(
    FactsSpec spec, string tablePath, string? keysPath, System.Text.Encoding? encoding = null, IReadOnlyDictionary<string, string>? columns = null) : IFactsSource
{
    public string Source => Named(tablePath, spec.Sheet);

    /// <summary>
    /// The table at <paramref name="path"/>: a workbook's sheet where the file is one by its
    /// name, else CSV. <paramref name="setting"/> is what names the sheet, for a workbook
    /// with several.
    /// </summary>
    internal static CsvTable Table(string path, string? sheet, string setting, System.Text.Encoding? encoding) =>
        ExcelWorkbook.IsNamed(path)
            ? CsvTable.Of(ExcelWorkbook.List(path, Sheet(sheet), Named(path, sheet), $"set {setting} to the one to read"))
            : CsvTable.Load(path, encoding);

    private static string? Sheet(string? sheet) => string.IsNullOrWhiteSpace(sheet) ? null : sheet.Trim();

    // Another sheet is another table, whose offline copy is not this one's.
    private static string Named(string path, string? sheet) =>
        ExcelWorkbook.IsNamed(path) && Sheet(sheet) is { } name ? $"{path} [{name}]" : path;

    public FactsLoad Load() => FactsLoad.Read(Read());

    /// <summary>The table and keys file, read into a copy: current rows by product, and this site's codes.</summary>
    /// <remarks>
    /// What makes a file not a whole table -- empty, cut short inside a quoted field, a
    /// record of the wrong length, a doubled or missing column the read needs, text not in
    /// its encoding -- is a fault (<see cref="FactsCopy.Faults"/>): such a read does not
    /// replace a whole offline copy. What concerns single products is not. A row whose
    /// status cannot be read might be the current one, so its product is given no facts
    /// rather than an older row's.
    /// </remarks>
    public FactsCopy Read()
    {
        var faults = new List<string>();
        var problems = new List<string>();
        CsvTable table = Table(tablePath, spec.Sheet, "facts.sheet", encoding);
        Report(table);
        if (table.Header.Count > 0)
        {
            Need(table, spec.KeyColumn, "which names each row's product");
            if (spec.StatusColumn is { } statusColumn)
            {
                Need(table, statusColumn, $"which says which rows are {spec.CurrentStatus}");
            }

            foreach (string column in spec.Include.Keys)
            {
                Need(table, column, "which the include filter names");
            }

            // A field mapped to several needs one of them, as the list's does. "facts.key" is the join's, not a column.
            foreach ((string field, string chain) in columns ?? new Dictionary<string, string>())
            {
                string[] named = [.. chain.Split('|', StringSplitOptions.TrimEntries)
                    .Where(c => c.StartsWith("facts.", StringComparison.OrdinalIgnoreCase)).Select(c => c["facts.".Length..])];
                if (named.Length > 0 && !named.Contains("key", StringComparer.OrdinalIgnoreCase))
                {
                    string[] there = [.. named.Where(table.HasColumn)];
                    Need(table, there.FirstOrDefault(c => !NothingReads(table, c)) ?? there.FirstOrDefault() ?? string.Join("\" or \"", named), $"which this station reads for {field}");
                }
            }
        }

        var keys = new Dictionary<(string Site, string Code), string>(SiteCodeComparer.Instance);
        if (keysPath is not null)
        {
            CsvTable keysTable = Table(keysPath, spec.KeysSheet, "facts.keysSheet", encoding);
            Report(keysTable);
            if (keysTable.Header.Count > 0)
            {
                foreach (string column in (string[])["site", "code", "product"])
                {
                    string named = spec.KeysColumn(column);
                    Need(keysTable, named, named == column ? "which every keys file has" : $"which keysColumns names for the keys file's {column}");
                }
            }

            foreach (string[] row in keysTable.Rows)
            {
                string site = keysTable.Get(row, spec.KeysColumn("site")).Trim();
                string code = keysTable.Get(row, spec.KeysColumn("code")).Trim();
                string product = keysTable.Get(row, spec.KeysColumn("product")).Trim();
                if (site.Length == 0 || code.Length == 0)
                {
                    continue;
                }

                if (Unread(site) || Unread(code))
                {
                    problems.Add($"{keysTable.Source}: the row for {(Unread(product) || product.Length == 0 ? "a product" : product)} has a {(Unread(site) ? "site" : "code")} that cannot be read, and is not used");
                    continue;
                }

                if (!keys.TryAdd((site, code), product))
                {
                    problems.Add($"{keysTable.Source}: {site} code {code} is mapped more than once; the first is used");
                }
            }
        }

        // This store's own rows, and no other store's: registers numbered apart reuse codes,
        // so another store's row for the same code can be another product. A row with no
        // product says the code is no product here, on purpose.
        var map = new Dictionary<string, FactsCopyMapping>(StringComparer.OrdinalIgnoreCase);
        if (spec.Site is { } here)
        {
            foreach (((string site, string code), string product) in keys)
            {
                if (string.Equals(site, here, StringComparison.OrdinalIgnoreCase))
                {
                    map.TryAdd(code, Unread(product)
                        ? new FactsCopyMapping(string.Empty, $"the keys file's product for {here}'s code {code} cannot be read, so it has no facts")
                        : product.Length > 0
                        ? new FactsCopyMapping(product)
                        : new FactsCopyMapping(string.Empty, $"the keys file names no product for {here}'s code {code}, so it has no facts"));
                }
            }
        }

        List<(string Column, Regex Pattern)> include = Patterns(spec.Include);
        List<(string Column, Regex Pattern)> expect = Patterns(spec.Expect);

        var current = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);
        var unsure = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // product, and the column that cannot be read
        int nameless = 0;
        foreach (string[] row in table.Rows)
        {
            // A row another column leaves out is out, whatever cannot be read in this one.
            string? unread = null;
            if (spec.StatusColumn is { } status && Unread(table.Get(row, status)))
            {
                unread = status;
            }
            else if (spec.StatusColumn is { } readable &&
                !string.Equals(table.Get(row, readable).Trim(), spec.CurrentStatus, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            unread ??= include.Select(f => f.Column).FirstOrDefault(c => Unread(table.Get(row, c)));
            if (!include.All(f => Unread(table.Get(row, f.Column)) || SitePattern.IsMatch(f.Pattern, table.Get(row, f.Column), $"the facts include filter on {f.Column}")))
            {
                continue;
            }

            string product = table.Get(row, spec.KeyColumn).Trim();
            if (product.Length == 0)
            {
                continue; // no item can name an empty product
            }

            if (Unread(product))
            {
                nameless++;
                continue;
            }

            if (unread is not null)
            {
                unsure.TryAdd(product, unread);
                continue;
            }

            if (!current.TryGetValue(product, out List<string[]>? list))
            {
                current[product] = list = [];
            }

            list.Add(row);
        }

        if (nameless > 0)
        {
            problems.Add($"{table.Source}: {Counted.Of(nameless, "row")} with a {spec.KeyColumn} that cannot be read {(nameless == 1 ? "is" : "are")} not used");
        }

        foreach ((string product, string column) in unsure)
        {
            current.Remove(product);
            problems.Add($"{table.Source}: a row for {product} has a {column} that cannot be read, so which of its rows to use is not known, and {product} has no facts until it can");
        }

        var products = new Dictionary<string, FactsCopyProduct>(StringComparer.OrdinalIgnoreCase);
        foreach ((string product, List<string[]> rows) in current)
        {
            var notes = new List<string>();
            if (rows.Count > 1)
            {
                notes.Add($"the facts table has {rows.Count} current rows for {product}; the first is used");
            }

            string[] row = rows[0];
            var columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string header in table.Header)
            {
                columns[header] = table.Get(row, header).Trim();
            }

            foreach ((string column, Regex pattern) in expect)
            {
                string value = table.Get(row, column).Trim();
                if (!SitePattern.IsMatch(pattern, value, $"the facts expect check on {column}"))
                {
                    notes.Add($"the facts table's {column} for {product} is \"{value}\", not what this station expects ({pattern})");
                }
            }

            products[product] = new FactsCopyProduct(columns, notes);
        }

        return new FactsCopy
        {
            Source = table.Source,
            ItemKeyColumn = spec.ProductColumn,
            Products = products,
            Map = map,
            Problems = [.. faults, .. problems],
            Faults = faults,
        };

        // A missing column used to read as no rows at all, and said nothing.
        void Need(CsvTable file, string column, string why)
        {
            if (!file.HasColumn(column))
            {
                faults.Add($"{file.Source}: there is no column \"{column}\", {why}");
            }
            else if (NothingReads(file, column))
            {
                faults.Add($"{file.Source}: nothing in column \"{column}\" can be read, {why}");
            }
        }

        // A column with something in it, and none of it text that can be read.
        static bool NothingReads(CsvTable file, string column) =>
            file.Rows.Any(row => Unread(file.Get(row, column))) && file.Rows.All(row => Unread(file.Get(row, column)) || string.IsNullOrWhiteSpace(file.Get(row, column)));

        void Report(CsvTable file)
        {
            faults.AddRange(file.Faults);
            problems.AddRange(file.Problems.Except(file.Faults));
        }

        static bool Unread(string value) => value.Contains(TextEncodings.Unreadable);
    }

    internal static List<(string Column, Regex Pattern)> Patterns(IEnumerable<KeyValuePair<string, string>> patterns) =>
        patterns.Select(kv => (kv.Key, SitePattern.Create(kv.Value))).ToList();

    private sealed class SiteCodeComparer : IEqualityComparer<(string Site, string Code)>
    {
        public static readonly SiteCodeComparer Instance = new();

        public bool Equals((string Site, string Code) x, (string Site, string Code) y) =>
            string.Equals(x.Site, y.Site, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(x.Code, y.Code, StringComparison.OrdinalIgnoreCase);

        public int GetHashCode((string Site, string Code) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Site),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Code));
    }
}
