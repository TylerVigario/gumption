using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Configuration;
using Gumption.Sharing;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>
/// Publishing to a shared site (D8): from the Design screen the designs, and from Stations
/// the stations (D73). What waits on the other screen is saved here, and said.
/// </summary>
public sealed partial class DesignerViewModel
{
    /// <summary>How often a publish is tried again because someone else published in the same moment.</summary>
    private const int Tries = 5;

    /// <summary>How many changes a message names before it counts the rest.</summary>
    private const int Named = 3;

    /// <summary>A screen lower than this has a brief note: below it, large text on a small screen leaves little for anything else.</summary>
    private const double NameFrom = 400;

    private readonly HashSet<SiteScope> _brief = [];

    private string _notChecked = string.Empty;

    /// <summary>What the Design screen's Publish sends, and what it does not; empty where Save saves on this computer. Shown under its header.</summary>
    [ObservableProperty]
    public partial string SiteNote { get; set; } = string.Empty;

    /// <summary>The same for Stations.</summary>
    [ObservableProperty]
    public partial string StationsSiteNote { get; set; } = string.Empty;

    /// <summary>
    /// The working copy, with what others published brought into it. When a file in use stops
    /// that, it is opened as it was left: what was changed here is still there to be published.
    /// </summary>
    private WorkStatus OpenWork(SiteWork work, SiteFollower follower)
    {
        try
        {
            return work.Prepare(follower.State.Installed!, follower.InstalledFolder!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && work.AsItIs() is not null)
        {
            _logger.LogWarning(ex, "What was published last could not be brought into the working copy");
            _notChecked = $" What was published last could not be opened here yet: {ex.Message.TrimEnd('.')}. Reload tries again.";
            return work.AsItIs()!;
        }
    }

    /// <summary>See what the working copy holds that is not published, after something was written in it. Whether there is anything.</summary>
    private bool LookAtWork()
    {
        if (_shared is not { } shared)
        {
            return false;
        }

        _shared = shared with { Status = shared.Work.Look(shared.Status) };
        ShowSiteNotes();
        return _shared.Status.HasChanges;
    }

    /// <summary>
    /// How high each screen is, in the room its text leaves (<see cref="TextSize.Room"/>): with
    /// little, as with large text on a small screen, its note counts the changes and does not
    /// name them, and is not there with none, so that what the screen is for stays on it.
    /// </summary>
    public void FitNote(SiteScope scope, double high)
    {
        bool brief = high < NameFrom;
        if (brief != _brief.Contains(scope))
        {
            _ = brief ? _brief.Add(scope) : _brief.Remove(scope);
            ShowSiteNotes();
        }
    }

    private void ShowSiteNotes()
    {
        SiteNote = NoteFor(SiteScope.Designs);
        StationsSiteNote = NoteFor(SiteScope.Stations);
    }

    private string NoteFor(SiteScope scope)
    {
        if (_shared is not { } shared || Config is null)
        {
            return string.Empty;
        }

        ILookup<bool, SiteChange> changes = shared.Status.Changes.ToLookup(c => SiteParts.ScopeOf(c.Path, Config) == scope);
        List<SiteChange> here = [.. changes[true]], waits = [.. changes[false]], both = [.. here.Where(c => c.Both)];
        string note, other = scope == SiteScope.Designs ? "Stations" : "the Design screen";
        if (_brief.Contains(scope))
        {
            note = here.Count > 0
                ? $"Not published yet: {Counted.Of(here.Count, "change")}{(waits.Count > 0 ? $" here, {waits.Count} on {other}" : string.Empty)}."
                : waits.Count > 0 ? $"Still to publish on {other}: {Counted.Of(waits.Count, "change")}." : string.Empty;
            return (note + (both.Count > 0 ? $" Someone else changed {(here.Count == 1 ? "it" : $"{both.Count} of them")} too." : string.Empty) + _notChecked).TrimStart();
        }

        note = here.Count > 0
            ? $"Not published yet: {Names(here, parts: true)}. Publish sends {(here.Count == 1 ? "it" : "them")} to every station."
            : $"Editing the shared setup at {shared.Follower.Location}. Publish sends the {(scope == SiteScope.Designs ? "designs" : "stations")} you change to every station.";
        if (both.Count > 0)
        {
            note += $" Someone else has changed {Names(both)} too, so Publish asks whose to keep.";
        }

        return note + (waits.Count > 0 ? $" Still to publish on {other}: {Names(waits, parts: true)}." : string.Empty) + _notChecked;
    }

    /// <summary>What a screen's Publish left here, and where it is published from; empty when there is nothing.</summary>
    private string Waiting(SiteScope scope, IReadOnlyList<SiteChange> waits) => waits.Count == 0
        ? string.Empty
        : $" Still to publish on {(scope == SiteScope.Designs ? "Stations" : "the Design screen")}: {Names(waits)}.";

    /// <summary>
    /// Changes as the screens name them, those of a kind together: <c>the designs "Shelf" and
    /// "Case" and the station "North" (Item values)</c>.
    /// </summary>
    /// <param name="parts">Whether to say which parts of a station are changed.</param>
    private string Names(IReadOnlyList<SiteChange> changes, bool parts = false)
    {
        string? published = _shared?.Follower.InstalledFolder;
        var named = changes.Take(changes.Count == Named + 1 ? Named + 1 : Named)
            .Select(c => (Change: c, Part: SiteParts.PartOf(c.Path, Config!, _shared?.Work.Folder, published)))
            .GroupBy(c => (c.Part.What, c.Change.Kind == SiteChangeKind.Deleted));
        var said = new List<string>();
        foreach (var kind in named)
        {
            List<string> names = [.. kind.Select(c => c.Part.Name is null ? string.Empty : $"\"{c.Part.Name}\"{(parts ? PartsChanged(c.Change, published) : string.Empty)}")];
            SitePart one = kind.First().Part;
            string all = names.Count == 1 ? $"the {one.What} {names[0]}".TrimEnd() : $"the {one.Many} {Listed(names)}";
            said.Add(kind.Key.Item2 ? $"the deletion of {all}" : all);
        }

        int more = changes.Count - named.Sum(k => k.Count());
        return Listed(more > 0 ? [.. said, $"{more} more"] : said);
    }

    private static string Listed(IReadOnlyList<string> names) =>
        names.Count == 1 ? names[0] : $"{string.Join(", ", names.SkipLast(1))} and {names[^1]}";

    /// <summary>Which parts of a station are not as published, as Stations calls them, in brackets; empty when that cannot be said.</summary>
    private string PartsChanged(SiteChange change, string? published)
    {
        if (published is null || _shared is not { } shared || change.Kind != SiteChangeKind.Changed || !SiteParts.IsStation(change.Path))
        {
            return string.Empty;
        }

        try
        {
            // Read and written again, so that a file edited by hand differs only in what it says.
            string[] files = [.. new[] { published, shared.Work.Folder }.Select(f =>
                StationStore.Serialize(JsonSerializer.Deserialize<StationProfile>(File.ReadAllBytes(Path.Combine(f, change.Path)), ConfigLoader.JsonOptions)!))];
            string parts = string.Join(", ", Differences(files[0], files[1]).Parts.Order().Select(PartEntry.NameOf));
            return parts.Length == 0 ? string.Empty : $" ({parts})";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// Publish what is changed in <paramref name="scope"/>, on top of what is published now, and
    /// install it here at once. What someone else changed as well, and what does not work without
    /// something that waits, is asked about first.
    /// </summary>
    private async Task PublishAsync(SiteScope scope)
    {
        if (_shared is not { } shared || _local.Shared is not { } settings || Config is null)
        {
            return;
        }

        if (scope == SiteScope.Designs && Unloadable(changedOnly: false) is { } broken)
        {
            Show(broken);
            Status = $"Not published, but kept on this computer: {broken.Said} Stations print what was published last.";
            return;
        }

        string by = _context?.StationId is { } id && Config.FindStation(id) is { } station
            ? $"{station.Name} on {Environment.MachineName}"
            : Environment.MachineName;
        Status = "Publishing...";
        IsPublishing = true;
        SitePointer? opens = null;
        try
        {
            using SiteRemote target = SiteRemotes.Open(settings.PublishTarget);
            using var publication = new SitePublication(target, shared.Follower, shared.Work, shared.Status, scope);
            opens = await PublishAsync(shared, publication, scope, by);
        }
        catch (Exception ex) when (SiteRemotes.IsUnreachable(ex))
        {
            Status = $"Saved on this computer, not published: {ex.Message.TrimEnd('.')}. Every station, this one too, prints what was published last until Publish sends this.";
            _logger.LogWarning(ex, "Publish failed");
        }
        finally
        {
            IsPublishing = false;
            ShowSiteNotes();
        }

        if (opens is not null)
        {
            string said = Status;
            _newer = opens;
            TakeNewer();
            Status = said;
        }
    }

    /// <summary>What there is to open here that someone else published, once it is done; <see cref="Status"/> says what was done.</summary>
    private async Task<SitePointer?> PublishAsync(SharedCopy shared, SitePublication publication, SiteScope scope, string by)
    {
        var letGo = new List<SiteChange>();
        for (int tries = 1; ; tries++)
        {
            PublishPlan plan = await Task.Run(() => publication.PlanAsync());
            while (plan is { Unusable: not null } or { Asks.Count: > 0 } or { Needs: not null })
            {
                if (!Settle(publication, plan, scope, letGo))
                {
                    return null;
                }

                plan = await Task.Run(() => publication.PlanAsync());
            }

            if (plan.Sends.Count == 0 && !publication.StartsAgain && plan.Theirs is { } theirs)
            {
                return OpenTheirs(shared, publication, plan, theirs, scope, letGo);
            }

            string what = plan.Sends.Count == 0 ? "the setup" : Names(plan.Sends);
            PublishResult result = await Task.Run(() => publication.SendAsync(by, what, DateTimeOffset.UtcNow));
            if (result.Outcome == PublishOutcome.Conflict && tries < Tries)
            {
                continue;
            }

            if (result.Outcome != PublishOutcome.Published)
            {
                Status = $"{result.Message} Your changes are saved on this computer and nothing was published.";
                return null;
            }

            return OpenOurs(shared, publication, plan, result, scope);
        }
    }

    /// <summary>Ask what a plan asks. False to publish nothing, with <see cref="Status"/> saying why.</summary>
    private bool Settle(SitePublication publication, PublishPlan plan, SiteScope scope, List<SiteChange> letGo)
    {
        if (plan.Unusable is { } unusable)
        {
            if (!Choose($"{unusable}\n\nPublish the setup this computer has, with your changes, to every station?", "Publish it", "Do not publish"))
            {
                Status = $"Not published, but saved on this computer. {unusable}";
                return false;
            }

            publication.StartAgain();
            return true;
        }

        if (plan.Asks.Count > 0)
        {
            foreach (SiteChange change in plan.Asks)
            {
                bool mine = Choose(WhoseQuestion(publication, plan, change), "Publish mine", "Keep theirs");
                publication.Answer(change, mine);

                // The last answer counts: it is asked again when they publish it again meanwhile.
                _ = letGo.RemoveAll(c => c.Path == change.Path);
                if (!mine)
                {
                    letGo.Add(change with { Kind = SiteChangeKind.Changed });
                }
            }

            return true;
        }

        PublishNeeds needs = plan.Needs!;
        string other = scope == SiteScope.Designs ? "Stations" : "the Design screen";
        string names = Names(needs.Changes), it = needs.Changes.Count == 1 ? "it" : "them";
        if (Choose($"What you are publishing needs {names}, changed on {other} and not published yet. Without {it}: {needs.Why}.\n\nPublish {it} too?", "Publish both", needs.Stops ? "Do not publish" : "Leave it out"))
        {
            publication.SendToo(needs);
            return true;
        }

        if (needs.Stops)
        {
            Status = $"Not published, but saved on this computer: it needs {names}. Without {it}: {needs.Why}.";
            return false;
        }

        publication.SendAlone();
        return true;
    }

    private string WhoseQuestion(SitePublication publication, PublishPlan plan, SiteChange change)
    {
        string what = Names([change with { Kind = SiteChangeKind.Changed }]);
        SitePointer theirs = plan.Theirs!;
        string did = publication.IsDeletedThere(change) ? "deleted" : "changed";
        string mine = change.Kind == SiteChangeKind.Deleted ? "deleted" : "changed";

        // Whoever published last is known to have changed it only when no one else has since.
        string at = $"{theirs.Published.ToLocalTime():d MMM HH:mm}";
        string who = string.Equals(theirs.BasedOn, _shared?.Status.BasedOn, StringComparison.Ordinal)
            ? $"{theirs.By} {did} {what} and published that {at}."
            : $"Someone else has {did} {what} and published that. The last to publish was {theirs.By}, {at}.";
        return $"{who} You {mine} it{(mine == did ? " too" : string.Empty)}.\n\nPublish mine puts yours in place of theirs at every station. Keep theirs lets your change to it go. Nothing else is changed by this.";
    }

    /// <summary>What was published is this computer's now too.</summary>
    private SitePointer? OpenOurs(SharedCopy shared, SitePublication publication, PublishPlan plan, PublishResult result, SiteScope scope)
    {
        SitePointer pointer = result.Pointer!;

        // It is published, whatever happens on this computer next: say so first.
        _shared = shared with { Status = publication.Record(pointer) };
        SavedAny = true;
        ForgetNewer();
        FollowResult installed;
        try
        {
            installed = shared.Follower.Install(pointer, result.Zip!);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Published, but not installed here");
            installed = new FollowResult(FollowOutcome.Failed, pointer, ex.Message);
        }

        bool here = installed.Outcome is FollowOutcome.Installed or FollowOutcome.Current;
        Status = (here
            ? $"{result.Message} Stations change over within {Config!.SiteCopy.CheckMinutes:0} minutes; this one now."
            : $"{result.Message} This computer did not install it yet: {installed.Problem?.TrimEnd('.')}.") + Waiting(scope, plan.Waits);
        return here && _shared.Status.Behind ? pointer : null;
    }

    /// <summary>
    /// Nothing is left to publish: what was changed here is published already, or was let go
    /// for theirs. It is let go only once theirs is here to open in its place.
    /// </summary>
    private SitePointer? OpenTheirs(SharedCopy shared, SitePublication publication, PublishPlan plan, SitePointer theirs, SiteScope scope, List<SiteChange> letGo)
    {
        // Named as it was when it was asked about: theirs, once installed, may name it otherwise.
        string what = letGo.Count == 0 ? string.Empty : Names(letGo);
        FollowResult installed;
        try
        {
            installed = publication.InstallTheirs();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogError(ex, "Keeping theirs failed");
            installed = new FollowResult(FollowOutcome.Failed, theirs, ex.Message);
        }

        if (installed.Outcome is not (FollowOutcome.Installed or FollowOutcome.Current))
        {
            Status = $"What is published could not be opened here ({installed.Problem?.TrimEnd('.')}), so your changes are kept on this computer, not published. Press Publish again later to choose.";
            return null;
        }

        _shared = shared with { Status = publication.Record(theirs) };
        SavedAny = true;
        Status = (letGo.Count > 0
            ? $"Kept theirs: your change to {what} was let go, and what was published last is open."
            : $"Nothing to publish: no {(scope == SiteScope.Designs ? "design" : "station")} has changed since the last publish.") + Waiting(scope, plan.Waits);
        return _shared.Status.Behind ? theirs : null;
    }
}
