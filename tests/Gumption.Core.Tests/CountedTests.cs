using System.Text.RegularExpressions;
using Xunit;

namespace Gumption.Tests;

/// <summary>A count is written with its noun agreeing with it, never as "noun(s)".</summary>
public sealed class CountedTests
{
    [Theory]
    [InlineData(1, "1 printer")]
    [InlineData(0, "0 printers")]
    [InlineData(3, "3 printers")]
    public void TheNounAgreesWithTheCount(int count, string expected) =>
        Assert.Equal(expected, Counted.Of(count, "printer"));

    [Fact]
    public void AnIrregularPluralIsGiven()
    {
        Assert.Equal("1 copy", Counted.Of(1, "copy", "copies"));
        Assert.Equal("2 copies", Counted.Of(2, "copy", "copies"));
    }

    /// <summary>
    /// No text Gumption shows writes a count as "printer(s)", which a screen reader reads
    /// out as "printer s": each uses <see cref="Counted.Of"/> instead.
    /// </summary>
    [Fact]
    public void NoTextShownWritesANounAsNounS()
    {
        // A string literal, with any interpolated {code} in it taken out first, so that a
        // call such as {SpeedLetter(s)} is not taken for text.
        var literal = new Regex("\"(?:[^\"\\\\\n]|\\\\.)*\"");
        var hole = new Regex("\\{[^{}]*\\}");
        var bracketed = new Regex("[A-Za-z]\\(s\\)");
        string[] found = Directory.EnumerateFiles(Path.Combine(Repo.Root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".xaml", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => File.ReadLines(f).Select((line, i) => (f, line, i)))
            .Where(x => !x.line.TrimStart().StartsWith("//", StringComparison.Ordinal))
            .Where(x => literal.Matches(x.line).Any(m => bracketed.IsMatch(hole.Replace(m.Value, string.Empty))))
            .Select(x => $"{Path.GetRelativePath(Repo.Root, x.f)}:{x.i + 1}: {x.line.Trim()}")
            .ToArray();
        Assert.Empty(found);
    }
}
