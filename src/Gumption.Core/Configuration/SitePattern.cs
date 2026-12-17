using System.Text.RegularExpressions;

namespace Gumption.Configuration;

/// <summary>
/// A regular expression a site writes, such as an <c>include</c> filter: built so that no
/// pattern, whoever published it, can hold a station.
/// </summary>
/// <remarks>
/// <para>
/// A site's patterns arrive with its configuration, which a shared site downloads and every
/// station following it applies. .NET's default engine backtracks, and a pattern such as
/// <c>^(a+)+$</c> takes exponential time on a value that nearly matches: measured on .NET 10,
/// 2.8 s on 26 characters, and more than five minutes on 41. Its match timeout is infinite
/// unless one is set. Microsoft's guidance is that the engine "assumes the pattern is
/// trusted".
/// </para>
/// <para>
/// So a site's pattern is built with <see cref="RegexOptions.NonBacktracking"/>, which
/// matches in time linear in the value (the same pattern: 7 ms; 100,000 characters: 2 ms).
/// It refuses, when the pattern is built, what it cannot run in that time: lookarounds,
/// backreferences, balancing groups, conditionals, atomic groups and <c>\G</c>, and a
/// pattern whose automaton would pass 10,000 nodes, such as <c>(a{0,1000}){1000}</c>. So
/// a pattern the station would refuse is refused when the configuration loads, before it
/// is published, and a shared site's follower never installs it. No length limit is set
/// besides: the node limit bounds what a long pattern costs to build, and 2,000 words
/// in one alternation built in 15 ms.
/// </para>
/// <para>
/// <see cref="MatchTimeout"/> is a second guard, for a value far longer than a list's: a
/// match that passes it fails the read, naming the pattern, rather than holding the station.
/// </para>
/// </remarks>
public static class SitePattern
{
    /// <summary>How long one value may take to match before the read fails.</summary>
    public static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);

    private const RegexOptions Options = RegexOptions.CultureInvariant | RegexOptions.NonBacktracking;

    /// <summary>The pattern as a station runs it. Throws as <see cref="Problem"/> describes.</summary>
    public static Regex Create(string pattern) => new(pattern, Options, MatchTimeout);

    /// <summary>Why the pattern cannot be used, or null when it can.</summary>
    public static string? Problem(string pattern)
    {
        try
        {
            _ = Create(pattern);
            return null;
        }
        catch (NotSupportedException ex)
        {
            return $"\"{pattern}\" cannot be matched in time proportional to the value ({ex.Message}). " +
                "Gumption runs a site's patterns so that none can hold a station; to leave rows out, match what to keep instead";
        }
        catch (ArgumentException ex)
        {
            return $"\"{pattern}\" is not a valid regular expression: {ex.Message}";
        }
    }

    /// <summary>
    /// Whether <paramref name="value"/> matches; a match that passes <see cref="MatchTimeout"/>
    /// fails the read with what it was matching, as an <see cref="InvalidDataException"/>.
    /// </summary>
    public static bool IsMatch(Regex pattern, string value, string what)
    {
        try
        {
            return pattern.IsMatch(value);
        }
        catch (RegexMatchTimeoutException)
        {
            throw new InvalidDataException(
                $"{what}'s pattern \"{pattern}\" took more than {MatchTimeout.TotalSeconds:0} s on a value of {value.Length:N0} characters");
        }
    }
}
