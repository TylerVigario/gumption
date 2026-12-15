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
        List<string> notes,
        IReadOnlyList<string>? holds = null)
    {
        Code = code;
        Fields = fields;
        Sources = sources;
        Notes = notes;
        Holds = holds ?? [];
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

    /// <summary>
    /// Reasons this product must not print at all, whatever the design, e.g. its facts
    /// come from an offline copy older than the site allows. Empty for a product that may print.
    /// </summary>
    public IReadOnlyList<string> Holds { get; }

    public string Get(string field) => Fields.TryGetValue(field, out string? v) ? v : string.Empty;

    /// <summary>A product from field values alone -- for previews and tests, not for printing real stock.</summary>
    public static Product FromFields(string code, IReadOnlyDictionary<string, string> fields)
    {
        var copy = new Dictionary<string, string>(fields, StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = code };
        return new Product(code, copy, new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), []);
    }

    public override string ToString() => $"{Code} {Name}";
}

/// <param name="Products">The station's products.</param>
/// <param name="Problems">What went wrong while loading, for the preflight report.</param>
/// <param name="Facts">The facts as read, from their source or from the offline copy. Null when there is no facts source.</param>
/// <param name="Items">The items as read, from their source or from the offline copy.</param>
public sealed record ProductLoadResult(IReadOnlyList<Product> Products, IReadOnlyList<string> Problems, FactsLoad? Facts = null, ItemsLoad? Items = null)
{
    /// <summary>When the facts came from the offline copy: when it was last confirmed current. Null when the facts source was read, or there is none.</summary>
    public DateTimeOffset? FactsCopyConfirmed => Facts?.CopyConfirmed;
}

/// <summary>
/// Builds a station's products from an item source and, optionally, a facts source.
/// It depends on neither kind of source's insides: a CSV file, a register's database
/// and a facts service are all adapters behind <see cref="IItemSource"/> and
/// <see cref="IFactsSource"/>.
/// </summary>
public static class ProductLoader
{
    /// <summary>Grams per avoirdupois ounce, exactly (NIST).</summary>
    public const double GramsPerOunce = 28.349523125;

    /// <summary>The station's products, from the sources its configuration names.</summary>
    public static ProductLoadResult Load(LabelConfig config, StationProfile station) =>
        Load(station.Products, ProductSources.Items(config, station.Products), ProductSources.Facts(config, station.Products));

    /// <summary>
    /// The products from these sources, with <paramref name="spec"/>'s column map and
    /// include filter. The spec's own paths and facts settings are not read here; they
    /// are the sources' business.
    /// </summary>
    public static ProductLoadResult Load(ProductSourceSpec spec, IItemSource itemSource, IFactsSource? factsSource) =>
        Load(spec, ItemsLoad.Read(itemSource.Load()), factsSource);

    /// <summary>The products from items already read, from their source or a station's offline copy (<see cref="OfflineItemSource"/>).</summary>
    public static ProductLoadResult Load(ProductSourceSpec spec, ItemsLoad itemsLoad, IFactsSource? factsSource)
    {
        var problems = new List<string>(itemsLoad.Problems);
        ItemList items = itemsLoad.Items;
        problems.AddRange(ColumnFaults(items, spec));

        FactsLoad? load = factsSource?.Load();
        FactsCopy? facts = load?.Copy;
        if (load is not null)
        {
            problems.AddRange(load.Problems);
        }

        IReadOnlyList<string> holds = [.. new[] { itemsLoad.Hold, load?.Hold }.OfType<string>()];

        string codeColumns = spec.Columns.TryGetValue("itemNumber", out string? c) ? c : "itemNumber";

        // Matched by exact header, unlike every other column: an item list can have
        // "Product" holding the product's *name* beside "product"
        // holding the facts key. A case-insensitive match confuses the two.
        int keyColumn = facts?.ItemKeyColumn is { } k ? items.ExactColumn(k) : -1;

        var products = new List<Product>(items.Rows.Count);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var include = spec.Include
            .Select(kv => (Column: kv.Key, Pattern: new System.Text.RegularExpressions.Regex(kv.Value, System.Text.RegularExpressions.RegexOptions.CultureInvariant)))
            .ToList();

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
            if (facts is not null)
            {
                string? keyed = keyColumn >= 0 ? (keyColumn < row.Length ? row[keyColumn].Trim() : string.Empty) : null;
                FactsMatch match = facts.Find(code, keyed);
                notes.AddRange(match.Notes);
                if (match.Product is { } product)
                {
                    foreach ((string column, string value) in match.Columns)
                    {
                        raw[$"facts.{column}"] = value;
                    }

                    raw["facts.key"] = product;
                }
            }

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

            products.Add(new Product(code, fields, sources, notes, holds));
        }

        if (excluded > 0)
        {
            problems.Add($"{items.Source}: {excluded} row(s) left out by the include filter");
        }

        return new ProductLoadResult(products, problems, load, itemsLoad);
    }

    /// <summary>
    /// The columns this station is set up to read that <paramref name="items"/> lacks: the
    /// item number's, each mapped field's, and each the include filter names. Each is
    /// reported rather than read as blanks, and makes the list not a whole one, so a station
    /// that has one prints from its copy (<see cref="OfflineItemSource"/>). A field mapped
    /// to several columns needs one of them. One that names a facts column is not checked
    /// here: the facts may supply it, and the facts source checks its own columns.
    /// </summary>
    public static IReadOnlyList<string> ColumnFaults(ItemList items, ProductSourceSpec spec)
    {
        var faults = new List<string>();
        if (items.Header.Count == 0)
        {
            return faults; // nothing was read: a fault of its own
        }

        void Need(string chain, string why)
        {
            string[] columns = chain.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (columns.Length > 0 && !columns.Any(items.HasColumn) && !columns.Any(c => c.StartsWith("facts.", StringComparison.OrdinalIgnoreCase)))
            {
                faults.Add($"{items.Source}: there is no column {string.Join(" or ", columns.Select(c => $"\"{c}\""))}, {why}");
            }
        }

        Need(spec.Columns.TryGetValue("itemNumber", out string? code) ? code : "itemNumber", "which holds each row's item number");
        foreach ((string field, string chain) in spec.Columns.Where(kv => !string.Equals(kv.Key, "itemNumber", StringComparison.OrdinalIgnoreCase)))
        {
            Need(chain, $"which this station reads for {field}");
        }

        foreach (string column in spec.Include.Keys)
        {
            Need(column, "which the include filter names; no rows match it");
        }

        return faults;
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
}
