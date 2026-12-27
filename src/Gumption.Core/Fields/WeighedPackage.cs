using System.Globalization;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Typography.Rules;

namespace Gumption.Fields;

/// <summary>
/// A product weighed as it is packed (D30): its list or item values say <c>weighed</c>
/// <c>yes</c>, and staff type each package's net weight as the scale shows it.
/// </summary>
/// <remarks>
/// Gumption reads no scale. A program connected to one, working out a charge from its
/// weight, is part of the weighing system and needs type approval in some states.
/// </remarks>
public static class WeighedPackage
{
    /// <summary>The product field saying, <c>yes</c> or <c>no</c>, whether each package is weighed. Empty is no.</summary>
    public const string Field = "weighed";

    /// <summary>The product field saying what the price is for: <c>lb</c> or <c>each</c>. Only <see cref="TotalPrice"/> needs it.</summary>
    public const string PricePerField = "pricePer";

    /// <summary>The field that prints a weighed package's price: the price per pound times its weight.</summary>
    public const string TotalPrice = "totalPrice";

    /// <summary>The field that gives a barcode the weight entered, in pounds: <c>(3202){packageWeight}</c>.</summary>
    public const string PackageWeight = "packageWeight";

    /// <summary>What staff are asked, before anything the design asks.</summary>
    public static CounterQuestion Question { get; } = new("Net weight (lb)", Required: true);

    public static bool Is(Product product) => product.Get(Field).Trim().Equals("yes", StringComparison.OrdinalIgnoreCase);

    /// <summary>Why <c>weighed</c> does not say whether the product is, or null.</summary>
    public static string? Unclear(Product product) =>
        product.Get(Field).Trim() is { Length: > 0 } said && !Is(product) && !said.Equals("no", StringComparison.OrdinalIgnoreCase)
            ? $"weighed is \"{said}\": yes or no"
            : null;

    /// <summary>Whether this label waits for a weight: the product is weighed, and an element that prints needs it.</summary>
    public static bool Asks(FieldContext context) =>
        Is(context.Product) && context.Template.Zones.Any(z =>
            Names(NetQuantity.WithWeightFormat(z.Text ?? string.Empty, context.Template, context.Product), NetQuantity.Field, TotalPrice, BarcodePrice.Field, PackageWeight)
            && CounterQuestions.Prints(z, context));

    /// <summary>
    /// Whether <paramref name="typed"/> is a weight as a scale shows it: with its point and
    /// both places, so that 1.53 keyed as 153, or as 15.3, is no weight.
    /// </summary>
    public static bool TryRead(string typed, out decimal pounds)
    {
        typed = typed.Trim();
        int point = typed.IndexOf('.');
        pounds = 0;
        return point is >= 0 and <= 3
            && typed.Length - point - 1 == RulePack.UsFda.NetQuantity.RandomPackageDecimalPlaces.Value
            && decimal.TryParse(typed, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out pounds)
            && pounds > 0;
    }

    /// <summary>
    /// The weight entered, in pounds, or why there is none. Where no one is asked, as in the
    /// preflight, and where a question stands in for its answer, as on the Design screen, it
    /// is 0.00, which no one takes for a real one.
    /// </summary>
    internal static decimal Pounds(IReadOnlyDictionary<string, string>? answers, out string? problem)
    {
        problem = null;
        string typed = answers is null ? Question.Label : answers.GetValueOrDefault(Question.Label, string.Empty).Trim();
        if (typed == Question.Label)
        {
            return 0;
        }

        if (TryRead(typed, out decimal pounds))
        {
            return pounds;
        }

        problem = typed.Length == 0
            ? $"{Question.Label} is not entered"
            : $"{Question.Label}: enter \"{typed}\" as the scale shows it, with two places, such as 1.53 or 8.00. If the scale shows more, leave the rest off";
        return 0;
    }

    /// <summary>
    /// The weight entered, for a barcode. In words it would be a statement of weight that
    /// nothing holds to the rules for one, so there it is refused.
    /// </summary>
    internal static decimal Weight(FieldContext context)
    {
        if (context.AsLabelText)
        {
            throw new FieldFormatException($"{{{PackageWeight}}} is for a barcode; {{{NetQuantity.Field}:upper lb-decimal no-man-wt}} prints a weighed package's weight");
        }

        if (Unclear(context.Product) is { } unclear)
        {
            throw new FieldFormatException(unclear);
        }

        decimal pounds = Pounds(context.Answers, out string? problem);
        return problem is null ? pounds : throw new FieldFormatException(problem);
    }

    /// <summary>
    /// What this package costs; null for a product priced each, whose price is that already.
    /// To the nearest cent, and a half cent to the even one: NIST Handbook 44's G-S.5.5, and
    /// the general rule for rounding in its Appendix A, 10.2(d).
    /// </summary>
    internal static decimal? Total(FieldContext context)
    {
        if (Unclear(context.Product) is { } unclear)
        {
            throw new FieldFormatException(unclear);
        }

        string per = context.Product.Get(PricePerField).Trim();
        if (per.Equals("each", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!per.Equals("lb", StringComparison.OrdinalIgnoreCase))
        {
            throw new FieldFormatException(per.Length == 0
                ? "the design prints what a package costs, and nothing says what this product's price is for: give it pricePer, lb or each"
                : $"pricePer is \"{per}\": lb or each");
        }

        if (!decimal.TryParse(context.Product.Price, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal price) || price is <= 0 or > 1_000_000)
        {
            throw new FieldFormatException($"\"{context.Product.Price}\" is not a price per pound, so nothing says what the package costs");
        }

        decimal pounds = Pounds(context.Answers, out string? problem);
        return problem is null ? decimal.Round(price * pounds, 2, MidpointRounding.ToEven) : throw new FieldFormatException(problem);
    }

    /// <summary>
    /// What one package costs, for its barcode: a weighed one's total, or the price of one
    /// priced each. It is 0 only where a weight is stood in for; a real one is refused, since
    /// a register would charge nothing.
    /// </summary>
    internal static decimal Cost(FieldContext context)
    {
        Product product = context.Product;
        if ((Is(product) || Unclear(product) is not null) && Total(context) is { } total)
        {
            return total > 0 || Pounds(context.Answers, out _) == 0
                ? total
                : throw new FieldFormatException("the package comes to $0.00, which a register would charge");
        }

        if (!Is(product) && product.Get(PricePerField).Trim().Equals("lb", StringComparison.OrdinalIgnoreCase))
        {
            throw new FieldFormatException("the price is for a pound and the product is not weighed as it is packed, so nothing says what the package costs");
        }

        return decimal.TryParse(product.Price, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal price)
            && price is > 0 and <= 1_000_000 && decimal.Round(price, 2) == price
            ? price
            : throw new FieldFormatException($"\"{product.Price}\" is not a price in dollars and cents, so the barcode has none to carry");
    }

    /// <summary>
    /// The preflight's finding for a weighed product on a design without both its prices, or
    /// null. Not for one priced each, for which Gumption works out no price per pound.
    /// </summary>
    public static string? MissingPrices(TemplateSpec template, Product product)
    {
        if (!Is(product) || product.Get(PricePerField).Trim().Equals("each", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string[] missing = [.. new[] { "price", TotalPrice }.Where(field => !template.Zones.Any(z => Names(z.Text, field))).Select(field => $"{{{field}}}")];
        return missing.Length == 0 ? null
            : $"this design prints no {string.Join(" or ", missing)}; a package weighed as it is packed shows its price per pound and total price " +
              "when it is offered at retail (NIST Handbook 130, IV-A6.16, as states adopt it)";
    }

    /// <summary>Whether <paramref name="template"/> prints a weighed package's price.</summary>
    public static bool PrintsTotal(TemplateSpec template) => template.Zones.Any(z => Names(z.Text, TotalPrice));

    private static bool Names(string? text, params string[] fields) =>
        FieldFormatter.Placeholders(text ?? string.Empty).Any(p => fields.Contains(p.Name, StringComparer.OrdinalIgnoreCase));
}
