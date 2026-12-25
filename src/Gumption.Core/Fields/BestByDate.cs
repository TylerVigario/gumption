using System.Globalization;
using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>The date <c>{bestBy}</c> prints: the day packed plus the product's <c>shelfLifeDays</c>.</summary>
public static class BestByDate
{
    /// <summary>
    /// The date, or null for a product with none: no <c>shelfLifeDays</c>, or 0. Anything
    /// else that is not a number of days would leave the date off its label with nothing
    /// said, so it is refused.
    /// </summary>
    public static DateTime? Of(Product product, DateTime packed)
    {
        string days = product.Get("shelfLifeDays").Trim();
        if (days.Length == 0)
        {
            return null;
        }

        if (!double.TryParse(days, NumberStyles.Float, CultureInfo.InvariantCulture, out double d) || !(d >= 0))
        {
            throw new FieldFormatException($"shelfLifeDays is \"{days}\": a number of days, such as 90, or 0 for no date");
        }

        if (d > (DateTime.MaxValue - packed).TotalDays)
        {
            throw new FieldFormatException($"shelfLifeDays {days} runs past the last date a calendar holds");
        }

        return d == 0 ? null : packed.AddDays(d);
    }

    /// <summary>The date a label of <paramref name="template"/> carries; null when the design prints none, or the product has none.</summary>
    public static DateOnly? Printed(TemplateSpec template, Product product, DateTime packed)
    {
        try
        {
            return template.Zones.Any(z => DateLabelWords.PrintsBestBy(z.Text)) && Of(product, packed) is { } bestBy ? DateOnly.FromDateTime(bestBy) : null;
        }
        catch (FieldFormatException)
        {
            return null; // The element is refused, and says why.
        }
    }

    /// <summary>
    /// Why a label dated to an earlier day may not print today: the best-by date it would
    /// carry has passed. Null when it has not, or the design prints none.
    /// </summary>
    public static string? Passed(StationProfile station, TemplateSpec template, Product product, DateTime packed, DateOnly today, IReadOnlyDictionary<string, string>? answers = null)
    {
        try
        {
            var context = new FieldContext(product, station, template, packed) { Answers = answers };
            return Of(product, packed) is { } bestBy && DateOnly.FromDateTime(bestBy) < today
                && template.Zones.FirstOrDefault(z => DateLabelWords.PrintsBestBy(z.Text) && FieldFormatter.IsTruthy(z.When, context)) is { } zone
                ? $"{zone.Id}: packed that day, its best-by date, {bestBy.ToString("MMM d, yyyy", CultureInfo.InvariantCulture)}, has passed"
                : null;
        }
        catch (FieldFormatException)
        {
            return null; // The element is refused, and says why.
        }
    }
}
