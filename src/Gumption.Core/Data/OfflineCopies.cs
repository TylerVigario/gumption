using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>
/// What a station keeps an offline copy of: the whole of what a source held, in a form of
/// Gumption's own (<see cref="ItemList"/>, <see cref="FactsCopy"/>).
/// </summary>
public interface IKeptCopy<TSelf>
    where TSelf : class, IKeptCopy<TSelf>
{
    /// <summary>What was read: a file's path, a service's address. A copy is used only for the source it names.</summary>
    string Source { get; }

    /// <summary>The copy as stored: JSON, UTF-8. Its SHA-256 names the copy.</summary>
    byte[] ToJson();

    /// <summary>A stored copy, read back. Throws <see cref="InvalidDataException"/> when it is in a format this version does not read.</summary>
    static abstract TSelf FromJson(byte[] json);
}

/// <summary>Which copy in a <see cref="CopyStore{T}"/> is current.</summary>
/// <param name="Copy">The copy's file name in the folder.</param>
/// <param name="Sha256">The SHA-256 of that file, checked when it is read back.</param>
/// <param name="FirstRead">When this content was first read from the source.</param>
/// <param name="Confirmed">When the source was last read and found to hold this content: what the copy's age is measured from.</param>
/// <param name="Source">What was read.</param>
public sealed record CopyState(string Copy, string Sha256, DateTimeOffset FirstRead, DateTimeOffset Confirmed, string Source);

/// <summary>
/// A station's offline copies of one source, in one folder: each copy a file named by the
/// hash of its content, and <c>current.json</c> saying which is current and when it was
/// last confirmed current.
/// </summary>
/// <remarks>
/// The copy before the current one is kept too, and older ones are deleted when the
/// content changes: nothing reads them, and an item list whose prices change every day
/// would otherwise fill a station's disk.
/// </remarks>
public class CopyStore<T>(string folder, string prefix)
    where T : class, IKeptCopy<T>
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    /// <summary>One read or write of the copies at a time: a load and a check may each finish reading the source while the other does.</summary>
    private static readonly Lock Gate = new();

    public string Folder => folder;

    private string StatePath => Path.Combine(folder, "current.json");

    /// <summary>Keep <paramref name="copy"/>, read from its source at <paramref name="now"/>, as the current copy.</summary>
    public void Save(T copy, DateTimeOffset now)
    {
        lock (Gate)
        {
            Keep(copy, now);
        }
    }

    private void Keep(T copy, DateTimeOffset now)
    {
        Directory.CreateDirectory(folder);
        byte[] json = copy.ToJson();
        string hash = OfflineCopies.Hash(json);
        string name = $"{prefix}-{hash[..16]}.json";
        string path = Path.Combine(folder, name);
        if (!File.Exists(path))
        {
            WriteReplacing(path, json);
        }

        CopyState? previous = TryReadState();
        bool same = previous is not null && string.Equals(previous.Sha256, hash, StringComparison.Ordinal);
        WriteReplacing(StatePath, JsonSerializer.SerializeToUtf8Bytes(new CopyState(name, hash, same ? previous!.FirstRead : now, now, copy.Source), Json));
        if (!same)
        {
            Prune(name, previous?.Copy);
        }
    }

    /// <summary>The current copy, checked against its hash. Throws, saying why, when there is none to use.</summary>
    public (T Copy, CopyState State) LoadCurrent()
    {
        lock (Gate)
        {
            return Current();
        }
    }

    private (T Copy, CopyState State) Current()
    {
        CopyState state = TryReadState() ?? throw new InvalidDataException($"there is no offline copy in {folder}");
        string path = Path.Combine(folder, state.Copy);
        byte[] json = File.ReadAllBytes(path);
        if (!string.Equals(OfflineCopies.Hash(json), state.Sha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"the offline copy {path} does not match its recorded hash");
        }

        return (T.FromJson(json), state);
    }

    private CopyState? TryReadState()
    {
        if (!File.Exists(StatePath))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<CopyState>(File.ReadAllBytes(StatePath), Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Copies other than the current one and the one before it. One that cannot be deleted
    // now is deleted at a later change.
    private void Prune(string current, string? before)
    {
        foreach (string file in Directory.EnumerateFiles(folder, $"{prefix}-*.json"))
        {
            string name = Path.GetFileName(file);
            if (string.Equals(name, current, StringComparison.OrdinalIgnoreCase) || string.Equals(name, before, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    // Written beside the target and moved over it, so a reader never sees half a file.
    private static void WriteReplacing(string path, byte[] bytes) => SafeFile.Write(path, bytes);
}

/// <summary>A station's offline copies of its facts.</summary>
public sealed class FactsCopyStore(string folder) : CopyStore<FactsCopy>(folder, "facts");

/// <summary>A station's offline copies of its item list.</summary>
public sealed class ItemsCopyStore(string folder) : CopyStore<ItemList>(folder, "items");

/// <summary>What the station's offline copies share: how they are named, aged and held.</summary>
public static class OfflineCopies
{
    /// <summary>The SHA-256 of a stored copy, which names it.</summary>
    public static string Hash(byte[] json) => Convert.ToHexStringLower(SHA256.HashData(json));

    /// <summary>An age as a station shows it: minutes, hours, then days.</summary>
    public static string Age(TimeSpan age)
    {
        if (age < TimeSpan.Zero)
        {
            age = TimeSpan.Zero;
        }

        return age.TotalMinutes < 90 ? $"{(int)age.TotalMinutes} min"
            : age.TotalHours < 48 ? $"{(int)age.TotalHours} h"
            : $"{(int)age.TotalDays} days";
    }

    /// <summary>Failures that mean "cannot reach it", as opposed to a fault in the program.</summary>
    internal static bool IsUnreachable(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException or TimeoutException or TaskCanceledException;

    /// <summary>Why every label is held when a copy was confirmed <paramref name="age"/> ago, or null while that is within the site's limit.</summary>
    internal static string? Hold(CopyNames names, OfflineSpec policy, TimeSpan age) =>
        policy.RefuseAfterDays is { } refuse && age > TimeSpan.FromDays(refuse)
            ? string.Create(CultureInfo.InvariantCulture, $"{names.Copy} was last confirmed current {Age(age)} ago, more than the {refuse} days this setup allows; reconnect {names.Source} before printing")
            : null;
}

/// <summary>How a station names one of its copies in what it says about it.</summary>
/// <param name="Prefix">What each line about it begins with: <c>facts</c>.</param>
/// <param name="Copy">The copy, in a sentence: <c>the facts copy</c>.</param>
/// <param name="Source">Its source, in a sentence: <c>the facts source</c>.</param>
/// <param name="Whole">What a whole read is: a <c>table</c>.</param>
internal sealed record CopyNames(string Prefix, string Copy, string Source, string Whole);

/// <summary>What a station prints from: what it read, or its copy, and what to say about that.</summary>
/// <param name="Copy">The content: the read when it was taken, the copy otherwise.</param>
/// <param name="Problems">What to say about how it was got, before the content's own problems.</param>
/// <param name="Hold">When set, no label prints, and this says why.</param>
/// <param name="CopyConfirmed">When the content is the copy: when it was last confirmed current. Null when the read was taken.</param>
/// <param name="NotTaken">When the source was read but not taken, since it is not whole: its faults.</param>
/// <param name="Unread">When the source could not be read: why.</param>
internal sealed record Kept<T>(T Copy, IReadOnlyList<string> Problems, string? Hold = null, DateTimeOffset? CopyConfirmed = null, IReadOnlyList<string>? NotTaken = null, Exception? Unread = null);

/// <summary>
/// A source behind an offline copy: every read is kept, and when the source cannot be
/// read, the station prints from the copy and says how old it is.
/// </summary>
/// <remarks>
/// <para>
/// The copy's age is measured from the last time the source was read, not from when its
/// content first appeared: content that has not changed is old but current. Past
/// <see cref="OfflineSpec.RefuseAfterDays"/>, every label is held.
/// </para>
/// <para>
/// A read that is not whole does not replace a copy that is: a file caught half-written,
/// or saved half-edited, would otherwise reach the counter. The station prints from the
/// whole copy and says why, and the copy ages, since the source no longer confirms it,
/// until the source is whole again or the limit holds every label. With no whole copy to
/// fall back on, the newest read is taken, faults and all, as it would be with no copy.
/// </para>
/// <para>
/// A copy is used only for the source it was read from: one kept before the station was
/// pointed at another file is not that file's content.
/// </para>
/// </remarks>
internal sealed class OfflineCopy<T>(CopyStore<T> store, OfflineSpec policy, TimeProvider clock, CopyNames names, string source)
    where T : class, IKeptCopy<T>
{
    /// <param name="read">Reads the source; throws when it cannot be read at all.</param>
    /// <param name="faults">Why content is not whole; empty when it is, null when that is not known, as of a copy kept before Gumption checked.</param>
    public Kept<T> Load(Func<T> read, Func<T, IReadOnlyList<string>?> faults)
    {
        T content;
        try
        {
            content = read();
        }
        catch (Exception ex) when (OfflineCopies.IsUnreachable(ex))
        {
            return FromCopy(ex);
        }

        if (faults(content) is { Count: > 0 } found && WholeCopy(faults) is { } whole)
        {
            return FromCopy(whole.Copy, whole.State, $"{content.Source} was read but not taken, since it is not a whole {names.Whole}", found) with { NotTaken = found };
        }

        try
        {
            store.Save(content, clock.GetUtcNow());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new Kept<T>(content, [$"{names.Prefix}: the offline copy could not be saved in {store.Folder} ({ex.Message}); this station has no copy of this read"]);
        }

        return new Kept<T>(content, []);
    }

    private Kept<T> FromCopy(Exception unreachable)
    {
        T copy;
        CopyState state;
        try
        {
            (copy, state) = store.LoadCurrent();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            throw new IOException($"{unreachable.Message}; and no offline copy could be used: {ex.Message}", unreachable);
        }

        if (!IsOfSource(copy))
        {
            throw new IOException($"{unreachable.Message}; and this station's offline copy is of {copy.Source}, not of {source}", unreachable);
        }

        return FromCopy(copy, state, $"{copy.Source} could not be read ({unreachable.Message})", []) with { Unread = unreachable };
    }

    /// <summary>The current copy when it is of this source and known to be whole; null when there is none, it cannot be used, or it is not.</summary>
    private (T Copy, CopyState State)? WholeCopy(Func<T, IReadOnlyList<string>?> faults)
    {
        try
        {
            (T copy, CopyState state) = store.LoadCurrent();
            return IsOfSource(copy) && faults(copy) is { Count: 0 } ? (copy, state) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return null; // nothing to fall back on: the read is all there is
        }
    }

    private bool IsOfSource(T copy) => string.Equals(copy.Source, source, StringComparison.OrdinalIgnoreCase);

    /// <summary>The copy, saying first why it is used, then anything else to know about it.</summary>
    private Kept<T> FromCopy(T copy, CopyState state, string why, IReadOnlyList<string> details)
    {
        TimeSpan age = clock.GetUtcNow() - state.Confirmed;
        var problems = new List<string>
        {
            $"{names.Prefix}: {why}; printing from this station's copy, last confirmed current {OfflineCopies.Age(age)} ago",
        };
        problems.AddRange(details);

        if (age < TimeSpan.Zero)
        {
            problems.Add($"{names.Prefix}: this computer's clock is earlier than when the copy was last confirmed; check the clock, which also sets the pack date");
        }
        else if (policy.WarnAfterHours is { } warn && age > TimeSpan.FromHours(warn))
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"{names.Prefix}: the copy is older than this setup's {warn} h warning"));
        }

        return new Kept<T>(copy, problems, OfflineCopies.Hold(names, policy, age), state.Confirmed);
    }
}

/// <summary>A facts source with an offline copy (<see cref="OfflineCopy{T}"/>).</summary>
public sealed class OfflineFactsSource(IFactsSource source, FactsCopyStore store, OfflineSpec policy, TimeProvider clock) : IFactsSource
{
    private static readonly CopyNames Names = new("facts", "the facts copy", "the facts source", "table");

    private readonly OfflineCopy<FactsCopy> _copy = new(
        store, policy, clock, source is LarderFileSource ? Names with { Whole = "file for this station" } : Names, source.Source);

    public string Source => source.Source;

    public FactsLoad Load()
    {
        FactsLoad? read = null;
        Kept<FactsCopy> kept = _copy.Load(() => (read = NoneOlder(source.Load())).Copy, copy => copy.Faults);
        if (kept.CopyConfirmed is not null)
        {
            return new FactsLoad(kept.Copy, [.. kept.Problems, .. kept.Copy.Problems], kept.Hold, kept.CopyConfirmed, kept.NotTaken);
        }

        return kept.Problems.Count == 0 ? read! : read! with { Problems = [.. read!.Problems, .. kept.Problems] };
    }

    /// <summary>
    /// The read, at fault where it is a file from Larder made before the one this station has: an
    /// old file put back would let what was stopped since print again. One the station has from a
    /// day still to come was made by a clock that was wrong, and says nothing of which is older.
    /// </summary>
    private FactsLoad NoneOlder(FactsLoad load)
    {
        if (load.Copy.Larder is not { } now || Kept() is not { } kept || now.MadeAt >= kept.MadeAt || kept.MadeAt > clock.GetUtcNow().AddMinutes(5))
        {
            return load;
        }

        string older = string.Create(CultureInfo.InvariantCulture,
            $"{load.Copy.Source}: it was made {now.MadeAt.LocalDateTime:yyyy-MM-dd HH:mm}, before the one this station has, of {kept.MadeAt.LocalDateTime:yyyy-MM-dd HH:mm}, so what was stopped or put right since would be lost: have Larder make it again");
        return FactsLoad.Read(FactsCopy.OfLarder(load.Copy.Source, now, [older]));

        LarderFile? Kept()
        {
            try
            {
                return store.LoadCurrent().Copy is { Larder: { } file } copy && string.Equals(copy.Source, load.Copy.Source, StringComparison.OrdinalIgnoreCase) ? file : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
            {
                return null;
            }
        }
    }

    /// <summary>Why every label is held when the facts were confirmed <paramref name="age"/> ago, or null while that is within the site's limit.</summary>
    public static string? Hold(OfflineSpec policy, TimeSpan age) => OfflineCopies.Hold(Names, policy, age);
}

/// <summary>
/// An item source with an offline copy (<see cref="OfflineCopy{T}"/>). Besides what the
/// source reports, a list lacking a column the station is set up to read is not whole
/// (<see cref="ProductLoader.ColumnFaults"/>): a register's export that renamed its price
/// column would otherwise print every label without a price.
/// </summary>
public sealed class OfflineItemSource(IItemSource source, ProductSourceSpec spec, ItemsCopyStore store, TimeProvider clock)
{
    private static readonly CopyNames Names = new("items", "the copy of the item list", "the item list", "list");

    private readonly OfflineCopy<ItemList> _copy = new(store, spec.Offline, clock, Names, source.Source);

    public ItemsLoad Load()
    {
        Kept<ItemList> kept = _copy.Load(source.Load, list => [.. list.Faults, .. ProductLoader.ColumnFaults(list, spec)]);
        return kept.CopyConfirmed is not null
            ? new ItemsLoad(kept.Copy, [.. kept.Problems, .. kept.Copy.Problems], kept.Hold, kept.CopyConfirmed, kept.NotTaken, (kept.Unread as DatabaseSignInException)?.Problem)
            : new ItemsLoad(kept.Copy, [.. kept.Copy.Problems, .. kept.Problems]);
    }

    /// <summary>Why every label is held when the items were confirmed <paramref name="age"/> ago, or null while that is within the site's limit.</summary>
    public static string? Hold(OfflineSpec policy, TimeSpan age) => OfflineCopies.Hold(Names, policy, age);
}
