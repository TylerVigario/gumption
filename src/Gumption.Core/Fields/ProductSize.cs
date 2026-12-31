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
    /// A product's name with its detail after it, the size and what else its list shows; its
    /// name alone where that says all of it already, as a till's often does: <c>SMOKED ALMONDS 14OZ</c>.
    /// </summary>
    public static string After(string name, string detail) =>
        detail.Length == 0 || Parts(detail).All(p => Says(name, p)) ? name : $"{name}, {detail}";

    /// <summary>
    /// Whether <paramref name="word"/> is, or begins, a word of <paramref name="detail"/>:
    /// <c>14</c>, <c>oz</c> or <c>14oz</c> for 14 oz, <c>6ct</c> for 6 count, and
    /// <c>red</c> for Dark Red.
    /// </summary>
    public static bool Has(string detail, string word) =>
        Parts(detail).Any(p => p.Split(BetweenWords).Append(p).Concat(RunTogether(p)).Append(AlsoTyped.GetValueOrDefault(Unit(p), p)).Any(said => said.StartsWith(word, StringComparison.OrdinalIgnoreCase)));

    /// <summary>What parts the words of a value, such as Half-Zip (Blue); not a point, which 7.5 oz has.</summary>
    private static readonly char[] BetweenWords = [' ', '-', '/', '('];

    private static string[] Parts(string detail) => detail.Split(", ", StringSplitOptions.RemoveEmptyEntries);

    private static string Unit(string part) => part[(part.LastIndexOf(' ') + 1)..];

    /// <summary>A part with no spaces, as a size is often typed, in each way its unit is: <c>14oz</c> and <c>14ounces</c>.</summary>
    private static IEnumerable<string> RunTogether(string part)
    {
        yield return part.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (AlsoTyped.TryGetValue(Unit(part), out string? typed))
        {
            yield return part[..Math.Max(0, part.LastIndexOf(' '))] + typed;
        }
    }

    /// <summary>
    /// Whether a name says a part of the detail. A size may be run into the word before it,
    /// and 4oz is in ALMONDS4OZ, and not in ALMONDS14OZ or ALMONDS1.4OZ. Anything else is a
    /// word of its own: Red is in RED SHIRT, and not in SHREDDED WHEAT; 4 is not in SHIRT 4XL.
    /// </summary>
    private static bool Says(string name, string part)
    {
        bool size = char.IsAsciiDigit(part[0]) && part.Contains(' ', StringComparison.Ordinal);
        string within = size ? name.Replace(" ", string.Empty, StringComparison.Ordinal) : name;
        return (size ? RunTogether(part) : [part]).Any(said =>
        {
            for (int at = 0; (at = within.IndexOf(said, at, StringComparison.OrdinalIgnoreCase)) >= 0; at++)
            {
                char before = at == 0 ? ' ' : within[at - 1], after = at + said.Length == within.Length ? ' ' : within[at + said.Length];
                if (size ? !(char.IsAsciiDigit(before) || before == '.') : !(char.IsLetterOrDigit(before) || char.IsLetterOrDigit(after)))
                {
                    return true;
                }
            }

            return false;
        });
    }
}
