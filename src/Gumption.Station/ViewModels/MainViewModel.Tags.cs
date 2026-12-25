using System.Globalization;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Printing;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>A product whose tag shows another price than the list has now (D29).</summary>
public sealed record TagRow(ProductRow Product, TagPrinted Tag)
{
    public string Name => Product.Name;

    public string Prices => $"{Text(Tag.Price)} is now {Text(ShelfTag.Price(Product.Product))}";

    public string When => $"{(Tag.Quantity > 0 ? "Printed" : "Counted")} {Tag.Time.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}";

    /// <summary>What a screen reader, or UI automation, calls the row.</summary>
    public override string ToString() => $"{Name}. {Prices}. {When}";

    private static string Text(string price) => ProductRow.Money(price) is { Length: > 0 } money ? money : price;
}

/// <summary>What the print log says of a design's tags: those with an old price, and the products it has none for.</summary>
public sealed record TagCheck(IReadOnlyList<TagRow> Changed, IReadOnlyList<Product> Unknown);

/// <summary>How current the product list is that prices are compared from.</summary>
/// <param name="Current">Whether it was read just now, from its source.</param>
/// <param name="Text">What to say of it.</param>
public sealed record ListRead(bool Current, string Text);

/// <summary>
/// Shelf tags to print again because a price changed (D29). The price on a tag is the one the
/// print log has for the last of that design printed here; what differs goes into a run.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>Whether the station can print: configured, and no labels held.</summary>
    public bool IsReady => _session.Ready;

    /// <summary>The designs that are shelf tags.</summary>
    public IReadOnlyList<TemplateSpec> TagDesigns => _session.Ready ? [.. _session.Config!.Templates.Where(ShelfTag.Is)] : [];

    /// <summary>
    /// Reads the product list again now, and says how current its prices are. The station reads
    /// it every few minutes anyway, but a price changed at the register a moment ago is just
    /// what someone opening Changed prices has come for.
    /// </summary>
    public async Task<ListRead> ReadListAsync()
    {
        // A check under way may have read the list before the change was made: wait, then read.
        while (!_sourcesChecked.IsCompleted)
        {
            await _sourcesChecked;
        }

        DateTimeOffset asked = _session.Clock.GetUtcNow();
        bool printing = IsBusy;
        await CheckSourcesAsync();
        if (!_session.Ready || _session.ItemsConfirmed is not { } confirmed)
        {
            return new ListRead(false, "The station is not ready to print. Close this to see why.");
        }

        if (!_session.ItemsFromCopy && confirmed >= asked)
        {
            return new ListRead(true, "Prices are as the product list has them now." + (ListWritten() is { } written ? $" Its file was written {Moment(written)}." : string.Empty));
        }

        return new ListRead(false, (printing ? "Labels are printing, so the product list was not read again." : "The product list cannot be read now.")
            + $" These are its prices from {Moment(confirmed)}: one changed since is not listed.");
    }

    /// <summary>
    /// When the list's file was written: a register's export is only as new as that, however
    /// lately it was read. Null for a database, and for a list that came with a shared site,
    /// whose copy here was written when the site was installed.
    /// </summary>
    private DateTimeOffset? ListWritten()
    {
        ProductSourceSpec list = _session.Station!.Products;
        if (list.Kind == ProductSourceKind.Odbc)
        {
            return null;
        }

        string path = Path.GetFullPath(_session.Config!.ResolvePath(list.Path));
        string site = Path.GetFullPath(Path.GetDirectoryName(_session.ConfigPath)!) + Path.DirectorySeparatorChar;
        if (_session.Following is not null && path.StartsWith(site, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            return File.Exists(path) ? new DateTimeOffset(File.GetLastWriteTimeUtc(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string Moment(DateTimeOffset at)
    {
        DateTime local = TimeZoneInfo.ConvertTime(at, _session.Clock.LocalTimeZone).DateTime;
        return local.ToString(DateOnly.FromDateTime(local) == Today ? "'today at' h:mm tt" : "ddd, MMM d, yyyy 'at' h:mm tt", CultureInfo.InvariantCulture);
    }

    /// <summary>Compares each product's price with its last tag's, in the list's order. Read away from the screen: a log grows for years.</summary>
    public async Task<TagCheck> CheckTagsAsync(TemplateSpec design)
    {
        if (!_session.Ready || _session.Log is not { } log)
        {
            return new TagCheck([], []);
        }

        string station = _session.Station!.Id;
        IReadOnlyDictionary<string, TagPrinted> tags = await Task.Run(() => log.LastTags(station, design.Id));
        ProductRow[] priced = [.. _all.Where(r => ShelfTag.Price(r.Product).Length > 0)];
        return new TagCheck(
            [.. priced.Where(r => tags.TryGetValue(r.Code, out TagPrinted? tag) && tag.Price != ShelfTag.Price(r.Product)).Select(r => new TagRow(r, tags[r.Code]))],
            [.. priced.Where(r => !tags.ContainsKey(r.Code)).Select(r => r.Product)]);
    }

    /// <summary>Puts tags in the run, beginning one if there is none; as many of each as printed last. One already in the run is left as it is.</summary>
    public void AddTagsToRun(TemplateSpec design, IEnumerable<TagRow> tags)
    {
        if (!_session.Ready || IsBusy)
        {
            return;
        }

        StartRun();
        int added = 0;
        foreach (TagRow tag in tags.Where(t => !Run.Any(l => l.Code == t.Product.Code && l.Design == design.Id)))
        {
            Insert(new RunLine(tag.Product.Code, tag.Name, design.Id, design.Stock.Name ?? design.Stock.Id, Today, showDay: false, new Dictionary<string, string>())
            {
                Quantity = Math.Clamp(tag.Tag.Quantity, 1, MaxQuantity),
            });
            added++;
        }

        ShowRun();
        StatusMessage = $"Added to the run: {Counted.Of(added, "tag")} with a changed price";
    }

    /// <summary>Takes staff's word that these products' tags are up and show today's price, so that the next change is noticed.</summary>
    public void CountTagsOnShelf(TemplateSpec design, IReadOnlyList<Product> products)
    {
        if (_session.Ready && _session.Log is { } log)
        {
            log.CountOnShelf(_session.Station!, design, products);
            _logger.LogInformation("Counted {Count} tags of {Design} as on the shelf at today's price", products.Count, design.Id);
        }
    }
}
