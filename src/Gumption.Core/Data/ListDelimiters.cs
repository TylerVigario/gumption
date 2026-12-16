namespace Gumption.Data;

/// <summary>A character that separates a list file's values, as its source's <c>delimiter</c> names it.</summary>
/// <param name="Name">What a station's file calls it.</param>
/// <param name="Character">The character.</param>
/// <param name="Plural">What it is called in a sentence: "separated by tabs".</param>
/// <param name="Label">What a screen calls it.</param>
public sealed record ListDelimiter(string Name, char Character, string Plural, string Label)
{
    /// <summary>The label, which is also what UI Automation, and so a screen reader, names the choice.</summary>
    public override string ToString() => Label;
}

/// <summary>
/// The separators a list file's values may have. Every one is named in the station's file:
/// a file is read with the one set, never one guessed from its contents. A file read with
/// the wrong one is told apart by its header, read as one column holding another (<see cref="Other"/>).
/// </summary>
public static class ListDelimiters
{
    /// <summary>The separator a list file has unless its source names another: a CSV's.</summary>
    public const string Default = "comma";

    /// <summary>Every separator a list file may have, the default first.</summary>
    public static IReadOnlyList<ListDelimiter> All { get; } =
    [
        new(Default, ',', "commas", "Commas"),
        new("tab", '\t', "tabs", "Tabs"),
        new("semicolon", ';', "semicolons", "Semicolons"),
        new("pipe", '|', "pipes", "Pipes ( | )"),
    ];

    /// <summary>The separator named <paramref name="name"/>, ignoring case and spaces around it, or null when Gumption has none of that name.</summary>
    public static ListDelimiter? Find(string? name) =>
        All.FirstOrDefault(d => string.Equals(d.Name, name?.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>The names, as a message lists them: "comma", "tab", "semicolon" or "pipe".</summary>
    public static string Names =>
        string.Join(", ", All.SkipLast(1).Select(d => $"\"{d.Name}\"")) + $" or \"{All[^1].Name}\"";

    /// <summary>
    /// The separator other than <paramref name="read"/> that <paramref name="text"/> holds
    /// most of, or null if it holds none. For a header read as one column: one that holds
    /// another separator was read with the wrong one.
    /// </summary>
    public static ListDelimiter? Other(ListDelimiter read, string text) =>
        All.Where(d => d != read)
            .Select(d => (Delimiter: d, Count: text.Count(c => c == d.Character)))
            .Where(d => d.Count > 0)
            .OrderByDescending(d => d.Count)
            .Select(d => d.Delimiter)
            .FirstOrDefault();
}
