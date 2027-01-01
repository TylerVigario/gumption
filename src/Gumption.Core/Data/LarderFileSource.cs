namespace Gumption.Data;

/// <summary>A station's facts from the file Larder makes for its store (D84).</summary>
/// <param name="store">The store this station is at, as the file's <c>site.id</c> has it.</param>
public sealed class LarderFileSource(string path, string? store) : IFactsSource
{
    public string Source => path;

    public FactsLoad Load() => FactsLoad.Read(Read());

    /// <summary>The file as it is now, whichever store it is for. Throws <see cref="InvalidDataException"/> for one that is not whole.</summary>
    public static LarderFile Open(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        byte[] json = new byte[stream.Length];
        stream.ReadExactly(json);
        return LarderFile.Read(json);
    }

    private FactsCopy Read()
    {
        try
        {
            LarderFile file = Open(path);
            return WrongStore(file, store) is { } wrong
                ? FactsCopy.OfLarder(path, null, [$"{path}: {wrong}"])
                : FactsCopy.OfLarder(path, file, []);
        }
        catch (InvalidDataException ex)
        {
            return FactsCopy.OfLarder(path, null, [$"{path}: {ex.Message}"]);
        }
    }

    /// <summary>Why a file is not for the station's store: the same number can be another product at each. Null where it is.</summary>
    public static string? WrongStore(LarderFile file, string? store) =>
        string.Equals(file.Site.Id, store?.Trim(), StringComparison.Ordinal)
            ? null
            : $"it is for {file.Site.Name} ({file.Site.Id}), and this station is set to {(string.IsNullOrWhiteSpace(store) ? "no store" : store.Trim())}";
}

/// <summary>What Larder's file says of one item number of a station's list.</summary>
/// <param name="File">The file; null where no whole one could be read.</param>
public sealed record LarderItem(LarderFile? File, string Code)
{
    /// <summary>The one recipe to take, whatever the day and whatever anybody is asked; null for the day's own. For checking each of several.</summary>
    public int? Recipe { get; init; }

    /// <summary>Whether the file lists it, as a food or as none.</summary>
    public bool IsListed => File?.Entries(Code).Count > 0;

    /// <summary>What the item is on a day: the last entry that had begun. Null before the first, and for one not listed.</summary>
    public LarderEntry? On(DateOnly day) => File?.Entries(Code).LastOrDefault(e => e.From is null || e.From <= day);

    /// <summary>Why no food is found for the item whatever the day; null where one is.</summary>
    public string? NoProduct =>
        File is null ? "no whole file from Larder could be read"
        : File.Entries(Code) is not { Count: > 0 } entries ? "Larder's file does not list it"
        : entries.All(e => e.Product is null) ? "Larder's file has it as no food"
        : null;
}
