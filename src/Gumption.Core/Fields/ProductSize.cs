using System.Globalization;
using Gumption.Data;

namespace Gumption.Fields;

/// <summary>
/// How much of a product there is, in a few characters, such as <c>14 oz</c>: what tells two
/// sizes of one product apart wherever one is chosen or named on a screen (D74). It is not
/// what the label says, which is the design's <c>{netQuantity}</c>.
/// </summary>
public static class ProductSize
{
    /// <summary>What a unit is typed as, besides the way it is shown here.</summary>
    private static readonly Dictionary<string, string> AlsoTyped = new(StringComparer.Ordinal) { ["oz"] = "ounces", ["count"] = "ct" };

    /// <summary>The product's count and weight as its list, facts, rules or item values give them; empty when they give neither.</summary>
    public static string Of(Product product)
    {
        var said = new List<string>(2);
        if (int.TryParse(product.Get(NetQuantity.CountField).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count > 0)
        {
            said.Add($"{count.ToString(CultureInfo.InvariantCulture)} count");
        }

        if (WeighedPackage.Is(product))
        {
            said.Add("by weight"); // Each package's own, whatever fixedWeight says.
        }
        else if (NetQuantity.TryOunces(product, out decimal ounces))
        {
            said.Add($"{NetQuantity.Number(ounces)} oz");
        }

        return string.Join(", ", said);
    }

    /// <summary>
    /// A product's name with its size after it; its name alone where that says it already, as
    /// a till's often does: <c>SMOKED ALMONDS 14OZ</c>.
    /// </summary>
    public static string After(string name, string size) =>
        size.Length == 0 || Parts(size).All(p => p.Units.Any(u => Says(name.Replace(" ", string.Empty, StringComparison.Ordinal), p.Amount + u)))
            ? name
            : $"{name}, {size}";

    /// <summary>
    /// Whether <paramref name="word"/> is, or begins, part of <paramref name="size"/>:
    /// <c>14</c>, <c>oz</c> or <c>14oz</c> for 14 oz, and <c>6ct</c> for 6 count.
    /// </summary>
    public static bool Has(string size, string word) =>
        Parts(size).Any(p => p.Units.Append(p.Amount).Concat(p.Units.Select(u => p.Amount + u)).Any(said => said.StartsWith(word, StringComparison.OrdinalIgnoreCase)));

    private static IEnumerable<(string Amount, string[] Units)> Parts(string size)
    {
        foreach (string part in size.Split(", ", StringSplitOptions.RemoveEmptyEntries))
        {
            string[] words = part.Split(' ', 2);
            string unit = words.Length > 1 ? words[1] : string.Empty;
            yield return (words[0], AlsoTyped.TryGetValue(unit, out string? typed) ? [unit, typed] : [unit]);
        }
    }

    /// <summary>4oz is in ALMONDS4OZ, and not in ALMONDS14OZ or ALMONDS1.4OZ.</summary>
    private static bool Says(string name, string size)
    {
        for (int at = 0; (at = name.IndexOf(size, at, StringComparison.OrdinalIgnoreCase)) >= 0; at++)
        {
            if (at == 0 || !(char.IsAsciiDigit(name[at - 1]) || name[at - 1] == '.'))
            {
                return true;
            }
        }

        return false;
    }
}
