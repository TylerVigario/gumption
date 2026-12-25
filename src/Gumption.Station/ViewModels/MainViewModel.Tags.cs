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

/// <summary>
/// Shelf tags to print again because a price changed (D29). The price on a tag is the one the
/// print log has for the last of that design printed here; what differs goes into a run.
/// </summary>
public sealed partial class MainViewModel
{
    /// <summary>The designs that are shelf tags.</summary>
    public IReadOnlyList<TemplateSpec> TagDesigns => _session.Ready ? [.. _session.Config!.Templates.Where(ShelfTag.Is)] : [];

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
