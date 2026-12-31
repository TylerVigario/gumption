using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>
/// What a list shows of each product besides its name, its size, its item number and its
/// price: the station's columns (D75), and those a person adds at one computer (D76).
/// </summary>
public static class ShownFields
{
    /// <summary>Longer than this, a value is a statement or a note, and not what tells two products apart at a glance.</summary>
    public const int LongestShown = 40;

    /// <summary>What a list shows of every product already, or a sum of it.</summary>
    private static readonly HashSet<string> ShownAlready = new(StringComparer.OrdinalIgnoreCase)
    {
        "itemNumber", "name", "price", "fixedWeight", "fixedWeightGrams", "count", "weighed",
    };

    /// <summary>The columns every list of the station shows: those its <see cref="ProductSourceSpec.AlsoShow"/> names, as far as there is room.</summary>
    public static string[] Always(ProductSourceSpec spec) =>
        [.. Named(spec.AlsoShow).Take(ProductSourceSpec.MostAlsoShown)];

    /// <summary>The names in <paramref name="fields"/>, each once: a file written by hand can hold an empty one, or one twice.</summary>
    public static IEnumerable<string> Named(IEnumerable<string?> fields) =>
        fields.Select(f => f?.Trim() ?? string.Empty).Where(f => f.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>What <paramref name="product"/> has in <paramref name="fields"/>, on one line, such as <c>Red, Acme</c>; empty when it has none of them.</summary>
    public static string Of(Product product, IEnumerable<string> fields) =>
        string.Join(", ", fields.Select(f => string.Join(' ', product.Get(f).Split(default(char[]), StringSplitOptions.RemoveEmptyEntries))).Where(v => v.Length > 0));

    /// <summary>
    /// The columns worth showing: any a product has a short value in, but for what each row has
    /// already, by whatever name the list has it. Not the facts table's, which are what labels
    /// state: of 46 columns one shop's list came to, 31 were those, half of them nutrients.
    /// One worth showing can be mapped to a field of the station's own, which is offered.
    /// </summary>
    /// <param name="products">The station's products.</param>
    /// <param name="spec">Which of the list's columns hold what the rows have already.</param>
    /// <param name="columns">The list's columns in its own order, when that is known; other fields the products have come after.</param>
    public static string[] Offered(IReadOnlyCollection<Product> products, ProductSourceSpec spec, IEnumerable<string>? columns = null)
    {
        var already = new HashSet<string>(ShownAlready, StringComparer.OrdinalIgnoreCase);
        already.UnionWith(spec.Columns.Where(c => ShownAlready.Contains(c.Key))
            .SelectMany(c => c.Value.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)));
        bool Worth(string field)
        {
            string[] values = [.. products.Select(p => p.Get(field)).Where(v => v.Length > 0)];
            return values.Length > 0 && values.Count(v => v.Length <= LongestShown) * 2 > values.Length
                && products.Any(p => p.Get(field) is { Length: > 0 } v && v != p.Name && v != p.Code && v != p.Price);
        }

        return [.. (columns ?? []).Concat(products.SelectMany(p => p.Fields.Keys)).Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(f => !already.Contains(f) && !f.StartsWith("facts.", StringComparison.OrdinalIgnoreCase) && Worth(f))];
    }

    /// <summary>A value a product has in <paramref name="field"/>, to say what the column holds; empty when none has.</summary>
    public static string Example(IEnumerable<Product> products, string field)
    {
        string value = products.Select(p => p.Get(field)).FirstOrDefault(v => v.Length > 0) ?? string.Empty;
        return value.Length <= LongestShown ? value : $"{value[..(LongestShown - 3)].TrimEnd()}...";
    }
}
