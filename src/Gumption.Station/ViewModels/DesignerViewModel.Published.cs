using CommunityToolkit.Mvvm.ComponentModel;
using Gumption.Sharing;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>
/// Designs someone else publishes while this screen is open (D64). With nothing changed here
/// they are opened in place of the ones on screen, as an editor does with a file changed
/// under it; otherwise what is being done stays, and the screen says theirs are there.
/// </summary>
public sealed partial class DesignerViewModel
{
    private bool _checkingPublished;
    private DateTimeOffset? _publishedAsked;
    private SitePointer? _newer;

    /// <summary>Whether someone is in the middle of something that is no change yet, as a field being typed in. The window says.</summary>
    public Func<bool> InUse { get; set; } = () => false;

    /// <summary>That someone has published since these designs were opened, and what to do about it; empty while no one has.</summary>
    [ObservableProperty]
    public partial string NewerNote { get; set; } = string.Empty;

    /// <summary>Someone came back to this screen: look now, unless it was just looked, rather than when the next check is due.</summary>
    public Task ComeBackAsync()
    {
        TakeNewer();
        return _publishedAsked is not { } asked || _clock.GetUtcNow() - asked >= MainViewModel.PickChecksAfter ? CheckPublishedAsync() : Task.CompletedTask;
    }

    /// <summary>Ask the shared site whether anything newer is published, and open it or say so. A site that does not answer is asked again at the next check.</summary>
    public async Task CheckPublishedAsync()
    {
        if (_shared is not { } shared || _checkingPublished || IsPublishing)
        {
            return;
        }

        _checkingPublished = true;
        _publishedAsked = _clock.GetUtcNow();
        try
        {
            FollowResult result = await Task.Run(() => shared.Follower.RefreshAsync());
            if (result.Outcome is FollowOutcome.Installed or FollowOutcome.Current)
            {
                _newer = result.Pointer;
                TakeNewer();
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Shared site check failed");
        }
        finally
        {
            _checkingPublished = false;
        }
    }

    private void TakeNewer()
    {
        if (_newer is not { } newer || _shared is not { } shared || IsPublishing)
        {
            return;
        }

        if (string.Equals(newer.Snapshot, shared.Status.BasedOn, StringComparison.Ordinal) && !shared.Status.Behind)
        {
            ForgetNewer();
            return;
        }

        string published = shared.Status.Behind
            ? "Someone else has published newer designs"
            : $"{newer.By} published newer designs {newer.Published.ToLocalTime():d MMM HH:mm}";
        if (IsDirty)
        {
            NewerNote = $"{published}. Publish adds yours to them, and asks about any that you both changed.";
            return;
        }

        if (HasLocalChanges || IsPrinting || IsPreflightRunning || InUse())
        {
            NewerNote = $"{published}. Reload, under Designs, opens them.";
            return;
        }

        WorkStatus ready;
        try
        {
            // Made ready first, so that a file in use leaves what is on screen as it is.
            ready = shared.Work.Prepare(newer, shared.Follower.InstalledFolder ?? throw new IOException("this computer's copy is not there"));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _logger.LogWarning(ex, "The designs published last could not be opened");
            NewerNote = $"{published}. They could not be opened here yet: {ex.Message.TrimEnd('.')}. Reload tries again.";
            return;
        }

        string? element = SelectedZone?.Id;
        Open(notFetched: null);
        SelectedZone = Zones.FirstOrDefault(z => z.Id == element) ?? SelectedZone;
        Status = $"Opened the designs {newer.By} published {newer.Published.ToLocalTime():d MMM HH:mm}{(ready.HasChanges ? ", with your changes not yet published kept" : string.Empty)}";
    }

    /// <summary>What was half typed when theirs came has become a change, so the note says what that means.</summary>
    partial void OnIsDirtyChanged(bool value)
    {
        if (value)
        {
            TakeNewer();
        }
    }

    /// <summary>What is on screen is about to be, or now is, what was published last.</summary>
    private void ForgetNewer()
    {
        _newer = null;
        NewerNote = string.Empty;
    }
}
