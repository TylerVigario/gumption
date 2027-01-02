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

    /// <summary>When what it holds was so, where the source says, as Larder's file does (D86); null where the day it was read is all there is to go by.</summary>
    DateTimeOffset? MadeAt { get; }

    /// <summary>The copy as stored: JSON, UTF-8. Its SHA-256 names the copy.</summary>
    byte[] ToJson();

    /// <summary>What tells whether two copies would print the same: their hash, without when they were made.</summary>
    string ContentHash();

    /// <summary>A stored copy, read back. Throws <see cref="InvalidDataException"/> when it is in a format this version does not read.</summary>
    static abstract TSelf FromJson(byte[] json);
}

/// <summary>Which copy in a <see cref="CopyStore{T}"/> is current.</summary>
/// <param name="Copy">The copy's file name in the folder.</param>
/// <param name="Sha256">The SHA-256 of that file, checked when it is read back.</param>
/// <param name="FirstRead">When this content was first read from the source.</param>
/// <param name="Confirmed">When the source was last read and found to hold this content: what the copy's age is measured from, unless it says when it was so (<see cref="IKeptCopy{TSelf}.MadeAt"/>).</param>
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
    public CopyState Save(T copy, DateTimeOffset now)
    {
        lock (Gate)
        {
            return Keep(copy, now);
        }
    }

    private CopyState Keep(T copy, DateTimeOffset now)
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
        var state = new CopyState(name, hash, same ? previous!.FirstRead : now, now, copy.Source);
        WriteReplacing(StatePath, JsonSerializer.SerializeToUtf8Bytes(state, Json));
        if (!same)
        {
            Prune(name, previous?.Copy);
        }

        return state;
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

    /// <summary>How far ahead of this computer's clock another's may be before one of the two is called wrong: what Windows allows between the computers of a domain.</summary>
    internal static readonly TimeSpan ClockSlack = TimeSpan.FromMinutes(5);

    /// <summary>Whether what is this old is past the site's limit, so that no label prints from it.</summary>
    internal static bool IsHeld(OfflineSpec policy, TimeSpan age) => policy.RefuseAfterDays is { } refuse && age > TimeSpan.FromDays(refuse);

    /// <summary>Why every label is held when what it prints from is <paramref name="age"/> old, or null while that is within the site's limit.</summary>
    internal static string? Hold(CopyNames names, OfflineSpec policy, TimeSpan age) =>
        IsHeld(policy, age) ? string.Create(CultureInfo.InvariantCulture, $"{names.TooOld(Age(age), $"more than the {Days(policy.RefuseAfterDays!.Value)} this setup allows")}") : null;

    /// <summary>What a station says at the counter of what it prints from, once that is older than the site's warning or its limit; null before then.</summary>
    internal static string? Old(CopyNames names, OfflineSpec policy, TimeSpan age)
    {
        bool held = IsHeld(policy, age);
        if (!held && !(policy.WarnAfterHours is { } warn && age > TimeSpan.FromHours(warn)))
        {
            return null;
        }

        string then = held ? $" No label prints until {names.Until}."
            : policy.RefuseAfterDays is { } refuse ? $" Labels are held after {Days(refuse)}."
            : string.Empty;
        return $"{names.Old(Age(age))}{then}";
    }

    private static string Days(double days) => string.Create(CultureInfo.InvariantCulture, $"{days:0.##} {(days == 1 ? "day" : "days")}");
}

/// <summary>How a station names what it prints from, in what it says about it.</summary>
/// <param name="Prefix">What each line about it begins with: <c>facts</c>.</param>
/// <param name="Whole">What a whole read is: a <c>table</c>.</param>
/// <param name="TooOld">Why no label prints from it, given its age and the limit, as staff read it beside a product.</param>
/// <param name="Old">That it is old and what that may mean, given its age, as the counter says it.</param>
/// <param name="Until">What lets labels print again once it is too old.</param>
internal sealed record CopyNames(string Prefix, string Whole, Func<string, string, string> TooOld, Func<string, string> Old, string Until);

/// <summary>What a station prints from: what it read, or its copy, and what to say about that.</summary>
/// <param name="Copy">The content: the read when it was taken, the copy otherwise.</param>
/// <param name="AsOf">When the content was so: what its age counts from.</param>
/// <param name="Problems">What to say about how it was got, before the content's own problems.</param>
/// <param name="Hold">When set, no label prints, and this says why.</param>
/// <param name="FromCopy">Whether the content is the copy, and not what was read.</param>
/// <param name="NotTaken">When the source was read but not taken, since it is not whole: its faults.</param>
/// <param name="Unread">When the source could not be read: why.</param>
internal sealed record Kept<T>(
    T Copy, DateTimeOffset AsOf, IReadOnlyList<string> Problems, string? Hold = null, bool FromCopy = false, IReadOnlyList<string>? NotTaken = null, Exception? Unread = null)
{
    /// <summary>When the content is the copy: what its age counts from. Null when the read was taken.</summary>
    public DateTimeOffset? CopyConfirmed => FromCopy ? AsOf : null;
}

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
/// A source that says when its content was so, as Larder's file does, is as old as that,
/// however often it is read: a file nobody makes any more would otherwise be confirmed for
/// ever by reading it (D86). One dated ahead is as old as its first read here.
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

        DateTimeOffset now = clock.GetUtcNow();
        var state = new CopyState(string.Empty, string.Empty, now, now, content.Source);
        List<string> problems = [];
        try
        {
            state = store.Save(content, now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            problems.Add($"{names.Prefix}: the offline copy could not be saved in {store.Folder} ({ex.Message}); this station has no copy of this read");
        }

        DateTimeOffset asOf = AsOf(content, state);
        return new Kept<T>(content, asOf, problems, OfflineCopies.Hold(names, policy, now - asOf));
    }

    private static DateTimeOffset AsOf(T copy, CopyState state) =>
        copy.MadeAt is not { } made ? state.Confirmed
        : made < state.FirstRead ? made
        : state.FirstRead;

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
        DateTimeOffset asOf = AsOf(copy, state);
        TimeSpan age = clock.GetUtcNow() - asOf;
        string old = copy.MadeAt is null ? $"last confirmed current {OfflineCopies.Age(age)} ago" : $"{OfflineCopies.Age(age)} old";
        var problems = new List<string>
        {
            $"{names.Prefix}: {why}; printing from this station's copy, {old}",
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

        return new Kept<T>(copy, asOf, problems, OfflineCopies.Hold(names, policy, age), FromCopy: true);
    }
}

/// <summary>A facts source with an offline copy (<see cref="OfflineCopy{T}"/>).</summary>
public sealed class OfflineFactsSource(IFactsSource source, FactsCopyStore store, OfflineSpec policy, TimeProvider clock) : IFactsSource
{
    private static readonly CopyNames Table = new("facts", "table",
        (age, limit) => $"the facts copy was last confirmed current {age} ago, {limit}; reconnect the facts source before printing",
        age => $"The product facts were last read {age} ago, and what was corrected since is not on these labels.", "they are read again");

    private static readonly CopyNames OfLarder = new("facts", "file for this station",
        (age, limit) => $"Larder's file is {age} old, {limit}, and what was stopped or corrected since is not known here; this station needs a newer one before printing",
        age => $"Larder's file is {age} old, and what was stopped or corrected since is not known here.", "this station has a newer one");

    private readonly OfflineCopy<FactsCopy> _copy = new(store, policy, clock, Names(source is LarderFileSource), source.Source);

    private static CopyNames Names(bool larder) => larder ? OfLarder : Table;

    public string Source => source.Source;

    public FactsLoad Load()
    {
        FactsLoad? read = null;
        Kept<FactsCopy> kept = _copy.Load(() => (read = NoneOlder(source.Load())).Copy, copy => copy.Faults);
        if (kept.CopyConfirmed is not null)
        {
            return new FactsLoad(kept.Copy, [.. kept.Problems, .. kept.Copy.Problems], kept.Hold, kept.CopyConfirmed, kept.NotTaken, kept.AsOf);
        }

        return read! with { Problems = [.. read!.Problems, .. kept.Problems], Hold = kept.Hold, AsOf = kept.AsOf };
    }

    /// <summary>
    /// The read, at fault where it is a file from Larder made before the one this station has: an
    /// old file put back would let what was stopped since print again. One the station has from a
    /// day still to come was made by a clock that was wrong, and says nothing of which is older.
    /// </summary>
    private FactsLoad NoneOlder(FactsLoad load)
    {
        if (load.Copy.Larder is not { } now || Kept() is not { } kept || now.MadeAt >= kept.MadeAt || kept.MadeAt > clock.GetUtcNow() + OfflineCopies.ClockSlack)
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

    /// <summary>Why every label is held when the facts are <paramref name="age"/> old, or null while that is within the site's limit.</summary>
    /// <param name="larder">Whether they are Larder's file, which is as old as it says, and not as its last read.</param>
    public static string? Hold(OfflineSpec policy, TimeSpan age, bool larder = false) => OfflineCopies.Hold(Names(larder), policy, age);

    /// <summary>What the counter says of facts this old: null until they are older than the site's warning.</summary>
    public static string? Old(OfflineSpec policy, TimeSpan age, bool larder = false) => OfflineCopies.Old(Names(larder), policy, age);

    /// <summary>
    /// What to say of a file from Larder dated later than the clock it was read by; null for any
    /// other. It is taken all the same: which of the two clocks is wrong cannot be told from here.
    /// </summary>
    public static string? Ahead(DateTimeOffset made, DateTimeOffset read) =>
        made <= read + OfflineCopies.ClockSlack ? null : string.Create(CultureInfo.InvariantCulture,
            $"Larder's file is dated {made.LocalDateTime:MMM d, yyyy, h:mm tt}, ahead of this computer's clock when it was read. Check this clock first: it dates the labels.");

    /// <summary>What to say of the age of a file from Larder read now, with no copy of it kept: what a station that reads it would say, or nearly.</summary>
    public static IReadOnlyList<string> Notes(OfflineSpec policy, DateTimeOffset made, DateTimeOffset now) =>
        [.. new[] { Ahead(made, now), Old(policy, now - made, larder: true) }.OfType<string>()];
}

/// <summary>
/// An item source with an offline copy (<see cref="OfflineCopy{T}"/>). Besides what the
/// source reports, a list lacking a column the station is set up to read is not whole
/// (<see cref="ProductLoader.ColumnFaults"/>): a register's export that renamed its price
/// column would otherwise print every label without a price.
/// </summary>
public sealed class OfflineItemSource(IItemSource source, ProductSourceSpec spec, ItemsCopyStore store, TimeProvider clock)
{
    private static readonly CopyNames Names = new("items", "list",
        (age, limit) => $"the copy of the item list was last confirmed current {age} ago, {limit}; reconnect the item list before printing",
        age => $"The product list was last read {age} ago, and a price or a name changed since is not on these labels.", "it is read again");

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

    /// <summary>What the counter says of items this old: null until they are older than the site's warning.</summary>
    public static string? Old(OfflineSpec policy, TimeSpan age) => OfflineCopies.Old(Names, policy, age);
}
