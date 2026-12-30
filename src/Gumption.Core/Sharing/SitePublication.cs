using Gumption.Configuration;

namespace Gumption.Sharing;

/// <summary>What a publish would do, and what it asks first.</summary>
/// <param name="Theirs">What is published now; null when nothing is.</param>
/// <param name="Unusable">Why what is published cannot be added to, in a sentence; null when it can.</param>
/// <param name="Asks">What was changed both here and by someone else, to be answered with <see cref="SitePublication.Answer"/>.</param>
/// <param name="Needs">What waits that this cannot do without; null when it needs nothing.</param>
/// <param name="Sends">What it publishes.</param>
/// <param name="Waits">What is changed here and stays unpublished.</param>
public sealed record PublishPlan(
    SitePointer? Theirs,
    string? Unusable,
    IReadOnlyList<SiteChange> Asks,
    PublishNeeds? Needs,
    IReadOnlyList<SiteChange> Sends,
    IReadOnlyList<SiteChange> Waits);

/// <summary>Changes that wait, and that those being published do not work without.</summary>
/// <param name="Changes">The changes.</param>
/// <param name="Why">What is wrong without them.</param>
/// <param name="Stops">Whether no station could load the setup without them, so that it cannot be published so.</param>
public sealed record PublishNeeds(IReadOnlyList<SiteChange> Changes, string Why, bool Stops);

/// <summary>
/// One publish of a working copy's changes, no more than it pertains to (D73): what was
/// changed on one screen is put into a copy of what is published now, and that is published
/// whole and checked, as D8 has it. What is changed here besides stays here, and what others
/// published since stays published.
/// </summary>
/// <remarks>
/// <see cref="PlanAsync"/> says what it would do and what it asks. It is called again after
/// each answer, and again when <see cref="SendAsync"/> finds that someone else published in
/// the meantime. Nothing is published, or changed in the working copy, before
/// <see cref="SendAsync"/>.
/// </remarks>
/// <param name="target">Where to publish.</param>
/// <param name="follower">This computer's copy of the site.</param>
/// <param name="work">The working copy.</param>
/// <param name="status">What the working copy was when the screen opened it.</param>
/// <param name="scope">What the publish pertains to.</param>
public sealed class SitePublication(SiteRemote target, SiteFollower follower, SiteWork work, WorkStatus status, SiteScope scope) : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("gumption-publish-").FullName;
    private readonly Dictionary<(string Path, string? Theirs), bool> _answers = [];
    private readonly HashSet<string> _also = new(StringComparer.OrdinalIgnoreCase);
    private bool _alone;
    private string? _startAgain;

    private string Fetched => Path.Combine(_folder, "theirs");

    /// <summary>What is to be published, put together.</summary>
    private string Mixed => Path.Combine(_folder, "setup");

    private Dictionary<string, string> _mine = [];
    private Dictionary<string, string> _theirs = [];
    private string? _theirsFolder;
    private (string Snapshot, byte[] Zip)? _fetched;
    private PublishPlan? _plan;

    /// <summary>Whether someone else deleted what is changed here.</summary>
    public bool IsDeletedThere(SiteChange change) => !_theirs.ContainsKey(change.Path);

    /// <summary>Whether a change made both here and by someone else is published as it is here; if not, theirs is kept.</summary>
    public void Answer(SiteChange change, bool mine) => _answers[(change.Path, _theirs.GetValueOrDefault(change.Path))] = mine;

    /// <summary>Publish what is needed too.</summary>
    public void SendToo(PublishNeeds needs) => _also.UnionWith(needs.Changes.Select(c => c.Path));

    /// <summary>Publish without what is needed.</summary>
    public void SendAlone() => _alone = true;

    /// <summary>Publish on top of the copy this computer has, what is at the location being of no use.</summary>
    public void StartAgain() => _startAgain = _plan?.Theirs?.Snapshot ?? string.Empty;

    /// <summary>Whether it was asked to.</summary>
    public bool StartsAgain => _startAgain is not null;

    /// <summary>Read what is published now, and work out what this would publish.</summary>
    public async Task<PublishPlan> PlanAsync(CancellationToken ct = default)
    {
        if (!target.CanWrite)
        {
            throw new SiteRemoteException($"{target.Display} can be read but not published to; set where to publish on the Sharing screen");
        }

        RemoteObject? found = await target.ReadAsync(SitePointer.FileName, ct).ConfigureAwait(false);
        SitePointer? theirs = found is null ? null : SitePointer.FromJson(found.Content);
        string? unusable = await OpenAsync(theirs, ct).ConfigureAwait(false);
        if (unusable is not null)
        {
            return _plan = new PublishPlan(theirs, unusable, [], null, [], []);
        }

        // Read here, and not given by the screen, which may be changing the one it shows.
        LoadResult loaded = ConfigLoader.Load(work.ConfigPath, follower.MachineFolder);
        LabelConfig config = loaded.Config ?? throw new InvalidDataException(loaded.Issues.FirstOrDefault()?.Message ?? "the setup here cannot be read");
        _theirs = SiteWork.Files(_theirsFolder!);
        _mine = SiteWork.Files(work.Folder);
        List<SiteChange> asks = [], sends = [], waits = [];
        foreach (SiteChange change in SiteWork.Changes(status.Base, _mine, _theirs))
        {
            if (SiteParts.ScopeOf(change.Path, config) != scope && !_also.Contains(change.Path))
            {
                waits.Add(change);
            }
            else if (!change.Both)
            {
                sends.Add(change);
            }
            else if (!_answers.TryGetValue((change.Path, _theirs.GetValueOrDefault(change.Path)), out bool mine))
            {
                asks.Add(change);
            }
            else if (mine)
            {
                sends.Add(change);
            }
        }

        PublishNeeds? needs = null;
        if (asks.Count == 0 && (sends.Count > 0 || _startAgain is not null))
        {
            Delete(Mixed);
            SiteWork.Copy(_theirsFolder!, Mixed);
            Take(sends, work.Folder);
            needs = _alone ? null : NeedsOf([.. waits.Where(c => !c.Both)]);
        }

        return _plan = new PublishPlan(theirs, null, asks, needs, sends, waits);
    }

    /// <summary>
    /// Publish what the last plan said it would. A conflict means that someone else published
    /// since it was made: plan again, and what they published is added to.
    /// </summary>
    /// <param name="by">Who is publishing, as stations will show it.</param>
    /// <param name="what">What is published, as the message names it.</param>
    /// <param name="now">The time.</param>
    /// <param name="ct">Cancellation.</param>
    public async Task<PublishResult> SendAsync(string by, string what, DateTimeOffset now, CancellationToken ct = default)
    {
        if (_plan is not { Unusable: null, Asks.Count: 0 } plan || (plan.Sends.Count == 0 && _startAgain is null))
        {
            throw new InvalidOperationException("there is no plan to publish, or it has a question not answered");
        }

        PublishResult result = await SitePublisher.PublishAsync(target, Mixed, follower.MachineFolder, plan.Theirs?.Snapshot, false, by, now, work.Folder, what, ct).ConfigureAwait(false);
        return result with { Message = result.Message.Replace(Mixed, work.Folder, StringComparison.OrdinalIgnoreCase) };
    }

    /// <summary>Install what is published now on this computer, when the last plan had nothing to publish.</summary>
    public FollowResult InstallTheirs()
    {
        if (_plan?.Theirs is { } theirs && _fetched is { } fetched && fetched.Snapshot == theirs.Snapshot)
        {
            return follower.Install(theirs, fetched.Zip);
        }

        return new FollowResult(FollowOutcome.Current, _plan?.Theirs, null);
    }

    /// <summary>
    /// Record in the working copy what is published of it now, and what was let go for
    /// theirs. What others changed is not brought in here: <see cref="SiteWork.Prepare"/>
    /// does that.
    /// </summary>
    /// <param name="pointer">What is published now.</param>
    /// <returns>
    /// Where that leaves the screen that opened it: based on <paramref name="pointer"/> when it
    /// shows all that is published, and <see cref="WorkStatus.Behind"/> while there is something
    /// of others' that it has not opened.
    /// </returns>
    public WorkStatus Record(SitePointer pointer)
    {
        PublishPlan plan = _plan ?? throw new InvalidOperationException("nothing was planned");
        var published = new Dictionary<string, string>(_theirs, StringComparer.OrdinalIgnoreCase);
        var shown = new Dictionary<string, string>(status.Base, StringComparer.OrdinalIgnoreCase);
        foreach (SiteChange sent in plan.Sends)
        {
            SiteWork.Set(published, sent.Path, _mine);
            SiteWork.Set(shown, sent.Path, _mine);
        }

        // Let go for theirs: as it is here, it is no longer a change.
        foreach (SiteChange change in SiteWork.Changes(status.Base, _mine, _theirs).Except(plan.Sends).Except(plan.Waits))
        {
            SiteWork.Set(shown, change.Path, _mine);
        }

        // What the working copy is based on, from what it holds: another Gumption here may have
        // brought in more than this screen has opened.
        var based = new Dictionary<string, string>(shown, StringComparer.OrdinalIgnoreCase);
        foreach (string path in published.Keys.Concat(_mine.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (published.GetValueOrDefault(path) == _mine.GetValueOrDefault(path))
            {
                SiteWork.Set(based, path, _mine);
            }
        }

        HashSet<string> waits = new(plan.Waits.Select(c => c.Path), StringComparer.OrdinalIgnoreCase);
        try
        {
            work.Record(IsWhole(_mine) ? pointer.Snapshot : status.BasedOn, based);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // As it was, it says of what was sent that it was changed here, and a change that is
            // the same as what is published counts as none. What was let go is asked about again.
        }

        return IsWhole(shown)
            ? status with { BasedOn = pointer.Snapshot, Base = shown, Changes = plan.Waits, Behind = false }
            : status with { Base = shown, Changes = plan.Waits, Behind = true };

        bool IsWhole(Dictionary<string, string> files) =>
            published.Keys.Concat(files.Keys).All(p => waits.Contains(p) || published.GetValueOrDefault(p) == files.GetValueOrDefault(p));
    }

    public void Dispose()
    {
        try
        {
            Delete(_folder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // A scanner has a file of it open; Windows clears its temporary folder.
        }
    }

    /// <summary>
    /// Have what is published now in a folder to add to: this computer's copy when it is that,
    /// or fetched. Why it cannot be had, when what is there is of no use to anyone.
    /// </summary>
    private async Task<string?> OpenAsync(SitePointer? theirs, CancellationToken ct)
    {
        string? installed = follower.InstalledFolder;
        if (_startAgain is { } given && given == (theirs?.Snapshot ?? string.Empty))
        {
            _theirsFolder = installed ?? throw new IOException("this computer's copy of the setup is not there");
            return null;
        }

        if (theirs is null)
        {
            return $"What was published to {target.Display} has been removed.";
        }

        if (installed is not null && follower.State.Installed is { } have && have.Snapshot == theirs.Snapshot && have.Sha256 == theirs.Sha256)
        {
            _theirsFolder = installed;
            return null;
        }

        if (_fetched is not { } fetched || fetched.Snapshot != theirs.Snapshot)
        {
            RemoteObject? zip = await target.ReadAsync(theirs.Snapshot, ct).ConfigureAwait(false);
            if (zip is null || SiteSnapshot.Hash(zip.Content) != theirs.Sha256)
            {
                return $"What {theirs.By} published to {target.Display} at {theirs.Published.ToLocalTime():yyyy-MM-dd HH:mm} is {(zip is null ? "missing there" : "damaged")}, so no station can fetch it.";
            }

            Delete(Fetched);
            SiteSnapshot.Unpack(zip.Content, Fetched);
            _fetched = (theirs.Snapshot, zip.Content);
        }

        _theirsFolder = Fetched;
        return null;
    }

    /// <summary>
    /// Which of the changes that wait put right what is wrong without them. Found by loading
    /// the setup as a station would, with them and without, so that whatever the loader
    /// checks between a station and its design is caught, in either direction.
    /// </summary>
    private PublishNeeds? NeedsOf(IReadOnlyList<SiteChange> waits)
    {
        if (waits.Count == 0)
        {
            return null;
        }

        HashSet<ConfigIssue> without = IssuesOf(Mixed);
        if (without.Count == 0)
        {
            return null;
        }

        Take(waits, work.Folder);
        List<ConfigIssue> cured = [.. without.Except(IssuesOf(Mixed)).Except(IssuesOf(_theirsFolder!)).OrderBy(i => i.Severity == IssueSeverity.Error ? 0 : 1)];
        var needed = new List<SiteChange>();
        foreach (SiteChange change in cured.Count == 0 ? [] : waits)
        {
            // Without this one: is any of it wrong again?
            Take([change], _theirsFolder!);
            if (IssuesOf(Mixed).Overlaps(cured))
            {
                Take([change], work.Folder);
                needed.Add(change);
            }
        }

        Take(waits, _theirsFolder!);
        return cured.Count == 0 ? null : new PublishNeeds(needed, cured[0].Message, cured[0].Severity == IssueSeverity.Error);
    }

    private void Take(IReadOnlyList<SiteChange> changes, string from)
    {
        foreach (SiteChange change in changes)
        {
            SiteWork.Put(change.Path, from, Mixed);
        }
    }

    /// <summary>What the loader says of a copy of the setup, worded alike wherever the copy is.</summary>
    private HashSet<ConfigIssue> IssuesOf(string folder) =>
        [.. ConfigLoader.Load(Path.Combine(folder, SiteFolder.ConfigFileName), follower.MachineFolder).Issues.Select(i =>
            i with { Where = i.Where.Replace(folder, work.Folder, StringComparison.OrdinalIgnoreCase), Message = i.Message.Replace(folder, work.Folder, StringComparison.OrdinalIgnoreCase) })];

    private static void Delete(string folder)
    {
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
