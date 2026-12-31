using System.Globalization;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Typography;
using Gumption.Typography.Rules;

namespace Gumption.Fields;

/// <summary>
/// The least height of a regulated element's letters for one product, and what says so (D79).
/// </summary>
/// <param name="Height">What the letters must reach: the highest of what is said, and 1/16" where nothing is.</param>
/// <param name="IsSaid">Whether anything says a minimum for this product: the element, the product, or its package's front.</param>
/// <param name="Front">The package's front, where it is what sets the height above 1/16".</param>
public sealed record LetterMinimum(Points Height, bool IsSaid, PackageFront? Front)
{
    /// <summary>The minimum for a product, or null and why what the product says of it cannot be read.</summary>
    public static LetterMinimum? For(ZoneSpec zone, TemplateSpec template, Product product, out string? problem)
    {
        Length? own = zone.MinLetterHeight;
        if (zone.MinLetterHeightField is { } field && product.Get(field) is { Length: > 0 } perProduct)
        {
            if (!Length.TryParse(perProduct, out Length fromProduct, out problem))
            {
                problem = $"product field \"{field}\" should hold a letter height: {problem}";
                return null;
            }

            own = fromProduct;
        }

        PackageFront? front = null;
        if (NetQuantity.PrintsNetQuantity(zone, template, product))
        {
            front = template.PackageFront;
            if (product.Get(PackageFront.Field) is { Length: > 0 } ownFront && !PackageFront.TryParse(ownFront, out front, out problem))
            {
                problem = $"product field \"{PackageFront.Field}\": {problem}";
                return null;
            }
        }

        problem = null;
        return Of(own, front);
    }

    /// <summary>The minimum a design gives an element whatever the product.</summary>
    public static LetterMinimum OfDesign(ZoneSpec zone, TemplateSpec template) =>
        Of(zone.MinLetterHeight, NetQuantity.MayPrintNetQuantity(zone, template) ? template.PackageFront : null);

    /// <summary>What the law asks of a net quantity on this front, in inches (21 CFR 101.7(i)).</summary>
    public static double InchesOn(PackageFront front) =>
        RulePack.UsFda.NetQuantity.MinimumHeightInches(front.SquareInches, blownEmbossedOrMolded: false);

    /// <summary>The same as a person reads it off a ruler: <c>3/16</c>.</summary>
    public static string FractionOn(PackageFront front)
    {
        int sixteenths = (int)Math.Round(InchesOn(front) * 16);
        int divisor = sixteenths & -sixteenths;
        return string.Create(CultureInfo.InvariantCulture, $"{sixteenths / divisor}/{16 / divisor}");
    }

    /// <summary>Whether any regulated element of the design may print a net quantity, which is all a package's front sets.</summary>
    public static bool ReadsFront(TemplateSpec template) =>
        template.Zones.Any(z => z is { Type: ZoneType.Text, Regulated: true } && NetQuantity.MayPrintNetQuantity(z, template));

    // A height said beside a front may only raise what the front asks.
    private static LetterMinimum Of(Length? own, PackageFront? front)
    {
        Points height = own?.ToPoints() ?? ComplianceRule.MinimumLetterHeight;
        if (front is null)
        {
            return new LetterMinimum(height, own is not null, null);
        }

        Points onFront = Points.FromInches(InchesOn(front));
        return onFront.Value < height.Value || onFront.Value <= ComplianceRule.MinimumLetterHeight.Value
            ? new LetterMinimum(height, true, null)
            : new LetterMinimum(onFront, true, front);
    }
}
