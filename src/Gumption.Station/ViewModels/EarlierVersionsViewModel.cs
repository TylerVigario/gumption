using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using Gumption.Configuration;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Gumption.Station.ViewModels;

/// <summary>A design whose earlier versions can be looked at.</summary>
public sealed record EarlierDesign(string Id, string Name, bool Deleted)
{
    /// <summary>What the list shows, and so what a screen reader says.</summary>
    public override string ToString() => Deleted ? $"{Name} (deleted)" : Name;
}

/// <summary>One version in the list.</summary>
/// <param name="Version">The version.</param>
/// <param name="When">When it became so.</param>
/// <param name="Details">Who published it, and what it was called if that was something else.</param>
/// <param name="IsOpen">Whether the design on the Design screen is this, unsaved changes and all.</param>
public sealed record EarlierVersion(DesignVersion Version, string When, string Details, bool IsOpen)
{
    /// <summary>What the list shows, and so what a screen reader says.</summary>
    public override string ToString() => $"{When}. {Details}";
}

/// <summary>
/// The designs as they were before (D44): each version of one, drawn with the product in the
/// Design screen's preview, to put back. Putting one back is a change on the Design screen
/// like any other: seen there, undone there, and in no station's labels until it is saved.
/// </summary>
public sealed partial class EarlierVersionsViewModel(DesignerViewModel design, IDesignHistory history) : ObservableObject
{
    private readonly CancellationTokenSource _closed = new();
    private bool _filling;

    /// <summary>Raised once a version is back on the Design screen, for the window to close.</summary>
    public event EventHandler? Restored;

    public ObservableCollection<EarlierDesign> Designs { get; } = [];

    public ObservableCollection<EarlierVersion> Versions { get; } = [];

    [ObservableProperty]
    public partial EarlierDesign? SelectedDesign { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    public partial EarlierVersion? SelectedVersion { get; set; }

    /// <summary>The version selected, as it would print.</summary>
    [ObservableProperty]
    public partial ImageSource? Picture { get; set; }

    /// <summary>Whether the version selected prints, or why not.</summary>
    [ObservableProperty]
    public partial string PictureNote { get; set; } = string.Empty;

    /// <summary>What there is to choose from, or why there is nothing.</summary>
    [ObservableProperty]
    public partial string Note { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadMoreCommand))]
    public partial bool IsReading { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ReadMoreCommand))]
    public partial bool HasMore { get; set; } = true;

    private bool CanReadMore() => HasMore && !IsReading;

    /// <summary>Read the versions, further back each time.</summary>
    [RelayCommand(CanExecute = nameof(CanReadMore))]
    private async Task ReadMoreAsync()
    {
        IsReading = true;
        Note = design.IsShared ? "Reading what was published before..." : "Reading what was saved before...";
        try
        {
            await history.ReadMoreAsync(_closed.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            IsReading = false;
        }

        HasMore = history.HasMore;
        Fill();
    }

    /// <summary>The window is closing: nothing more is read for it.</summary>
    public void Close() => _closed.Cancel();

    private void Fill()
    {
        string? id = SelectedDesign?.Id ?? design.SelectedTemplate?.Id;
        DateTimeOffset? at = SelectedVersion?.Version.At;
        _filling = true;
        Designs.Clear();
        foreach (TemplateSpec t in design.Templates)
        {
            Designs.Add(new EarlierDesign(t.Id, t.Name, Deleted: false));
        }

        // A design since renamed is here by the id it had, as one deleted is.
        foreach (DesignVersion v in history.Versions.Where(v => design.Templates.All(t => !Same(t.Id, v.Id))).DistinctBy(v => v.Id, StringComparer.OrdinalIgnoreCase))
        {
            Designs.Add(new EarlierDesign(v.Id, v.Name, Deleted: true));
        }

        SelectedDesign = Designs.FirstOrDefault(d => Same(d.Id, id)) ?? Designs.FirstOrDefault();
        _filling = false;
        ShowVersions(at);
    }

    private static bool Same(string a, string? b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);

    partial void OnSelectedDesignChanged(EarlierDesign? value)
    {
        if (!_filling)
        {
            ShowVersions(null);
        }
    }

    private void ShowVersions(DateTimeOffset? at)
    {
        Versions.Clear();
        SelectedVersion = null;
        if (SelectedDesign is not { } chosen)
        {
            Note = "There are no designs.";
            return;
        }

        TemplateSpec? open = design.Templates.FirstOrDefault(t => Same(t.Id, chosen.Id));
        string? now = open is null ? null : DesignStore.Serialize(open);
        List<DesignVersion> versions = [.. history.Versions.Where(v => Same(v.Id, chosen.Id))];
        for (int i = 0; i < versions.Count; i++)
        {
            // Saved again and no different: one version, from when it began.
            if (i + 1 < versions.Count && versions[i + 1].Text == versions[i].Text)
            {
                continue;
            }

            Versions.Add(Row(versions[i], chosen, now));
        }

        SelectedVersion = Versions.FirstOrDefault(v => v.Version.At == at) ?? Versions.FirstOrDefault(v => !v.IsOpen) ?? Versions.FirstOrDefault();
        Note = Said(Versions.Count(v => !v.IsOpen));
    }

    private EarlierVersion Row(DesignVersion v, EarlierDesign chosen, string? now)
    {
        string when = v.At.ToLocalTime().ToString("ddd, MMM d, yyyy, h:mm tt", CultureInfo.CurrentCulture);
        bool isOpen = v.Text == now;
        string details = string.Join(
            ". ",
            new[]
            {
                isOpen ? "The same as the one open now" : null,
                v.By is { Length: > 0 } by ? $"Published by {by}" : design.IsShared ? "Published" : "Saved",
                v.Name == chosen.Name ? null : $"Called \"{v.Name}\"",
            }.OfType<string>());
        return new EarlierVersion(v, v.OrEarlier ? $"{when}, or earlier" : when, details, isOpen);
    }

    private string Said(int earlier)
    {
        string found = earlier > 0
            ? "Each is as it was from the time shown. Restoring one changes this design on the Design screen only, until you " + (design.IsShared ? "publish." : "save.")
            : design.IsShared
                ? $"No other version of this design was found{(HasMore ? " yet. Look further back reads older publishes." : " in anything published.")}"
                : "No earlier version of this design is kept. One is kept each time a save changes it.";
        return history.Problem is { } problem ? $"Not everything could be read: {problem}. {found}" : found;
    }

    partial void OnSelectedVersionChanged(EarlierVersion? value) =>
        (Picture, PictureNote) = value is null ? (null, string.Empty) : design.PictureOf(value.Version);

    private bool CanRestore() => SelectedVersion is { IsOpen: false };

    [RelayCommand(CanExecute = nameof(CanRestore))]
    private void Restore()
    {
        if (SelectedVersion is { IsOpen: false } chosen)
        {
            design.Restore(chosen.Version);
            Restored?.Invoke(this, EventArgs.Empty);
        }
    }
}
