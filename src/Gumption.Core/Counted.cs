using System.Globalization;

namespace Gumption;

/// <summary>
/// A count with its noun agreeing with it: "1 printer", "3 printers". Written so rather
/// than "3 printer(s)", which a screen reader reads out as "printer s" and a person has to
/// read past. The nouns Gumption counts take an s; one that does not passes its plural.
/// </summary>
public static class Counted
{
    public static string Of(int count, string one, string? many = null) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? one : many ?? one + "s")}");
}
