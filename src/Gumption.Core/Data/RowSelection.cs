using System.Text.RegularExpressions;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>Whether a station reads a row of its list, and which of its filters left it out if not.</summary>
public enum RowReading
{
    Read,

    /// <summary>It does not match every <c>include</c>.</summary>
    NotIncluded,

    /// <summary>It matches none of <c>includeAny</c>.</summary>
    MatchesNoneOfAny,

    /// <summary>It matches an <c>exclude</c>.</summary>
    Excluded,
}

/// <summary>
/// Which of a list's rows a station reads (D17): those that match every <c>include</c>, at
/// least one <c>includeAny</c> where there are any, and no <c>exclude</c>.
/// </summary>
public sealed class RowSelection
{
    private readonly List<(string Column, Regex Pattern)> _include;
    private readonly List<(string Column, Regex Pattern)> _includeAny;
    private readonly List<(string Column, Regex Pattern)> _exclude;

    /// <summary>
    /// The filters of <paramref name="spec"/>. Throws <see cref="ArgumentException"/> or
    /// <see cref="NotSupportedException"/> for a pattern the configuration's check refuses.
    /// </summary>
    public RowSelection(ProductSourceSpec spec)
    {
        _include = Patterns(spec.Include);
        _includeAny = Patterns(spec.IncludeAny);
        _exclude = Patterns(spec.Exclude);
    }

    public RowReading Of(ItemList items, string[] row)
    {
        if (!_include.All(f => Matches(items, row, f, "include")))
        {
            return RowReading.NotIncluded;
        }

        if (_includeAny.Count > 0 && !_includeAny.Any(f => Matches(items, row, f, "includeAny")))
        {
            return RowReading.MatchesNoneOfAny;
        }

        return _exclude.Any(f => Matches(items, row, f, "exclude")) ? RowReading.Excluded : RowReading.Read;
    }

    private static bool Matches(ItemList items, string[] row, (string Column, Regex Pattern) filter, string kind) =>
        SitePattern.IsMatch(filter.Pattern, items.Get(row, filter.Column), $"the {kind} filter on {filter.Column}");

    private static List<(string Column, Regex Pattern)> Patterns(Dictionary<string, string> filters) =>
        [.. filters.Select(kv => (kv.Key, SitePattern.Create(kv.Value)))];
}
