using System.Globalization;
using System.Text.Json;
using Gumption.Configuration;

namespace Gumption.Data;

/// <summary>
/// A station's offline copies of its facts, in one folder: each copy an immutable file
/// named by the hash of its content, and <c>current.json</c> saying which is current and
/// when it was last confirmed current.
/// </summary>
public sealed class FactsCopyStore(string folder)
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    public string Folder => folder;

    private string StatePath => Path.Combine(folder, "current.json");

    /// <summary>Which copy is current.</summary>
    /// <param name="Copy">The copy's file name in the folder.</param>
    /// <param name="Sha256">The SHA-256 of that file, checked when it is read back.</param>
    /// <param name="FirstRead">When this content was first read from the source.</param>
    /// <param name="Confirmed">When the source was last read and found to hold this content: what the copy's age is measured from.</param>
    /// <param name="Source">What was read.</param>
    public sealed record State(string Copy, string Sha256, DateTimeOffset FirstRead, DateTimeOffset Confirmed, string Source);

    /// <summary>Keep <paramref name="copy"/>, read from its source at <paramref name="now"/>, as the current copy.</summary>
    public void Save(FactsCopy copy, DateTimeOffset now)
    {
        Directory.CreateDirectory(folder);
        byte[] json = copy.ToJson();
        string hash = FactsCopy.Hash(json);
        string name = $"facts-{hash[..16]}.json";
        string path = Path.Combine(folder, name);
        if (!File.Exists(path))
        {
            WriteReplacing(path, json);
        }

        State? previous = TryReadState();
        DateTimeOffset firstRead = previous is not null && string.Equals(previous.Sha256, hash, StringComparison.Ordinal)
            ? previous.FirstRead
            : now;
        WriteReplacing(StatePath, JsonSerializer.SerializeToUtf8Bytes(new State(name, hash, firstRead, now, copy.Source), Json));
    }

    /// <summary>The current copy, checked against its hash. Throws, saying why, when there is none to use.</summary>
    public (FactsCopy Copy, State State) LoadCurrent()
    {
        State state = TryReadState() ?? throw new InvalidDataException($"there is no offline copy in {folder}");
        string path = Path.Combine(folder, state.Copy);
        byte[] json = File.ReadAllBytes(path);
        if (!string.Equals(FactsCopy.Hash(json), state.Sha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"the offline copy {path} does not match its recorded hash");
        }

        return (FactsCopy.FromJson(json), state);
    }

    private State? TryReadState()
    {
        if (!File.Exists(StatePath))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<State>(File.ReadAllBytes(StatePath), Json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    // Written beside the target and moved over it, so a reader never sees half a file.
    private static void WriteReplacing(string path, byte[] bytes)
    {
        string temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
    }
}

/// <summary>
/// A facts source with an offline copy: every read is kept, and when the source cannot be
/// read, the station prints from the copy and says how old it is.
/// </summary>
/// <remarks>
/// <para>
/// The copy's age is measured from the last time the source was read, not from when its
/// content first appeared: facts that have not changed are old but current. Past
/// <see cref="OfflineSpec.RefuseAfterDays"/>, every label is held.
/// </para>
/// <para>
/// A read that is not a whole table (<see cref="FactsCopy.Faults"/>) does not replace a
/// copy that is: a table caught half-written, or saved half-edited, would otherwise reach
/// the counter. The station prints from the whole copy and says why, and the copy ages,
/// since the source no longer confirms it, until the table is whole again or the limit
/// holds every label. With no whole copy to fall back on, the newest read is taken, faults
/// and all, as it would be with no copy at all.
/// </para>
/// </remarks>
public sealed class OfflineFactsSource(IFactsSource source, FactsCopyStore store, OfflineSpec policy, TimeProvider clock) : IFactsSource
{
    public FactsLoad Load()
    {
        FactsLoad read;
        try
        {
            read = source.Load();
        }
        catch (Exception ex) when (IsUnreachable(ex))
        {
            return FromCopy(ex);
        }

        if (read.Copy.Faults is { Count: > 0 } faults && WholeCopy() is { } whole)
        {
            return Load(whole.Copy, whole.State, $"{read.Copy.Source} was read but not taken, since it is not a whole table", faults) with { NotTaken = faults };
        }

        try
        {
            store.Save(read.Copy, clock.GetUtcNow());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return read with
            {
                Problems = [.. read.Problems, $"facts: the offline copy could not be saved in {store.Folder} ({ex.Message}); this station has no copy of this read"],
            };
        }

        return read;
    }

    private FactsLoad FromCopy(Exception unreachable)
    {
        FactsCopy copy;
        FactsCopyStore.State state;
        try
        {
            (copy, state) = store.LoadCurrent();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            throw new IOException($"{unreachable.Message}; and no offline copy could be used: {ex.Message}", unreachable);
        }

        return Load(copy, state, $"{copy.Source} could not be read ({unreachable.Message})", []);
    }

    /// <summary>The current copy when it is known to be whole; null when there is none, it cannot be used, or it is not.</summary>
    private (FactsCopy Copy, FactsCopyStore.State State)? WholeCopy()
    {
        try
        {
            (FactsCopy copy, FactsCopyStore.State state) = store.LoadCurrent();
            return copy.Faults is { Count: 0 } ? (copy, state) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            return null; // nothing to fall back on: the read is all there is
        }
    }

    /// <summary>The facts from the copy, saying first why, then anything else to know about it, then its own problems.</summary>
    private FactsLoad Load(FactsCopy copy, FactsCopyStore.State state, string why, IReadOnlyList<string> details)
    {
        TimeSpan age = clock.GetUtcNow() - state.Confirmed;
        var problems = new List<string>
        {
            $"facts: {why}; printing from this station's copy, last confirmed current {Age(age)} ago",
        };
        problems.AddRange(details);

        if (age < TimeSpan.Zero)
        {
            problems.Add("facts: this computer's clock is earlier than when the copy was last confirmed; check the clock, which also sets the pack date");
        }
        else if (policy.WarnAfterHours is { } warn && age > TimeSpan.FromHours(warn))
        {
            problems.Add(string.Create(CultureInfo.InvariantCulture, $"facts: the copy is older than this setup's {warn} h warning"));
        }

        return new FactsLoad(copy, [.. problems, .. copy.Problems], Hold(policy, age), state.Confirmed);
    }

    /// <summary>Why every label is held when the copy was confirmed <paramref name="age"/> ago, or null while that is within the site's limit.</summary>
    public static string? Hold(OfflineSpec policy, TimeSpan age) =>
        policy.RefuseAfterDays is { } refuse && age > TimeSpan.FromDays(refuse)
            ? string.Create(CultureInfo.InvariantCulture, $"the facts copy was last confirmed current {Age(age)} ago, more than the {refuse} days this setup allows; reconnect the facts source before printing")
            : null;

    /// <summary>Failures that mean "cannot reach it", as opposed to a fault in the program.</summary>
    private static bool IsUnreachable(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or System.Net.Http.HttpRequestException or TimeoutException or TaskCanceledException;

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
}
