using System.Globalization;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>One product at one site, as the label sees it: a bag of named fields.</summary>
public sealed class Product
{
    internal Product(
        string code,
        Dictionary<string, string> fields,
        Dictionary<string, string> sources,
        List<string> notes)
    {
        Code = code;
        Fields = fields;
        Sources = sources;
        Notes = notes;
    }

    /// <summary>The item number: the till system's code for the product.</summary>
    public string Code { get; }

    public string Name => Get("name");

    public string Price => Get("price");

    /// <summary>The product's own template code, mapped per station to a design. A default only.</summary>
    public string TemplateCode => Get("template");

    public IReadOnlyDictionary<string, string> Fields { get; }

    /// <summary>For mapped fields: which column supplied the value, e.g. <c>facts.ingredients</c>.</summary>
    public IReadOnlyDictionary<string, string> Sources { get; }

    /// <summary>Data problems found while assembling this product, for the preflight report.</summary>
    public IReadOnlyList<string> Notes { get; }

    public string Get(string field) => Fields.TryGetValue(field, out string? v) ? v : string.Empty;

    /// <summary>A product from field values alone -- for previews and tests, not for printing real stock.</summary>
    public static Product FromFields(string code, IReadOnlyDictionary<string, string> fields)
    {
        var copy = new Dictionary<string, string>(fields, StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = code };
        return new Product(code, copy, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), []);
    }

    public override string ToString() => $"{Code} {Name}";
}

public sealed record ProductLoadResult(IReadOnlyList<Product> Products, IReadOnlyList<string> Problems);

/// <summary>Builds a station's products from its item list and, optionally, the product facts.</summary>
public static class ProductLoader
{
    /// <summary>Grams per avoirdupois ounce, exactly (NIST).</summary>
    public const double GramsPerOunce = 28.349523125;

    public static ProductLoadResult Load(LabelConfig config, StationProfile station)
    {
        ProductSourceSpec spec = station.Products;
        var problems = new List<string>();

        CsvTable items = CsvTable.Load(config.ResolvePath(spec.Path));
        problems.AddRange(items.Problems);

        FactsIndex? facts = null;
        if (spec.Facts is not null)
        {
            facts = FactsIndex.Load(config, spec.Facts, problems);
        }

        string codeColumns = spec.Columns.TryGetValue("itemNumber", out string? c) ? c : "itemNumber";

        // Matched by exact header, unlike every other column: an item list can have
        // "Product" holding the product's *name* beside "product"
        // holding the facts key. A case-insensitive match confuses the two.
        int keyColumn = spec.Facts is { } f
            ? items.Header.ToList().FindIndex(h => string.Equals(h, f.ProductColumn, StringComparison.Ordinal))
            : -1;

        var products = new List<Product>(items.Rows.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var include = spec.Include
            .Select(kv => (Column: kv.Key, Pattern: new System.Text.RegularExpressions.Regex(kv.Value, System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
            .ToList();
        foreach ((string column, _) in include.Where(f => !items.HasColumn(f.Column)))
        {
            problems.Add($"{items.Source}: the include filter names column \"{column}\", which the file does not have; no rows match it");
        }

        int excluded = 0;
        foreach (string[] row in items.Rows)
        {
            if (!include.All(f => f.Pattern.IsMatch(items.Get(row, f.Column))))
            {
                excluded++;
                continue;
            }

            var raw = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string header in items.Header)
            {
                raw.TryAdd(header, items.Get(row, header).Trim());
            }

            string code = FirstNonEmpty(raw, codeColumns, out _);
            if (code.Length == 0)
            {
                problems.Add($"{items.Source}: a row has no item number and was skipped ({Describe(raw)})");
                continue;
            }

            if (!seen.Add(code))
            {
                problems.Add($"{items.Source}: item number {code} appears more than once; only the first row is used");
                continue;
            }

            var notes = new List<string>();
            facts?.Attach(code, raw, notes, keyColumn >= 0 ? (keyColumn < row.Length ? row[keyColumn].Trim() : string.Empty) : null);

            var fields = new Dictionary<string, string>(raw, StringComparer.OrdinalIgnoreCase);
            var sources = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach ((string field, string chain) in spec.Columns)
            {
                fields[field] = FirstNonEmpty(raw, chain, out string? used);
                if (used is not null)
                {
                    sources[field] = used;
                }
            }

            fields["itemNumber"] = code;
            AddComputed(fields);

            products.Add(new Product(code, fields, sources, notes));
        }

        if (excluded > 0)
        {
            problems.Add($"{items.Source}: {excluded} row(s) left out by the include filter");
        }

        return new ProductLoadResult(products, problems);
    }

    /// <summary>
    /// <c>fixedWeightGrams</c>: the metric equivalent of the ounces, for a design that
    /// prints one, e.g. "NET WT 7 OZ (198 g)". FDA allows a metric statement but does
    /// not require one (21 CFR 101.7(p)), so printing it is the design's choice.
    /// <b>Rounded down</b>, so it never overstates the contents; 7 oz is 198.45 g and
    /// prints as 198. Rounding down is this program's choice, not a rule found in 101.7.
    /// </summary>
    private static void AddComputed(Dictionary<string, string> fields)
    {
        if (fields.TryGetValue("fixedWeight", out string? oz) &&
            double.TryParse(oz, NumberStyles.Float, CultureInfo.InvariantCulture, out double ounces) &&
            ounces > 0)
        {
            fields["fixedWeightGrams"] = Math.Floor((ounces * GramsPerOunce) + 1e-9).ToString(CultureInfo.InvariantCulture);
        }
        else
        {
            fields["fixedWeightGrams"] = string.Empty;
        }
    }

    private static string FirstNonEmpty(Dictionary<string, string> raw, string chain, out string? used)
    {
        foreach (string source in chain.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw.TryGetValue(source, out string? v) && v.Length > 0)
            {
                used = source;
                return v;
            }
        }

        used = null;
        return string.Empty;
    }

    private static string Describe(Dictionary<string, string> raw) =>
        string.Join(", ", raw.Where(kv => kv.Value.Length > 0).Take(3).Select(kv => $"{kv.Key}={kv.Value}"));

    /// <summary>The facts table, indexed for the join.</summary>
    private sealed class FactsIndex
    {
        private readonly FactsSpec _spec;
        private readonly CsvTable _table;
        private readonly Dictionary<(string Site, string Code), string> _keys;
        private readonly Dictionary<string, List<string[]>> _current;
        private readonly List<(string Column, System.Text.RegularExpressions.Regex Pattern)> _expect;

        private FactsIndex(
            FactsSpec spec,
            CsvTable table,
            Dictionary<(string, string), string> keys,
            Dictionary<string, List<string[]>> current)
        {
            _spec = spec;
            _table = table;
            _keys = keys;
            _current = current;
            _expect = spec.Expect
                .Select(kv => (kv.Key, new System.Text.RegularExpressions.Regex(kv.Value, System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
                .ToList();
        }

        public static FactsIndex Load(LabelConfig config, FactsSpec spec, List<string> problems)
        {
            CsvTable table = CsvTable.Load(config.ResolvePath(spec.Table));
            problems.AddRange(table.Problems);

            var keys = new Dictionary<(string, string), string>(SiteCodeComparer.Instance);
            if (spec.Keys is { } keysPath)
            {
                CsvTable keysTable = CsvTable.Load(config.ResolvePath(keysPath));
                problems.AddRange(keysTable.Problems);
                foreach (string[] row in keysTable.Rows)
                {
                    string site = keysTable.Get(row, "site").Trim();
                    string code = keysTable.Get(row, "code").Trim();
                    string product = keysTable.Get(row, "product").Trim();
                    if (site.Length == 0 || code.Length == 0 || product.Length == 0)
                    {
                        continue;
                    }

                    if (!keys.TryAdd((site, code), product))
                    {
                        problems.Add($"{keysTable.Source}: {site} code {code} is mapped more than once; the first is used");
                    }
                }
            }

            var include = spec.Include
                .Select(kv => (Column: kv.Key, Pattern: new System.Text.RegularExpressions.Regex(kv.Value, System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
                .ToList();

            var current = new Dictionary<string, List<string[]>>(StringComparer.OrdinalIgnoreCase);
            foreach (string[] row in table.Rows)
            {
                if (spec.StatusColumn is { } status &&
                    !string.Equals(table.Get(row, status).Trim(), spec.CurrentStatus, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!include.All(f => f.Pattern.IsMatch(table.Get(row, f.Column))))
                {
                    continue;
                }

                string product = table.Get(row, spec.KeyColumn).Trim();
                if (!current.TryGetValue(product, out List<string[]>? list))
                {
                    current[product] = list = [];
                }

                list.Add(row);
            }

            return new FactsIndex(spec, table, keys, current);
        }

        public void Attach(string code, Dictionary<string, string> raw, List<string> notes, string? keyed)
        {
            // An item list that carries the product id is authoritative: a keys file can
            // leave a code unmapped on purpose, and the fallback site would map it wrongly.
            if (keyed is not null)
            {
                if (keyed.Length == 0)
                {
                    notes.Add("no facts key in the item list");
                    return;
                }

                AttachProduct(keyed, raw, notes);
                return;
            }

            if (_spec.Site is null || !_keys.TryGetValue((_spec.Site, code), out string? product))
            {
                if (_spec.FallbackSite is { } fallback && _keys.TryGetValue((fallback, code), out product))
                {
                    notes.Add($"facts taken from {fallback}'s mapping ({product}); check it is the same product at this site");
                }
                else
                {
                    notes.Add("no facts mapping for this code");
                    return;
                }
            }

            AttachProduct(product, raw, notes);
        }

        private void AttachProduct(string product, Dictionary<string, string> raw, List<string> notes)
        {
            if (!_current.TryGetValue(product, out List<string[]>? rows))
            {
                notes.Add($"the facts table has no current row for {product}");
                return;
            }

            if (rows.Count > 1)
            {
                notes.Add($"the facts table has {rows.Count} current rows for {product}; the first is used");
            }

            string[] row = rows[0];
            foreach (string header in _table.Header)
            {
                raw[$"facts.{header}"] = _table.Get(row, header).Trim();
            }

            raw["facts.key"] = product;

            foreach ((string column, System.Text.RegularExpressions.Regex pattern) in _expect)
            {
                string value = _table.Get(row, column).Trim();
                if (!pattern.IsMatch(value))
                {
                    notes.Add($"the facts table's {column} for {product} is \"{value}\", not what this station expects ({pattern})");
                }
            }
        }
    }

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
