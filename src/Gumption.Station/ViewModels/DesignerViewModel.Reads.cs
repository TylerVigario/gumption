using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Configuration;
using Gumption.Data;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>
/// Reading a station's products away from the screen (D46). A list in a database or on
/// another computer's share, and a facts table on a share, are read while the window goes on
/// answering: the preview shows a made-up product and says why until they are here. What is on
/// this computer is read at once, as it always was.
/// </summary>
public sealed partial class DesignerViewModel
{
    private const string ReadingList = "Reading the list...";

    /// <summary>The reads under way, by what each reads (<see cref="ReadKey"/>), so two that want the same wait for one.</summary>
    private readonly Dictionary<string, Task> _reads = new(StringComparer.Ordinal);

    /// <summary>The facts read from another computer, or why they could not be, by <see cref="FactsKey"/>: kept, as the lists are, until Reload.</summary>
    private readonly Dictionary<string, (FactsLoad? Load, Exception? Failed)> _facts = new(StringComparer.Ordinal);

    /// <summary>How many times everything was opened: a read begun before the last is of a site no longer on screen.</summary>
    private int _opened;

    /// <summary>The product that was on screen before its station's list had to be read again, to come back to.</summary>
    private string? _productWanted;

    /// <summary>Why the preview shows a made-up product: the station's own are being read, or could not be. Null when it shows theirs.</summary>
    [ObservableProperty]
    public partial string? ProductsNote { get; set; }

    /// <summary>Whether the station's products are being read, and a made-up one is shown until they are here.</summary>
    private bool IsReadingProducts => SelectedStation is { } s && !_products.ContainsKey(s.Id) && IsReading(AsPrinted(s).Products);

    private void ShowProductsNote() =>
        ProductsNote = IsReadingProducts ? "Reading the station's product list. A made-up product is shown until it is read."
            : SelectedStation is { } s && _productsFailed.TryGetValue(s.Id, out string? why) ? $"A made-up product is shown, since the station's product list could not be read: {why}"
            : null;

    /// <summary>Whether reading these products would wait on another computer: some of them are on one, and have not been read since the last Reload.</summary>
    private bool IsUnread(ProductSourceSpec spec) =>
        Config is { } config && spec.HasList &&
        (ProductSources.ItemsAreElsewhere(config, spec) && !_lists.ContainsKey(ListKey(spec)) ||
         ProductSources.FactsAreElsewhere(config, spec) && !_facts.ContainsKey(FactsKey(spec)));

    private bool IsReading(ProductSourceSpec spec) => _reads.ContainsKey(ReadKey(spec));

    /// <summary>The read under way of the list the product list panel shows, over once the panel shows what came of it; a finished one when there is none.</summary>
    public Task ListBeingRead =>
        SelectedStation is { } s && _reads.TryGetValue(ReadKey(s.Products), out Task? under) ? under : Task.CompletedTask;

    private string ReadKey(ProductSourceSpec spec) => $"{ListKey(spec)}\n{FactsKey(spec)}";

    // The columns too, since a table that lacks one the station reads says so as it is read.
    private static string FactsKey(ProductSourceSpec spec) => System.Text.Json.JsonSerializer.Serialize(new { spec.Facts, spec.Columns });

    /// <summary>The facts to give these products: as read before, when they are on another computer, else from their file now.</summary>
    private IFactsSource? FactsOf(ProductSourceSpec spec) =>
        spec.Facts is not null && _facts.TryGetValue(FactsKey(spec), out (FactsLoad? Load, Exception? Failed) read)
            ? new FactsRead(read.Load, read.Failed)
            : ProductSources.Facts(Config!, spec);

    private sealed class FactsRead(FactsLoad? load, Exception? failed) : IFactsSource
    {
        public string Source => load?.Copy.Source ?? string.Empty;

        public FactsLoad Load() => load ?? throw new IOException(failed!.Message, failed);
    }

    private void ForgetReads()
    {
        _opened++;
        _reads.Clear();
        _lists.Clear();
        _facts.Clear();
        _factsTables.Clear();
        _factsNow = null;
        _factsAside.Clear();
        _tableAside.Clear();
        _keysAside.Clear();
        _factsToFit.Clear();
        _linking.Clear();
        _sheets.Clear();
        _productsFailed.Clear();
        _productWanted = null;
    }

    /// <summary>
    /// Reads what these products need from other computers, once however many ask, and shows
    /// it if their station is still the one on screen. A failure is kept like a list, so one
    /// that does not answer is waited for once, until Reload or Test.
    /// </summary>
    /// <param name="spec">The list and facts to read.</param>
    /// <param name="sheets">Whether a workbook's sheets are read though its list was, as after Test.</param>
    private Task ReadElsewhereAsync(ProductSourceSpec spec, bool sheets = false)
    {
        string key = ReadKey(spec);
        if (_reads.TryGetValue(key, out Task? under))
        {
            return under;
        }

        // Noted before it begins: it takes its own note away when it ends.
        var done = new TaskCompletionSource();
        _reads[key] = done.Task;
        _ = ReadAsync(key, DesignStore.Clone(spec), sheets, done);
        return done.Task;
    }

    private async Task ReadAsync(string key, ProductSourceSpec spec, bool sheets, TaskCompletionSource done)
    {
        LabelConfig config = Config!;
        int opened = _opened;
        bool items = ProductSources.ItemsAreElsewhere(config, spec) && !_lists.ContainsKey(ListKey(spec));
        bool facts = ProductSources.FactsAreElsewhere(config, spec) && !_facts.ContainsKey(FactsKey(spec));
        string? workbook = spec.Kind == ProductSourceKind.Excel && (items || sheets) ? config.ResolvePath(spec.Path) : null;
        try
        {
            Task<(ItemList?, Exception?)> list = Task.Run(() => items ? Try(() => ProductSources.Items(config, spec).Load()) : default);
            Task<(FactsLoad?, Exception?)> table = Task.Run(() => facts ? Try(() => ProductSources.Facts(config, spec)!.Load()) : default);
            Task<string[]> names = Task.Run(() => workbook is null ? [] : SheetsOf(workbook));

            // Never shown before this returns, however soon it is read: who asked may be filling a list it would fill too.
            await Task.WhenAll(list, table, names).ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
            if (opened != _opened)
            {
                return;
            }

            _reads.Remove(key);

            // Test may have read the list meanwhile, with a password typed since: that one is the newer.
            if (items)
            {
                _lists.TryAdd(ListKey(spec), await list);
            }

            if (facts)
            {
                _facts.TryAdd(FactsKey(spec), await table);
            }

            if (workbook is not null)
            {
                _sheets[workbook] = await names;
            }

            ShowRead(key);
        }
        finally
        {
            done.SetResult();
        }
    }

    private static (T? Read, Exception? Failed) Try<T>(Func<T> read)
        where T : class
    {
        try
        {
            return (read(), null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            return (null, ex);
        }
        catch (Exception ex)
        {
            // Away from the screen there is no one else to tell of it: shown as a list not read.
            return (null, new IOException(ex.Message, ex));
        }
    }

    private string[] SheetsOf(string workbook)
    {
        try
        {
            return [.. ExcelWorkbook.Open(workbook).Sheets];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
        {
            _logger.LogDebug(ex, "The sheets of {Workbook} could not be read", workbook); // the list as read says why
            return [];
        }
    }

    /// <summary>
    /// Shows what was just read, where the station on screen reads it. Only what comes of the
    /// list: a name or a line being typed in the station's fields is left as it is.
    /// </summary>
    private void ShowRead(string key)
    {
        if (SelectedStation is not { } s)
        {
            return;
        }

        bool printed = ReadKey(AsPrinted(s).Products) == key;
        if (printed)
        {
            _products.Remove(s.Id);
            ShowProductsKept(s);
        }

        if (printed || ReadKey(s.Products) == key)
        {
            ShowListColumns();
            ShowSheets();
            ShowListRead();
            ShowRulePreview();
        }
    }

    /// <summary>The station's products again, on the same one when it is still there.</summary>
    private void ShowProductsKept(StationProfile s)
    {
        string? keep = _productWanted ?? SelectedProduct?.Code;
        ShowProducts(s);
        SelectedProduct = Products.FirstOrDefault(p => p.Code.Equals(keep, StringComparison.OrdinalIgnoreCase)) ?? Products.FirstOrDefault();
        _productWanted = IsReadingProducts ? keep : null;
    }
}
