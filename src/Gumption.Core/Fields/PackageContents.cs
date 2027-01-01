using System.Globalization;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>
/// Whether the package a product list has is the one Larder's panel is for (D85): its weight, as
/// weights, and its count. The servings a panel gives are of one size of package and no other.
/// </summary>
internal static class PackageContents
{
    /// <summary>What the list has that is not what Larder has, as it is said to staff; null where they agree, or where the list says nothing to compare.</summary>
    public static string? Differs(LarderContents contents, Product product)
    {
        bool weighed = WeighedPackage.Is(product);
        bool weighs = NetQuantity.TryOunces(product, out decimal ounces);
        string count = product.Get(NetQuantity.CountField).Trim();
        switch (contents.Kind)
        {
            case LarderContents.RandomWeight when !weighed && weighs:
                return Weight();
            case LarderContents.FixedWeight or LarderContents.Counted when weighed:
                return "a product weighed as it is packed";
            case LarderContents.Counted when count.Length > 0 && count != contents.Count?.ToString(CultureInfo.InvariantCulture):
                return $"a count of {count}";
            case LarderContents.FixedWeight or LarderContents.Counted when weighs && contents.Measure is { } measure && !measure.IsOunces(ounces):
                return Weight();
            default:
                return null;
        }

        string Weight() => $"{NetQuantity.Number(ounces)} oz";
    }

    /// <summary>Whether the list says nothing of how much a package holds that Larder's contents can be held against.</summary>
    public static bool AreNotCompared(LarderContents contents, Product product)
    {
        bool weighs = NetQuantity.TryOunces(product, out _);
        return contents.Kind switch
        {
            LarderContents.RandomWeight => !WeighedPackage.Is(product) && !weighs,
            LarderContents.Counted => !NetQuantity.HasCount(product) && !(weighs && contents.Measure is not null),
            LarderContents.FixedWeight => !weighs,
            _ => false,
        };
    }
}
