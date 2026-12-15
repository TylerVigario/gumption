using System.Collections.ObjectModel;
using System.ComponentModel;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Station.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Gumption.Station.ViewModels;

/// <summary>A step of the guided setup as its list shows it: its number, its name, and whether the setup is on it.</summary>
public sealed partial class SetupStepRow(SetupStep step, int number, string title) : ObservableObject
{
    public SetupStep Step { get; } = step;

    public int Number { get; } = number;

    public string Title { get; } = title;

    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>What the list shows, and so what UI Automation, and a screen reader, names the step.</summary>
    public override string ToString() => $"{Number}. {Title}";
}

/// <summary>
/// The guided setup (D15): a station's questions, one step a page, before it prints its own
/// labels. It opens at its first step with every answer already given filled in, and Next
/// moves past one. Each step saves as it is left, by Next, by Back, or by leaving the
/// setup: the station's steps through the Design screen's save (D14), one working copy and
/// one publish, and the computer's through its settings. Whether the station is ready is
/// read from the files after each save (<see cref="StationSetup"/>), never recorded.
/// </summary>
public sealed partial class SetupViewModel : ObservableObject
{
    private static readonly (SetupStep Step, string Title)[] AllSteps =
    [
        (SetupStep.Source, "Where the setup comes from"),
        (SetupStep.Station, "Which station this is"),
        (SetupStep.Products, "Its products"),
        (SetupStep.Values, "What its labels say"),
        (SetupStep.Printer, "Its printer"),
        (SetupStep.TestLabel, "A test label"),
        (SetupStep.Pin, "A settings PIN"),
    ];

    private readonly LabelSession _session;

    public SetupViewModel(LabelSession session, DesignerViewModel designer)
    {
        _session = session;
        Designer = designer;
        Designer.PropertyChanged += OnDesignerChanged;

        // Opened on this computer's station, when it has one, and naming it as who published.
        Designer.Start(session.Station is { } station ? new DesignContext(station.Id, [], null, null) : null);
        Step = SetupStep.Source;
        ListSteps();
        Problem = LoadProblem();
    }

    /// <summary>The site's working copy, as the Design screen edits it: the stations, their products and values.</summary>
    public DesignerViewModel Designer { get; }

    /// <summary>This computer's settings, for the printer, test label and PIN steps; made again on each, from what is saved.</summary>
    [ObservableProperty]
    public partial SettingsViewModel? Settings { get; set; }

    /// <summary>The steps this computer answers: one following a shared setup skips the products and values, which are the shared setup's.</summary>
    public ObservableCollection<SetupStepRow> Steps { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StepHeading), nameof(IsFirst), nameof(CanGoBack), nameof(IsLast), nameof(NextText))]
    public partial SetupStep Step { get; set; }

    /// <summary>Why Next stayed on this step, or what failed to save; null when nothing did.</summary>
    [ObservableProperty]
    public partial string? Problem { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(NextCommand), nameof(BackCommand))]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    public partial bool IsBusy { get; set; }

    /// <summary>Not saving or publishing a step, so Back and Next can be pressed.</summary>
    public bool IsIdle => !IsBusy;

    /// <summary>Set once Finish has saved the last step.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>Raised when Finish has saved the last step: the station is shown, ready or saying what it still needs.</summary>
    public event EventHandler? Finished;

    public string StepHeading => Steps.FirstOrDefault(s => s.Step == Step) is { } row ? $"Step {row.Number} of {Steps.Count}: {row.Title}" : string.Empty;

    public bool IsFirst => Steps.Count == 0 || Steps[0].Step == Step;

    public bool CanGoBack => !IsFirst;

    public bool IsLast => Steps.Count > 0 && Steps[^1].Step == Step;

    public string NextText => IsLast ? "Finish" : "Next";

    /// <summary>Whether this computer follows a shared setup (D8): its station's products and statements are changed where it is published.</summary>
    public bool IsFollowing => _session.Following is not null;

    /// <summary>Whether this computer has a setup of its own, so it can add a station here.</summary>
    public bool CanAddStation => !IsFollowing;

    // ---- step 1: where the setup comes from ----

    public string SourceText => SharedSiteViewModel.Describe(_session);

    /// <summary>After the Sharing screen saved: the session has loaded the setup it named, and the working copy is opened again from it.</summary>
    public void SourceChanged()
    {
        Designer.Reload();
        ListSteps();
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(IsFollowing));
        OnPropertyChanged(nameof(CanAddStation));
        OnPropertyChanged(nameof(CanUseSample));
        Problem = LoadProblem();
    }

    // ---- step 2: which station ----

    /// <summary>The name for a new station, typed before it is added, since its id is made from it.</summary>
    [ObservableProperty]
    public partial string NewStationName { get; set; } = string.Empty;

    [RelayCommand]
    private void AddStation()
    {
        if (string.IsNullOrWhiteSpace(NewStationName))
        {
            Problem = "Type the new station's name first: its id is made from it, and never changes.";
            return;
        }

        Designer.AddNewStation(NewStationName);
        NewStationName = string.Empty;
        Problem = null;
    }

    /// <summary>
    /// For a computer following a shared setup, what its station lacks that only the shared
    /// setup can give: its products and statements, set where it is published.
    /// </summary>
    public ObservableCollection<string> SharedGaps { get; } = [];

    // ---- step 3: products ----

    /// <summary>The first products the list gives, as they are read.</summary>
    public ObservableCollection<Product> ListProducts { get; } = [];

    /// <summary>How many products the list gave, or why none were read.</summary>
    [ObservableProperty]
    public partial string ListSummary { get; set; } = string.Empty;

    /// <summary>Whether no product could be read from the list: Next stays until one can.</summary>
    [ObservableProperty]
    public partial bool ListUnread { get; set; }

    /// <summary>
    /// Said while this computer's Settings name a product file of its own (Data), which
    /// takes the place of the station's list on this computer: without it, a list chosen
    /// here would be read and shown, and this computer would print from the other.
    /// </summary>
    public string? LocalListNote => _session.Local.ItemsPath is { } own && !string.IsNullOrWhiteSpace(own)
        ? $"This computer prints from a product file of its own, {own}, as its Settings say under Data. The list here, and the products read from it below, are for the station's other computers."
        : null;

    /// <summary>Picks a file for the product list, kept relative to the site when it is inside it.</summary>
    public void ChooseList(string path) => Designer.ProductsPath = Designer.RelativeToConfig(path);

    /// <summary>Whether the site has Gumption's made-up sample products to offer, as one copied from the starter does.</summary>
    public bool CanUseSample => Designer.Config is { } config && SampleProducts.In(config);

    /// <summary>
    /// Gumption's made-up sample products for this station's list, to try it with. Their
    /// columns are named for the fields, so whatever columns the station named for another
    /// list are let go.
    /// </summary>
    [RelayCommand]
    private void UseSample()
    {
        foreach (StationColumn column in Designer.StationColumns.ToList())
        {
            column.Column = string.Empty;
        }

        Designer.ProductsEncoding = TextEncodings.Default;
        Designer.ProductsPath = SampleProducts.ListPath;
    }

    private void ReadList()
    {
        ListProducts.Clear();
        ListUnread = false;
        ListSummary = string.Empty;
        if (Designer.Config is not { } config || Designer.SelectedStation is not { } station || string.IsNullOrWhiteSpace(station.Products.Path))
        {
            return;
        }

        try
        {
            ProductLoadResult read = ProductLoader.Load(config, station);
            foreach (Product p in read.Products.Take(5))
            {
                ListProducts.Add(p);
            }

            ListUnread = read.Products.Count == 0;
            string problems = read.Problems.Count switch
            {
                0 => string.Empty,
                1 => $" One problem: {read.Problems[0]}",
                int n => $" {n} problems, the first: {read.Problems[0]}",
            };
            ListSummary = read.Products.Count == 0
                ? $"No products were read from it.{problems}"
                : $"{read.Products.Count} product(s) read; the first {ListProducts.Count} are below.{problems}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            ListUnread = true;
            ListSummary = $"It cannot be read: {ex.Message}";
        }
    }

    private void OnDesignerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (Step == SetupStep.Products && e.PropertyName is nameof(DesignerViewModel.ProductsPath))
        {
            ReadList();
        }
    }

    // ---- moving between steps ----

    private bool CanMove() => !IsBusy;

    /// <summary>Saves this step, checks it against the files, and goes on; on the last, finishes.</summary>
    [RelayCommand(CanExecute = nameof(CanMove))]
    private async Task NextAsync()
    {
        IsBusy = true;
        try
        {
            if (!await SaveStepAsync())
            {
                return;
            }

            Problem = StepProblem();
            if (Problem is not null)
            {
                return;
            }

            if (IsLast)
            {
                IsFinished = true;
                Finished?.Invoke(this, EventArgs.Empty);
                return;
            }

            Step = Steps[Steps.IndexOf(Steps.First(s => s.Step == Step)) + 1].Step;
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Saves this step as it is, answered or not, and goes back one.</summary>
    [RelayCommand(CanExecute = nameof(CanMove))]
    private async Task BackAsync()
    {
        if (IsFirst)
        {
            return;
        }

        IsBusy = true;
        try
        {
            if (await SaveStepAsync())
            {
                Problem = null;
                Step = Steps[Steps.IndexOf(Steps.First(s => s.Step == Step)) - 1].Step;
            }
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Leaving the setup before its end: this step is saved as it is, and the station says what it still needs.</summary>
    public async Task<bool> LeaveAsync()
    {
        IsBusy = true;
        try
        {
            return await SaveStepAsync();
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnStepChanged(SetupStep value)
    {
        foreach (SetupStepRow row in Steps)
        {
            row.IsCurrent = row.Step == value;
        }

        switch (value)
        {
            case SetupStep.Station:
                ListSharedGaps();
                break;
            case SetupStep.Products:
                ReadList();
                break;
            case SetupStep.Printer or SetupStep.TestLabel or SetupStep.Pin:
                // Made from what is saved, after a step before may have changed the station.
                Settings = _session.Config is null ? null : new SettingsViewModel(_session);
                if (Settings is not null && value is not SetupStep.Printer)
                {
                    // How many printers there are is the printer step's; these pages say what they did.
                    Settings.Status = string.Empty;
                }

                break;
        }
    }

    private void ListSteps()
    {
        Steps.Clear();
        int number = 1;
        foreach ((SetupStep step, string title) in AllSteps.Where(s => !IsFollowing || s.Step is not (SetupStep.Products or SetupStep.Values)))
        {
            Steps.Add(new SetupStepRow(step, number++, title) { IsCurrent = step == Step });
        }

        // A step this computer no longer answers, such as the products once it follows a shared setup.
        if (!Steps.Any(s => s.Step == Step))
        {
            Step = SetupStep.Station;
        }

        foreach (string p in new[] { nameof(StepHeading), nameof(IsFirst), nameof(CanGoBack), nameof(IsLast), nameof(NextText) })
        {
            OnPropertyChanged(p);
        }
    }

    private void ListSharedGaps()
    {
        SharedGaps.Clear();
        if (IsFollowing)
        {
            foreach (SetupGap gap in _session.SetupGaps.Where(g => g.Step is SetupStep.Products or SetupStep.Values))
            {
                SharedGaps.Add($"{gap.Message} It is set where the shared setup is published, on a Design screen that publishes it.");
            }
        }
    }

    /// <summary>Saves what this step answers; false, with <see cref="Problem"/> set, when it could not be saved.</summary>
    private async Task<bool> SaveStepAsync()
    {
        switch (Step)
        {
            case SetupStep.Station:
                if (!await SaveDesignerAsync())
                {
                    return false;
                }

                // Which station this computer is belongs to the computer: its settings.
                if (Designer.SelectedStation is { } chosen)
                {
                    LocalSettings local = LocalSettings.Load(_session.LocalSettingsPath, out _);
                    if (!string.Equals(local.Station, chosen.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        local.Station = chosen.Id;
                        return Saved(() => _session.SaveLocal(local));
                    }
                }

                _session.Load(refresh: false);
                return true;

            case SetupStep.Products or SetupStep.Values:
                if (!await SaveDesignerAsync())
                {
                    return false;
                }

                _session.Load(refresh: false);
                return true;

            case SetupStep.Printer or SetupStep.TestLabel or SetupStep.Pin when Settings is { } settings:
                if (!settings.TrySave())
                {
                    Problem = settings.Status;
                    return false;
                }

                return true;

            default:
                return true;
        }
    }

    private async Task<bool> SaveDesignerAsync()
    {
        if (!Designer.IsDirty)
        {
            return true;
        }

        await Designer.SaveCommand.ExecuteAsync(null);
        if (Designer.IsDirty)
        {
            Problem = Designer.Status;
            return false;
        }

        return true;
    }

    private bool Saved(Action save)
    {
        try
        {
            save();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Problem = $"Not saved: {ex.Message}";
            return false;
        }
    }

    /// <summary>What still stops this step being answered, read from the files just saved; null when nothing does.</summary>
    private string? StepProblem()
    {
        if (LoadProblem() is { } load)
        {
            return load;
        }

        if (Step == SetupStep.Station)
        {
            ListSharedGaps();
        }

        if (Step == SetupStep.Products && ListUnread)
        {
            return $"No products could be read from the list. {ListSummary}";
        }

        string[] gaps = [.. _session.SetupGaps.Where(g => g.Step == Step).Select(g => g.Message)];
        return gaps.Length == 0 ? null : string.Join(" ", gaps);
    }

    /// <summary>Why the setup could not be loaded at all, as the station screen would say it; null when it was.</summary>
    private string? LoadProblem() =>
        _session.Config is null
            ? string.Join(" ", _session.Issues.Where(i => i.Severity == IssueSeverity.Error).Select(i => $"{i.Where}: {i.Message}"))
            : null;
}
