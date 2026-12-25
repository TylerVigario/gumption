using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>What a test of a station's item list read, or why it read nothing, and what it says of it.</summary>
/// <param name="List">The list read, or null.</param>
/// <param name="Failed">Why the source could not be read, or null; null too when the settings were refused before reading.</param>
/// <param name="Said">A sentence or two for the screen: how many items, with which columns, and the first thing not right; or "Not read: " and why.</param>
public sealed record ItemListTestResult(ItemList? List, Exception? Failed, string Said);

/// <summary>
/// Reads a station's item list as its settings stand, away from the screen, for a Test
/// button: a database that does not answer holds whoever waits for it until its timeout.
/// The product list panel tests with it, on Stations and in the guided setup.
/// </summary>
public static class ItemListTest
{
    public static async Task<ItemListTestResult> RunAsync(LabelConfig config, ProductSourceSpec spec)
    {
        if (spec.Kind == ProductSourceKind.Odbc && (OdbcChecks.Connection(spec.Odbc?.Connection) ?? OdbcChecks.Query(spec.Odbc?.Query)) is { } wrong)
        {
            return new ItemListTestResult(null, null, $"Not read: {wrong}.");
        }

        IItemSource source;
        try
        {
            source = ProductSources.Items(config, spec);
        }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException)
        {
            return new ItemListTestResult(null, null, $"Not read: {ex.Message}");
        }

        try
        {
            ItemList list = await Task.Run(source.Load);
            return new ItemListTestResult(list, null, Describe(list, spec));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return new ItemListTestResult(null, ex, $"Not read: {ex.Message}");
        }
    }

    /// <summary>What a list read says, in a sentence or two.</summary>
    public static string Describe(ItemList list, ProductSourceSpec spec)
    {
        if (list.Header.Count == 0 && list.Faults.Count > 0)
        {
            return $"Not read: {list.Faults[0]}.";
        }

        string read = $"Read {Counted.Of(list.Rows.Count, "item")}, with the columns {string.Join(", ", list.Header)}.";
        string? wrong = list.Faults.Concat(ProductLoader.ColumnFaults(list, spec)).FirstOrDefault();
        return wrong is null ? read : $"{read} Not a whole list: {wrong}.";
    }
}
