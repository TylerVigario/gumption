using System.Globalization;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>Tags that stay on a shelf, saying a product's price (D29).</summary>
public static class ShelfTag
{
    /// <summary>
    /// Whether <paramref name="template"/> is a tag: it prints <c>{price}</c>, and neither a day
    /// nor anything staff enter, a weighed package's price included, nor a price in its barcode
    /// (D31). A label with those is a package's own, and is not printed over when the price moves.
    /// </summary>
    public static bool Is(TemplateSpec template) =>
        PrintsPrice(template) && !WeighedPackage.PrintsTotal(template) && !template.Zones.Any(z => BarcodePrice.In(z.Text)) && !template.Zones
            .SelectMany(z => new[] { z.Text, z.When })
            .SelectMany(text => FieldFormatter.Placeholders(text ?? string.Empty))
            .Any(p => p.Name.Equals("packDate", StringComparison.OrdinalIgnoreCase)
                || p.Name.Equals("bestBy", StringComparison.OrdinalIgnoreCase)
                || CounterQuestions.IsAsk(p.Name));

    public static bool PrintsPrice(TemplateSpec template) =>
        template.Zones.Any(z => FieldFormatter.Placeholders(z.Text ?? string.Empty).Any(p => p.Name.Equals("price", StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// A product's price as it is kept and compared: 6.5, whether the list says 6.50 or a
    /// database 6.5000. What is not a number is kept as it is. Empty when there is none.
    /// </summary>
    public static string Price(Product product)
    {
        string price = product.Price.Trim();
        return decimal.TryParse(price, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal p)
            ? p.ToString("0.############", CultureInfo.InvariantCulture)
            : price;
    }
}
