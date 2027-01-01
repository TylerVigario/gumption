using System.Text;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>
/// Rows a store's keys file could gain from another store's: for each item a station
/// lists under a code its own rows do not name, the product another store's row gives
/// that code. Registers numbered apart reuse codes, so the same code can be another
/// product there: these are for a person to check, and nothing here is used when a label
/// prints. A row that is the same product is copied into the keys file as it is; one that
/// is not becomes a row of this store's own with no product.
/// </summary>
public static class KeysProposal
{
    /// <summary>A code this store does not list, and what the other store says it is.</summary>
    /// <param name="NameHere">This store's name for the item.</param>
    /// <param name="Product">The product the other store's row names.</param>
    /// <param name="NameThere">The other store's name for the item, where its list was read; else empty.</param>
    public sealed record Row(string Code, string NameHere, string Product, string NameThere);

    /// <summary>
    /// The rows <paramref name="there"/> gives for <paramref name="products"/>' codes that
    /// <paramref name="here"/> has no row for, in the products' order. A code <paramref name="here"/>
    /// lists with no product is listed, so it is not proposed.
    /// </summary>
    public static IReadOnlyList<Row> For(
        CsvTable keys,
        string here,
        string there,
        IEnumerable<Product> products,
        IReadOnlyDictionary<string, string>? namesThere = null,
        FactsSpec? spec = null)
    {
        string Column(string field) => spec?.KeysColumn(field) ?? field;
        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var theirs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string[] row in keys.Rows)
        {
            string site = keys.Get(row, Column("site")).Trim();
            string code = keys.Get(row, Column("code")).Trim();
            string product = keys.Get(row, Column("product")).Trim();
            if (code.Length == 0 || code.Contains(TextEncodings.Unreadable))
            {
                continue;
            }

            if (string.Equals(site, here, StringComparison.OrdinalIgnoreCase))
            {
                listed.Add(code);
            }
            else if (string.Equals(site, there, StringComparison.OrdinalIgnoreCase) && product.Length > 0 && !product.Contains(TextEncodings.Unreadable))
            {
                theirs.TryAdd(code, product);
            }
        }

        return [.. products
            .Where(p => !listed.Contains(p.Code) && theirs.ContainsKey(p.Code))
            .Select(p => new Row(p.Code, p.Name, theirs[p.Code], namesThere?.GetValueOrDefault(p.Code) ?? string.Empty))];
    }

    /// <summary>
    /// The rows as CSV in the keys file's own columns, so that those kept can be added to it
    /// as they are: its <c>site</c>, <c>code</c> and <c>product</c>, and, where it has a
    /// <c>note</c> column, what they were proposed from and both stores' names for the item.
    /// </summary>
    public static string ToCsv(IReadOnlyList<string> header, string here, string there, IEnumerable<Row> rows, FactsSpec? spec = null)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // by what the file calls each
        foreach (string field in FactsSpec.KeysFields)
        {
            fields.TryAdd(spec?.KeysColumn(field) ?? field, field);
        }

        IReadOnlyList<string> columns = header.Count > 0 ? header : [.. fields.Keys];
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', columns.Select(CsvTable.Quote)));
        foreach (Row row in rows)
        {
            sb.AppendLine(string.Join(',', columns.Select(column => CsvTable.Quote(fields.GetValueOrDefault(column.Trim()) switch
            {
                "site" => here,
                "code" => row.Code,
                "product" => row.Product,
                "note" => Note(row, here, there),
                _ => string.Empty,
            }))));
        }

        return sb.ToString();
    }

    /// <summary>What a kept row says of where it came from: a person reading the keys file later sees what was compared.</summary>
    public static string Note(Row row, string here, string there) =>
        $"{there}'s product for this code; \"{row.NameHere}\" at {here}" + (row.NameThere.Length > 0 ? $", \"{row.NameThere}\" at {there}" : string.Empty);
}
