using System.Text.RegularExpressions;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>The sources a station's configuration names.</summary>
public static class ProductSources
{
    public static IItemSource Items(LabelConfig config, ProductSourceSpec spec) => spec.Kind switch
    {
        ProductSourceKind.Csv => new CsvItemSource(config.ResolvePath(spec.Path)),
        _ => throw new NotSupportedException($"item source {spec.Kind}"),
    };

    public static IFactsSource? Facts(LabelConfig config, ProductSourceSpec spec) =>
        spec.Facts is { } facts
            ? new CsvFactsSource(facts, config.ResolvePath(facts.Table), facts.Keys is { } keys ? config.ResolvePath(keys) : null)
            : null;
}

/// <summary>An item list in a CSV file.</summary>
public sealed class CsvItemSource(string path) : IItemSource
{
    public ItemList Load()
    {
        CsvTable table = CsvTable.Load(path);
        return new ItemList(table.Source, table.Header, table.Rows, table.Problems);
    }
}

/// <summary>
/// Facts in a CSV table, one row per product or per version of one, reached from a
/// site's item codes through a keys file (<c>site,code,product</c>) or a product column
/// in the item list. See <see cref="FactsSpec"/>.
/// </summary>
public sealed class CsvFactsSource(FactsSpec spec, string tablePath, string? keysPath) : IFactsSource
{
    public string? ItemKeyColumn => spec.ProductColumn;

    public IFactsLookup Load() => Lookup.Load(spec, tablePath, keysPath);

    private static List<(string Column, Regex Pattern)> Patterns(Dictionary<string, string> patterns) =>
        patterns.Select(kv => (kv.Key, new Regex(kv.Value, RegexOptions.CultureInvariant))).ToList();

    private sealed class Lookup : IFactsLookup
    {
        private readonly FactsSpec _spec;
        private readonly CsvTable _table;
        private readonly Dictionary<(string Site, string Code), string> _keys;
        private readonly Dictionary<string, List<string[]>> _current;
        private readonly List<(string Column, Regex Pattern)> _expect;

        private Lookup(
            FactsSpec spec,
            CsvTable table,
            Dictionary<(string, string), string> keys,
            Dictionary<string, List<string[]>> current,
            List<string> problems)
        {
            _spec = spec;
            _table = table;
            _keys = keys;
            _current = current;
            _expect = Patterns(spec.Expect);
            Problems = problems;
        }

        public IReadOnlyList<string> Problems { get; }

        public static Lookup Load(FactsSpec spec, string tablePath, string? keysPath)
        {
            var problems = new List<string>();
            CsvTable table = CsvTable.Load(tablePath);
            problems.AddRange(table.Problems);

            var keys = new Dictionary<(string, string), string>(SiteCodeComparer.Instance);
            if (keysPath is not null)
            {
                CsvTable keysTable = CsvTable.Load(keysPath);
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

            List<(string Column, Regex Pattern)> include = Patterns(spec.Include);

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

            return new Lookup(spec, table, keys, current, problems);
        }

        public FactsMatch Find(string code, string? keyed)
        {
            // An item list that carries the product id is authoritative: a keys file can
            // leave a code unmapped on purpose, and the fallback site would map it wrongly.
            if (keyed is not null)
            {
                return keyed.Length == 0
                    ? FactsMatch.None("no facts key in the item list")
                    : Match(keyed, []);
            }

            var notes = new List<string>();
            if (_spec.Site is null || !_keys.TryGetValue((_spec.Site, code), out string? product))
            {
                if (_spec.FallbackSite is { } fallback && _keys.TryGetValue((fallback, code), out product))
                {
                    notes.Add($"facts taken from {fallback}'s mapping ({product}); check it is the same product at this site");
                }
                else
                {
                    return FactsMatch.None("no facts mapping for this code");
                }
            }

            return Match(product, notes);
        }

        private FactsMatch Match(string product, List<string> notes)
        {
            if (!_current.TryGetValue(product, out List<string[]>? rows))
            {
                notes.Add($"the facts table has no current row for {product}");
                return FactsMatch.None([.. notes]);
            }

            if (rows.Count > 1)
            {
                notes.Add($"the facts table has {rows.Count} current rows for {product}; the first is used");
            }

            string[] row = rows[0];
            var columns = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string header in _table.Header)
            {
                columns[header] = _table.Get(row, header).Trim();
            }

            foreach ((string column, Regex pattern) in _expect)
            {
                string value = _table.Get(row, column).Trim();
                if (!pattern.IsMatch(value))
                {
                    notes.Add($"the facts table's {column} for {product} is \"{value}\", not what this station expects ({pattern})");
                }
            }

            return new FactsMatch(product, columns, notes);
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
