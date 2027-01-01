using Gumption.Configuration;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>
/// Whether a label may print with no ingredient list (D66). A product whose ingredients are
/// blank may need no list, or nobody may have recorded them, and a blank cannot say which.
/// The label reads the same either way, so an element that prints the ingredients is refused
/// until they are given, or until the product says that it needs no list.
/// </summary>
/// <remarks>
/// It is the element that is refused, not the product: a shelf tag prints no ingredients, and
/// needs none to be right. Whether a product needs a list is the labeler's to say, and
/// nothing here guesses it from a name, a price or a gap.
/// </remarks>
public static class IngredientList
{
    /// <summary>The product field that says a product needs no ingredient list: <c>yes</c> or <c>no</c>.</summary>
    public const string NotNeededField = "noIngredientList";

    /// <summary>Whether the product says that it needs no ingredient list.</summary>
    public static bool IsNotNeeded(Product product) =>
        product.Get(NotNeededField).Trim().Equals("yes", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What refuses an element that prints the ingredients, for a product with none recorded.
    /// Null for one that has them or needs none, for any other element, and for one whose own
    /// condition would leave it off even if the ingredients were there.
    /// </summary>
    public static string? Refusal(ZoneSpec zone, FieldContext context)
    {
        Product product = context.Product;
        if (product.OfLarder is not null // whose file says that none are needed, or why it has none yet
            || !AllergenStatement.Names(zone, AllergenStatement.IngredientsField)
            || AllergenStatement.Prints(zone, AllergenStatement.IngredientsField, product)
            || IsNotNeeded(product)
            || !WouldPrint(zone, context))
        {
            return null;
        }

        string said = product.Get(NotNeededField).Trim();
        return said.Length > 0 && !said.Equals("no", StringComparison.OrdinalIgnoreCase)
            ? $"no ingredients recorded, and {NotNeededField} is \"{said}\": yes or no"
            : $"no ingredients recorded, so the label would read as if the product had none: {product.IngredientsGoIn}. " +
              $"If it needs no ingredient list, give it {NotNeededField} yes in the item values";
    }

    /// <summary>
    /// What refuses <paramref name="template"/> for a product with no ingredients recorded,
    /// without drawing it. Null when nothing does, and when a condition cannot be read, which
    /// is for the label to say.
    /// </summary>
    public static string? Refusal(TemplateSpec template, StationProfile station, Product product)
    {
        var context = new FieldContext(product, station, template, DateTime.Today);
        try
        {
            return template.Zones.Select(zone => Refusal(zone, context)).FirstOrDefault(refusal => refusal is not null);
        }
        catch (FieldFormatException)
        {
            return null;
        }
    }

    /// <summary>Whether the element's condition holds once there are ingredients: one that is there only when they are would hide what it lacks.</summary>
    private static bool WouldPrint(ZoneSpec zone, FieldContext context)
    {
        if (zone.When is null)
        {
            return true;
        }

        var fields = new Dictionary<string, string>(context.Product.Fields, StringComparer.OrdinalIgnoreCase)
        {
            [AllergenStatement.IngredientsField] = "Ingredients.",
            [$"facts.{AllergenStatement.IngredientsField}"] = "Ingredients.",
        };
        return FieldFormatter.IsTruthy(zone.When, context with { Product = Product.FromFields(context.Product.Code, fields) });
    }
}
