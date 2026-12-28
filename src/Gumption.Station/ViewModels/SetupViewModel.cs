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

/// <summary>One of what a computer can be for (D45), as the setup's first step offers it.</summary>
public sealed record UseChoice(ComputerUse Use, string Title, string Help)
{
    /// <summary>What the list shows, and so what UI Automation, and a screen reader, names the choice.</summary>
    public override string ToString() => $"{Title}. {Help}";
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
        (SetupStep.Use, "What this computer is for"),
        (SetupStep.Source, "Where the setup comes from"),
        (SetupStep.Station, "Which station this is"),
        (SetupStep.Products, "The station's products"),
        (SetupStep.Values, "What the labels say"),
        (SetupStep.Printer, "The printer"),
        (SetupStep.TestLabel, "A test label"),
        (SetupStep.Pin, "A settings PIN"),
    ];

    private readonly LabelSession _session;

    /// <summary>What this computer is for, or null while nobody has said: asked, with nothing chosen for them.</summary>
    private ComputerUse? _use;

    public SetupViewModel(LabelSession session, DesignerViewModel designer)
    {
        _session = session;
        Designer = designer;

        // Opened on this computer's station, when it has one, and naming it as who published.
        Designer.Start(session.Station is { } station ? new DesignContext(station.Id, [], null, null) : null);
        Designer.CanChangeList = !IsFollowing;
        _use = _session.Local.Use ?? (_session.Ready || _session.Local.Station is not null ? ComputerUse.Print : null);
        Step = SetupStep.Use;
        ListSteps();
        Problem = LoadProblem();
    }

    /// <summary>The site's working copy, as the Design screen edits it: the stations, their products and values.</summary>
    public DesignerViewModel Designer { get; }

    /// <summary>This computer's settings, for the printer, test label and PIN steps; made again on each, from what is saved.</summary>
    [ObservableProperty]
    public partial SettingsViewModel? Settings { get; set; }

    /// <summary>
    /// The steps this computer answers. One following a shared setup skips the values, which
    /// are the shared setup's, and the products too, unless its station reads a database whose
    /// user this computer keeps the password of. One for designing (D45) is no station, so it is
    /// asked only where the designs come from, its printer for test prints, and a PIN.
    /// </summary>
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

    /// <summary>
    /// Whether the station this computer follows reads a database as a user named in its
    /// connection, whose password each computer keeps: the products step asks for it.
    /// </summary>
    private bool FollowedListNeedsPassword =>
        Designer.SelectedStation?.Products is { Kind: ProductSourceKind.Odbc, Odbc: { } database } && OdbcChecks.NamesUser(database.Connection);

    /// <summary>Whether this computer has a setup of its own, so it can add a station here.</summary>
    public bool CanAddStation => !IsFollowing;

    // ---- step 1: what this computer is for (D45) ----

    public IReadOnlyList<UseChoice> Uses { get; } =
    [
        new(ComputerUse.Print, "Print labels", "Gumption opens on the station screen: pick a product, say how many, and print."),
        new(ComputerUse.Design, "Design labels", "Gumption opens on the Design screen: make and change the labels that stations print. It prints test labels only."),
    ];

    public UseChoice? SelectedUse
    {
        get => Uses.FirstOrDefault(u => u.Use == _use);
        set
        {
            if (value is null || value.Use == _use)
            {
                return;
            }

            _use = value.Use;
            Problem = null;
            ListSteps();
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsForDesigning));
            OnPropertyChanged(nameof(Heading));
            OnPropertyChanged(nameof(PrinterHelp));
        }
    }

    public bool IsForDesigning => _use == ComputerUse.Design;

    /// <summary>What the setup calls what it sets up.</summary>
    public string Heading => IsForDesigning ? "Set up this computer" : "Set up this station";

    public string PrinterHelp => IsForDesigning
        ? "The printer the Design screen's Test print uses. It can be left as it is: with no printer chosen, a test print is written as a picture instead."
        : "The label printer this computer prints on. With none yet, choose Pictures under How to print: Gumption then writes a picture of each label instead, and the station says it is not printing.";

    // ---- step 2: where the setup comes from ----

    public string SourceText => SharedSiteViewModel.Describe(_session);

    /// <summary>After the Sharing screen saved: the setup it named is loaded, and the working copy is opened again from it.</summary>
    public async Task SourceChangedAsync()
    {
        IsBusy = true;
        try
        {
            await LoadAsync(refresh: true);
        }
        finally
        {
            IsBusy = false;
        }

        Designer.Reload();
        Designer.CanChangeList = !IsFollowing;
        ListSteps();
        OnPropertyChanged(nameof(SourceText));
        OnPropertyChanged(nameof(IsFollowing));
        OnPropertyChanged(nameof(CanAddStation));
        Problem = LoadProblem();
    }

    // ---- step 3: which station ----

    /// <summary>The name for a new station, typed before it is added, since its id is made from it.</summary>
    [ObservableProperty]
    public partial string NewStationName { get; set; } = string.Empty;

    [RelayCommand]
    private void AddStation()
    {
        if (string.IsNullOrWhiteSpace(NewStationName))
        {
            Problem = null;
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

    // ---- step 4: products ----

    // The products step is the Design screen's product list panel (ProductListPanel), on
    // Designer: the same panel as Stations, so the two never ask differently.

    // ---- moving between steps ----

    private bool CanMove() => !IsBusy;

    /// <summary>Saves this step, checks it against the files, and goes on; on the last, finishes.</summary>
    [RelayCommand(CanExecute = nameof(CanMove))]
    private async Task NextAsync()
    {
        Problem = null; // The same one found again is then a change, which a screen reader says again (D60).
        IsBusy = true;
        try
        {
            if (!await SaveStepAsync())
            {
                return;
            }

            if (Step == SetupStep.Products)
            {
                // Whether it can be read is what this step asks, so not before that is known.
                await WaitAsync(Designer.ListBeingRead, "Reading the product list...");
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

    private bool Asks(SetupStep step) => step switch
    {
        SetupStep.Station or SetupStep.TestLabel => !IsForDesigning,
        SetupStep.Values => !IsForDesigning && !IsFollowing,
        SetupStep.Products => !IsForDesigning && (!IsFollowing || FollowedListNeedsPassword),
        _ => true,
    };

    private void ListSteps()
    {
        Steps.Clear();
        int number = 1;
        foreach ((SetupStep step, string title) in AllSteps.Where(s => Asks(s.Step)))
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
            case SetupStep.Use:
                LocalSettings computer = LocalSettings.Load(_session.LocalSettingsPath, out _);
                if (_use is null || computer.Use == _use)
                {
                    return true;
                }

                computer.Use = _use;
                if (!Saved(() => _session.SaveLocal(computer)))
                {
                    return false;
                }

                await LoadAsync();
                return true;

            case SetupStep.Station:
                if (!await SaveDesignerAsync())
                {
                    return false;
                }

                // Which station this computer is belongs to the computer: its settings, which the
                // products step's panel then reads for this computer's own file and password.
                if (Designer.SelectedStation is { } chosen)
                {
                    LocalSettings local = LocalSettings.Load(_session.LocalSettingsPath, out _);
                    if (local.SetUpAgain is true || !string.Equals(local.Station, chosen.Id, StringComparison.OrdinalIgnoreCase))
                    {
                        local.Station = chosen.Id;
                        local.SetUpAgain = null; // What it is for, where its setup comes from and which station it is have been asked.
                        if (!Saved(() => _session.SaveLocal(local)))
                        {
                            return false;
                        }

                        await LoadAsync();
                        Designer.LocalSettingsChanged();
                        ListSteps();
                        return true;
                    }
                }

                await LoadAsync();
                ListSteps();
                return true;

            case SetupStep.Products or SetupStep.Values:
                if (!await SaveDesignerAsync())
                {
                    return false;
                }

                await LoadAsync();
                return true;

            case SetupStep.Printer or SetupStep.TestLabel or SetupStep.Pin when Settings is { } settings:
                if (!settings.TrySave())
                {
                    Problem = settings.Status;
                    return false;
                }

                await LoadAsync();
                return true;

            default:
                return true;
        }
    }

    private async Task<bool> SaveDesignerAsync()
    {
        if (!Designer.IsDirty && !Designer.HasLocalChanges)
        {
            return true;
        }

        await Designer.SaveCommand.ExecuteAsync(null);
        if (Designer.IsDirty || Designer.HasLocalChanges)
        {
            Problem = Designer.Status;
            return false;
        }

        return true;
    }

    /// <summary>Says what the setup waits for, while a database or a share is slow to answer (D46).</summary>
    [ObservableProperty]
    public partial string? Waiting { get; set; }

    /// <summary>Load the station with what was just saved, away from the screen.</summary>
    private Task LoadAsync(bool refresh = false) => WaitAsync(_session.LoadAsync(refresh), "Reading the setup and the product list...");

    /// <summary>Wait for <paramref name="read"/>, saying what for once it takes a moment.</summary>
    private async Task WaitAsync(Task read, string what)
    {
        if (await Task.WhenAny(read, Task.Delay(MainViewModel.LoadingShownAfter)) != read)
        {
            Problem = null;
            Waiting = what;
        }

        try
        {
            await read;
        }
        finally
        {
            Waiting = null;
        }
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
        // Before anything of the site is needed: one that cannot be loaded is the next step's,
        // where Sharing can put it right.
        if (Step == SetupStep.Use)
        {
            return _use is null ? "Choose what this computer is for." : null;
        }

        if (LoadProblem() is { } load)
        {
            return load;
        }

        if (Step == SetupStep.Station)
        {
            ListSharedGaps();
        }

        if (Step == SetupStep.Products && Designer.ListUnread)
        {
            return $"No products could be read from the list. {Designer.ListSummary}";
        }

        // What a station cannot print without does not stop a computer that is not one (D45).
        if (IsForDesigning)
        {
            return null;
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
