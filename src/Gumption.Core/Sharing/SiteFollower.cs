using System.Collections.Concurrent;
using System.Text.Json;
using Gumption.Configuration;

namespace Gumption.Sharing;

/// <summary>What a machine following a shared site knows about its copy, kept in <c>shared\state.json</c>.</summary>
public sealed record FollowerState
{
    /// <summary>The location the copy came from. A copy from anywhere else is not used.</summary>
    public required string Location { get; init; }

    /// <summary>The snapshot this machine prints from, or null before the first.</summary>
    public SitePointer? Installed { get; init; }

    /// <summary>When the location was last read and found to name <see cref="Installed"/>: what the copy's age is measured from.</summary>
    public DateTimeOffset? Confirmed { get; init; }

    /// <summary>When the location was last tried.</summary>
    public DateTimeOffset? Checked { get; init; }

    /// <summary>Why the last check did not confirm the copy: the location could not be read, or what it named was refused.</summary>
    public string? Problem { get; init; }

    /// <summary>A snapshot that failed its checks here, not fetched again until another is published or Gumption is started again.</summary>
    public string? Refused { get; init; }

    /// <summary>Why <see cref="Refused"/> was refused: kept apart from <see cref="Problem"/>, which a later check replaces.</summary>
    public string? Refusal { get; init; }
}

public enum FollowOutcome
{
    /// <summary>The copy is the one published.</summary>
    Current,

    /// <summary>A newer snapshot was checked and installed.</summary>
    Installed,

    /// <summary>Nothing has been published at the location yet.</summary>
    NothingPublished,

    /// <summary>The location could not be read; the copy, if any, is kept.</summary>
    Unreachable,

    /// <summary>What the location names failed its checks here; the copy, if any, is kept.</summary>
    Refused,

    /// <summary>
    /// The location names a publish earlier than the one installed here, as a cache that
    /// has not caught up does; the later copy is kept.
    /// </summary>
    Earlier,

    /// <summary>
    /// What the location names could not be installed on this computer for now: a file in
    /// use, a full disk. The copy, if any, is kept, and the next check tries again.
    /// </summary>
    Failed,
}

public sealed record FollowResult(FollowOutcome Outcome, SitePointer? Pointer, string? Problem)
{
    public bool Changed => Outcome == FollowOutcome.Installed;
}

/// <summary>
/// A machine following a shared site (D8): its copy of the latest published snapshot,
/// unpacked under <c>shared\sites\</c> beside its settings, and how it keeps it current.
/// The station prints from the copy, never from the location itself.
/// </summary>
/// <remarks>
/// <para>
/// A new snapshot is installed only when it matches the hash its pointer gives, unpacks
/// cleanly, and its configuration loads without errors on this machine, with this
/// machine's fonts. Otherwise the copy already here is kept and the reason recorded, so a
/// mistake published at one desk leaves every station printing the last good site.
/// </para>
/// <para>
/// The copy in use and the one before it are kept; older ones are removed when a new one
/// is installed. A copy is never written to: what the station writes goes beside its
/// settings (<see cref="LabelConfig.RuntimeDirectory"/>), and designs are edited in the
/// working copy (<see cref="SiteWork"/>).
/// </para>
/// </remarks>
public sealed class SiteFollower
{
    private readonly string _machineFolder;
    private readonly RemoteSpec _read;
    private readonly Func<RemoteSpec, SiteRemote> _open;
    private readonly TimeProvider _clock;
    private readonly ConcurrentDictionary<string, string> _refusedThisRun;

    /// <summary>
    /// The snapshot each machine folder refused since this Gumption started. One refused in
    /// an earlier run is tried once more: what refused it may have been a font installed
    /// since, or a Gumption updated since.
    /// </summary>
    private static readonly ConcurrentDictionary<string, string> RefusedSinceStart = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="machineFolder">The folder of this machine's settings, such as <c>C:\ProgramData\Gumption</c>.</param>
    /// <param name="read">Where the site is read.</param>
    /// <param name="open">How a location is opened; <see cref="SiteRemotes.Open(RemoteSpec)"/> unless a test says otherwise.</param>
    /// <param name="clock">The time.</param>
    /// <param name="refusedThisRun">What was refused since Gumption started; a test gives its own to stand for another start.</param>
    public SiteFollower(string machineFolder, RemoteSpec read, Func<RemoteSpec, SiteRemote>? open = null, TimeProvider? clock = null, ConcurrentDictionary<string, string>? refusedThisRun = null)
    {
        _refusedThisRun = refusedThisRun ?? RefusedSinceStart;
        _machineFolder = Path.GetFullPath(machineFolder);
        _read = read;
        _open = open ?? SiteRemotes.Open;
        _clock = clock ?? TimeProvider.System;
        Location = RemoteLocation.Parse(read).Display;
    }

    /// <summary>The location as shown.</summary>
    public string Location { get; }

    public string MachineFolder => _machineFolder;

    /// <summary><c>shared\</c> beside the machine's settings.</summary>
    public string SharedFolder => Path.Combine(_machineFolder, "shared");

    private string SitesFolder => Path.Combine(SharedFolder, "sites");

    private string StatePath => Path.Combine(SharedFolder, "state.json");

    /// <summary>What is known about the copy. A copy from another location counts as none.</summary>
    public FollowerState State
    {
        get
        {
            FollowerState? state = null;
            try
            {
                state = File.Exists(StatePath) ? JsonSerializer.Deserialize<FollowerState>(File.ReadAllBytes(StatePath), SiteSnapshot.Json) : null;
            }
            catch (JsonException)
            {
                // A damaged state file: start again, as on a new machine.
            }

            return state is not null && string.Equals(state.Location, Location, StringComparison.Ordinal)
                ? state
                : new FollowerState { Location = Location };
        }
    }

    /// <summary>The folder of the copy this machine prints from, or null when it has none.</summary>
    public string? InstalledFolder =>
        State.Installed is { } p && Directory.Exists(FolderOf(p)) && File.Exists(Path.Combine(FolderOf(p), SiteFolder.ConfigFileName))
            ? FolderOf(p)
            : null;

    /// <summary>The copy's configuration file, or null when there is none.</summary>
    public string? InstalledConfig => InstalledFolder is { } f ? Path.Combine(f, SiteFolder.ConfigFileName) : null;

    /// <summary>The designs as they were published before, back from the copy installed here (D44).</summary>
    public SiteHistory History() =>
        new(Path.Combine(SharedFolder, "history"), () => _open(_read), State.Installed?.Snapshot, Location);

    private string FolderOf(SitePointer pointer) => Path.Combine(SitesFolder, pointer.Name);

    /// <summary>
    /// Read the location and install what it names if it is newer and passes its checks.
    /// Never throws for what the location holds or this machine's disk: the outcome says.
    /// </summary>
    public async Task<FollowResult> RefreshAsync(CancellationToken ct = default)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        try
        {
            using SiteRemote remote = _open(_read);
            RemoteObject? found = await remote.ReadAsync(SitePointer.FileName, ct).ConfigureAwait(false);
            if (found is null)
            {
                string nothing = $"nothing has been published to {Location} yet";
                Update(s => s with { Checked = now, Problem = nothing });
                return new FollowResult(FollowOutcome.NothingPublished, null, nothing);
            }

            SitePointer pointer = SitePointer.FromJson(found.Content);
            FollowerState state = State;
            if (state.Installed is { } installed && Same(installed, pointer) && InstalledFolder is not null)
            {
                Update(s => s with { Confirmed = now, Checked = now, Problem = null, Refused = null, Refusal = null });
                return new FollowResult(FollowOutcome.Current, pointer, null);
            }

            if (state.Installed is { } have && IsEarlier(pointer, have))
            {
                string earlier = $"{Location} still names an earlier publish, {pointer.Name}, than the {have.Name} this computer has, which it keeps";
                Update(s => s with { Checked = now, Problem = earlier });
                return new FollowResult(FollowOutcome.Earlier, pointer, earlier);
            }

            if (string.Equals(state.Refused, pointer.Snapshot, StringComparison.Ordinal)
                && _refusedThisRun.TryGetValue(_machineFolder, out string? refused) && string.Equals(refused, pointer.Snapshot, StringComparison.Ordinal))
            {
                Update(s => s with { Checked = now, Problem = s.Refusal ?? s.Problem });
                return new FollowResult(FollowOutcome.Refused, pointer, state.Refusal ?? state.Problem);
            }

            RemoteObject zip = await remote.ReadAsync(pointer.Snapshot, ct).ConfigureAwait(false)
                ?? throw new SiteRemoteException($"{Location}: {SitePointer.FileName} names {pointer.Snapshot}, which is not there");
            return Install(pointer, zip.Content);
        }
        catch (Exception ex) when (SiteRemotes.IsUnreachable(ex))
        {
            Update(s => s with { Checked = now, Problem = ex.Message });
            return new FollowResult(FollowOutcome.Unreachable, null, ex.Message);
        }
    }

    /// <summary>
    /// Install a snapshot this machine already holds the bytes of, as after publishing it
    /// here, if it passes the same checks as one fetched.
    /// </summary>
    public FollowResult Install(SitePointer pointer, byte[] zip)
    {
        DateTimeOffset now = _clock.GetUtcNow();
        using FileStream held = LockLocal();

        // Another check, or another Gumption on this machine, may have installed it while
        // this one waited for the lock: installing it again would delete what it unpacked.
        FollowerState state = State;
        if (state.Installed is { } have && Same(have, pointer) && InstalledFolder is not null)
        {
            Update(s => s with { Confirmed = now, Checked = now, Problem = null, Refused = null, Refusal = null });
            return new FollowResult(FollowOutcome.Current, pointer, null);
        }

        string? previous = state.Installed?.Name;
        if (zip.LongLength != pointer.Size || !string.Equals(SiteSnapshot.Hash(zip), pointer.Sha256, StringComparison.Ordinal))
        {
            return Refuse(pointer, $"{pointer.Name} does not match the hash its pointer gives; it was changed or damaged on the way", now);
        }

        Directory.CreateDirectory(SitesFolder);
        string final = FolderOf(pointer);
        string partial = $"{final}.partial-{Guid.NewGuid():N}";
        try
        {
            SnapshotManifest manifest = SiteSnapshot.Unpack(zip, partial);
            if (!string.Equals(manifest.ContentId, pointer.ContentId, StringComparison.Ordinal))
            {
                throw new InvalidDataException($"{pointer.Name} holds other content than its pointer says");
            }

            LoadResult loaded = ConfigLoader.Load(Path.Combine(partial, SiteFolder.ConfigFileName), _machineFolder);
            if (!loaded.Ok)
            {
                ConfigIssue first = loaded.Issues.First(i => i.Severity == IssueSeverity.Error);
                int count = loaded.Issues.Count(i => i.Severity == IssueSeverity.Error);
                throw new InvalidDataException(
                    $"the setup {pointer.By} published at {pointer.Published.ToLocalTime():yyyy-MM-dd HH:mm} has {Counted.Of(count, "error")} on this computer, the first: {first.Where.Replace(partial, pointer.Name, StringComparison.OrdinalIgnoreCase)}: {first.Message.Replace(partial, pointer.Name, StringComparison.OrdinalIgnoreCase)}");
            }

            if (Directory.Exists(final))
            {
                Directory.Delete(final, recursive: true);
            }

            Directory.Move(partial, final);
        }
        catch (InvalidDataException ex)
        {
            TryDelete(partial);
            return Refuse(pointer, ex.Message, now);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // This machine's trouble, not the snapshot's: a scanner holding a file, a full
            // disk. Refusing it would keep a good publish out until the next one.
            TryDelete(partial);
            string problem = $"{pointer.Name} could not be installed on this computer yet, and the next check tries again: {ex.Message}";
            Update(s => s with { Checked = now, Problem = problem });
            return new FollowResult(FollowOutcome.Failed, pointer, problem);
        }

        Write(new FollowerState { Location = Location, Installed = pointer, Confirmed = now, Checked = now });
        Prune(keep: [pointer.Name, previous]);
        return new FollowResult(FollowOutcome.Installed, pointer, null);
    }

    private static bool Same(SitePointer a, SitePointer b) =>
        string.Equals(a.Snapshot, b.Snapshot, StringComparison.Ordinal) && string.Equals(a.Sha256, b.Sha256, StringComparison.Ordinal);

    /// <summary>
    /// Whether <paramref name="pointer"/> names a publish from before <paramref name="have"/>:
    /// the one it replaced, or one published before it. A publish made on top of it is
    /// never earlier, whatever its publisher's clock says.
    /// </summary>
    private static bool IsEarlier(SitePointer pointer, SitePointer have) =>
        !string.Equals(pointer.BasedOn, have.Snapshot, StringComparison.Ordinal)
        && (string.Equals(pointer.Snapshot, have.BasedOn, StringComparison.Ordinal) || pointer.Published < have.Published);

    private FollowResult Refuse(SitePointer pointer, string why, DateTimeOffset now)
    {
        string problem = $"not installed: {why}";
        _refusedThisRun[_machineFolder] = pointer.Snapshot;
        Update(s => s with { Checked = now, Problem = problem, Refused = pointer.Snapshot, Refusal = problem });
        return new FollowResult(FollowOutcome.Refused, pointer, problem);
    }

    private void Prune(IEnumerable<string?> keep)
    {
        var kept = new HashSet<string>(keep.OfType<string>(), StringComparer.OrdinalIgnoreCase);
        foreach (string folder in Directory.EnumerateDirectories(SitesFolder))
        {
            if (!kept.Contains(Path.GetFileName(folder)))
            {
                TryDelete(folder);
            }
        }
    }

    private void Update(Func<FollowerState, FollowerState> change)
    {
        try
        {
            Write(change(State));
        }
        catch (IOException)
        {
            // Another Gumption on this machine is writing it now; its check is as good as ours.
        }
    }

    private void Write(FollowerState state)
    {
        Directory.CreateDirectory(SharedFolder);
        SafeFile.Write(StatePath, JsonSerializer.SerializeToUtf8Bytes(state, SiteSnapshot.Json), $"{StatePath}.{Guid.NewGuid():N}.tmp");
    }

    /// <summary>One installer at a time on this machine: the station and a Design screen may both be open.</summary>
    private FileStream LockLocal()
    {
        Directory.CreateDirectory(SharedFolder);
        string path = Path.Combine(SharedFolder, "install.lock");
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
            }
            catch (IOException) when (attempt < 100)
            {
                Thread.Sleep(100);
            }
        }
    }

    private static void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // In use by a Gumption still printing from it; removed after the next install.
        }
    }
}

/// <summary>Where a working copy stands against the copy it was made from.</summary>
/// <param name="Folder">The working copy's folder.</param>
/// <param name="BasedOn">The snapshot it was made from.</param>
/// <param name="HasChanges">Whether it holds changes not yet published.</param>
/// <param name="Behind">Whether a newer snapshot has been installed since it was made.</param>
public sealed record WorkStatus(string Folder, string BasedOn, bool HasChanges, bool Behind);

/// <summary>
/// A machine's working copy of a shared site, <c>shared\work\</c>: where its Design screen
/// saves, and what it publishes from. Made from the installed copy, and kept while it holds
/// changes that are not yet published, so a publish that fails loses nothing.
/// </summary>
public sealed class SiteWork(string sharedFolder)
{
    private sealed record State(string BasedOn, string ContentId);

    public string Folder => Path.Combine(sharedFolder, "work");

    public string ConfigPath => Path.Combine(Folder, SiteFolder.ConfigFileName);

    private string StatePath => Path.Combine(sharedFolder, "work.json");

    /// <summary>Ready the working copy to edit, from <paramref name="installed"/> unless it holds unpublished changes.</summary>
    public WorkStatus Prepare(SitePointer installed, string installedFolder)
    {
        if (Read() is { } state && File.Exists(ConfigPath))
        {
            bool changed = !string.Equals(SiteSnapshot.ContentId(SiteSnapshot.Scan(Folder, null)), state.ContentId, StringComparison.Ordinal);
            bool behind = !string.Equals(state.BasedOn, installed.Snapshot, StringComparison.Ordinal);
            if (changed)
            {
                return new WorkStatus(Folder, state.BasedOn, HasChanges: true, Behind: behind);
            }

            if (!behind)
            {
                return new WorkStatus(Folder, state.BasedOn, HasChanges: false, Behind: false);
            }
        }

        Reset(installed, installedFolder);
        return new WorkStatus(Folder, installed.Snapshot, HasChanges: false, Behind: false);
    }

    /// <summary>
    /// Discard the working copy and make it again from <paramref name="installed"/>. The new
    /// one is made whole beside it and then takes its place, so that a file in use or a full
    /// disk leaves the copy that was there, and never part of one: that would pass for
    /// changes made here, and Save would publish it.
    /// </summary>
    public void Reset(SitePointer installed, string installedFolder)
    {
        string made = $"{Folder}.new";
        string before = $"{Folder}.old";
        Remove(made);
        Remove(before);
        foreach (string file in Directory.EnumerateFiles(installedFolder, "*", SearchOption.AllDirectories))
        {
            string to = Path.Combine(made, Path.GetRelativePath(installedFolder, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }

        if (Directory.Exists(Folder))
        {
            Directory.Move(Folder, before);
        }

        try
        {
            Directory.Move(made, Folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && Directory.Exists(before))
        {
            Directory.Move(before, Folder);
            throw;
        }

        Write(new State(installed.Snapshot, installed.ContentId));
        try
        {
            Remove(before);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A file of it is still open somewhere; removed the next time.
        }
    }

    private static void Remove(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Record that the working copy is now published as <paramref name="pointer"/>.</summary>
    public void Published(SitePointer pointer) => Write(new State(pointer.Snapshot, pointer.ContentId));

    private State? Read()
    {
        try
        {
            return File.Exists(StatePath) ? JsonSerializer.Deserialize<State>(File.ReadAllBytes(StatePath), SiteSnapshot.Json) : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void Write(State state)
    {
        Directory.CreateDirectory(sharedFolder);
        SafeFile.Write(StatePath, JsonSerializer.SerializeToUtf8Bytes(state, SiteSnapshot.Json));
    }
}
