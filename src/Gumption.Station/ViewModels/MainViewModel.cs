using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Gumption.Station.Services;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Sharing;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>A product in the picker, with its preflight result against its own template.</summary>
public sealed partial class ProductRow(Product product) : ObservableObject
{
    public Product Product { get; private set; } = product;

    /// <summary>The same row with the product as it was just read, not checked yet.</summary>
    internal ProductRow Renewed(Product read)
    {
        Product = read;
        Status = OnUsualDesign = null;
        OnPropertyChanged(string.Empty); // All of them.
        return this;
    }

    public string Code => Product.Code;

    public string Name => Product.Name;

    /// <summary>Its weight or its count, which tells it from another size of the same (D74).</summary>
    public string Size => Product.Size;

    private IReadOnlyList<string> _chosen = [];

    /// <summary>What else the list shows of it, such as a color: what the station has every list show (D75), and then what was chosen here (D76).</summary>
    public string Also => string.Join(", ", new[] { Product.Also, ShownFields.Of(Product, _chosen) }.Where(s => s.Length > 0));

    /// <summary>All the row shows besides its name, its item number and its price.</summary>
    private string Detail => string.Join(", ", new[] { Size, Also }.Where(s => s.Length > 0));

    /// <summary>Has it show <paramref name="columns"/> as well, chosen at this computer.</summary>
    internal void Show(IReadOnlyList<string> columns)
    {
        if (!_chosen.SequenceEqual(columns))
        {
            _chosen = columns;
            OnPropertyChanged(string.Empty); // All of them.
        }
    }

    /// <summary>What messages, and the run, call it: what was chosen for this list alone is not in it.</summary>
    public string NameInFull => Product.NameInFull;

    /// <summary>What the row says it is, for a screen reader.</summary>
    public string NameInList => ProductSize.After(Name, Detail);

    public string PriceText => Money(Product.Price);

    internal static string Money(string price) =>
        decimal.TryParse(price, NumberStyles.Number, CultureInfo.InvariantCulture, out decimal p)
            ? p.ToString("$0.00", CultureInfo.InvariantCulture)
            : string.Empty;

    /// <summary>What was found of it on its usual design; null until it is checked.</summary>
    internal PreflightStatus? OnUsualDesign { get; set; }

    /// <summary>What its mark says: of the label that picking it brings up, which may be on another design (D78).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StatusText))]
    public partial PreflightStatus? Status { get; set; }

    /// <summary>What the row's mark means, for a screen reader, which cannot see it.</summary>
    public string StatusText => Status switch
    {
        PreflightStatus.Ok => "Prints",
        PreflightStatus.Review => "Prints, with something to check",
        PreflightStatus.Blocked => "Cannot print",
        _ => "Not checked yet",
    };

    /// <summary>How many labels of it the run prints (D52); null when it is not ticked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsTicked))]
    [NotifyPropertyChangedFor(nameof(ToPrintText))]
    public partial int? ToPrint { get; set; }

    public bool IsTicked => ToPrint is not null;

    public string ToPrintText => ToPrint is { } labels ? $"x {labels.ToString(CultureInfo.InvariantCulture)}" : string.Empty;

    /// <summary>
    /// Whether <paramref name="search"/> finds it: by the start of its item number, or with
    /// every word of it in the name, the size or what else the list shows, so that
    /// <c>almonds 14</c> finds the 14 oz of them. A number alone is an item number, or in the name, and no size: typed for item
    /// 14, it would bring everything of 14 oz with it.
    /// </summary>
    public bool Matches(string search) =>
        Code.StartsWith(search, StringComparison.OrdinalIgnoreCase) ||
        Name.Contains(search, StringComparison.OrdinalIgnoreCase) ||
        (!search.All(char.IsAsciiDigit) && search.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .All(word => Name.Contains(word, StringComparison.OrdinalIgnoreCase) || ProductSize.Has(Detail, word)));

    /// <summary>What a screen reader, or UI automation, calls the row.</summary>
    public override string ToString() => $"{Code} {NameInList}";
}

/// <summary>
/// The station screen: pick a product, check the preview, enter a quantity, print.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    public const int MaxQuantity = 999;

    private readonly LabelSession _session;
    private readonly ILogger<MainViewModel> _logger;
    private readonly Dictionary<string, ImageSource?> _backgrounds = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Windows.Threading.DispatcherTimer _siteCheck = new();
    private readonly System.Windows.Threading.DispatcherTimer _sourcesCheck = new();
    private List<ProductRow> _all = [];
    private int _previewVersion;
    private bool _checkingSite;
    private DateTimeOffset? _siteAsked;
    private bool _siteWaits;
    private Task _sourcesChecked = Task.CompletedTask;

    public MainViewModel(LabelSession session, ILogger<MainViewModel> logger)
    {
        _session = session;
        _logger = logger;
        _siteCheck.Tick += async (_, _) => await CheckSiteAsync();
        _sourcesCheck.Tick += async (_, _) => await CheckSourcesAsync();
        _dayCheck.Tick += (_, _) => CheckDay();
        _ordersCheck.Tick += async (_, _) => await CheckOrdersAsync();
    }

    /// <summary>Whether this station follows a shared site (D8).</summary>
    [ObservableProperty]
    public partial bool IsFollowing { get; set; }

    /// <summary>Who published the designs this station prints, and how current its copy is.</summary>
    [ObservableProperty]
    public partial string SiteStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool SiteNeedsAttention { get; set; }

    /// <summary>
    /// That this computer cannot sign in to its station's database, and what to do about it;
    /// empty when it can, or when the database is only out of reach, which passes by itself.
    /// It stays on the screen, since the status bar's words go with the next print (D61).
    /// </summary>
    [ObservableProperty]
    public partial string SignInProblem { get; set; } = string.Empty;

    /// <summary>Where its password is entered, as the button beside it (D65).</summary>
    [ObservableProperty]
    public partial LoadFix? SignInFix { get; set; }

    /// <summary>
    /// Between prints, check the shared site for a newer publish, and load what this machine
    /// has installed if the station is not printing from it, whoever installed it: this
    /// check, the check at loading that finished late, or a Design screen that published.
    /// Past the site's limit for an unconfirmed copy, labels are held, as at a start. A check
    /// never interrupts a print: what one finds with a print under way is loaded as it ends.
    /// </summary>
    internal async Task CheckSiteAsync()
    {
        if (_session.Following is not { } follower || _checkingSite || IsBusy || _session.IsLoading)
        {
            return;
        }

        _checkingSite = true;
        _siteAsked = _session.Clock.GetUtcNow();
        try
        {
            FollowResult result;
            try
            {
                result = await Task.Run(() => follower.RefreshAsync());
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Shared site check failed");
                result = new FollowResult(FollowOutcome.Unreachable, null, ex.Message);
            }

            _logger.LogInformation("Shared site {Location}: {Outcome} {Problem}", follower.Location, result.Outcome, result.Problem);
            await TakeSiteAsync(follower);
        }
        finally
        {
            _checkingSite = false;
        }
    }

    /// <summary>
    /// Print from the copy this computer has installed, if the station is not already, and
    /// say how current it is. With a print under way it waits for that to end (D64).
    /// </summary>
    private async Task TakeSiteAsync(SiteFollower follower)
    {
        _siteWaits = IsBusy;
        if (IsBusy || _session.IsLoading)
        {
            return;
        }

        string? installed = follower.InstalledConfig;
        bool otherCopy = installed is not null && !string.Equals(installed, _session.ConfigPath, StringComparison.OrdinalIgnoreCase);

        // Not ready with a copy to load, as under a hold: loading it again is local, and is
        // how the station notices the hold has lifted.
        if (otherCopy || (!_session.Ready && installed is not null))
        {
            await LoadBetweenPrintsAsync();
            _siteWaits = IsBusy; // A print begun meanwhile kept what was read out.
        }
        else if (_session.Config is { } config)
        {
            (string status, bool attention, string? hold) = LabelSession.DescribeSite(follower, config.SiteCopy, _session.Clock.GetUtcNow());
            if (hold is not null)
            {
                await LoadBetweenPrintsAsync();
                return;
            }

            SiteStatus = status;
            SiteNeedsAttention = attention;
        }
    }

    /// <summary>
    /// How long after one check picking a product starts another: the shortest a site can set
    /// <see cref="SiteCopySpec.CheckMinutes"/> to, so a busy counter asks no more often than
    /// a site could have it ask.
    /// </summary>
    internal static readonly TimeSpan PickChecksAfter = TimeSpan.FromMinutes(1);

    /// <summary>
    /// Someone is about to print, so look for newer designs now rather than when the next
    /// check is due (D64). Nothing waits for it: the label is shown, and prints, from the
    /// copy here until something newer has been read.
    /// </summary>
    private void CheckSiteForPick()
    {
        if (_siteAsked is not { } asked || _session.Clock.GetUtcNow() - asked >= PickChecksAfter)
        {
            _ = CheckSiteAsync();
        }
    }

    public ObservableCollection<ProductRow> VisibleProducts { get; } = [];

    public ObservableCollection<TemplateSpec> Templates { get; } = [];

    /// <summary>Why the selected label cannot print, zone by zone: what is wrong, and then what staff have yet to enter.</summary>
    public ObservableCollection<string> Problems { get; } = [];

    /// <summary>
    /// What the note under the label is (D53, D63): why the label will not print, what it
    /// waits for, or what is worth a look in one that prints. One of them at a time, the one
    /// to act on first.
    /// </summary>
    [ObservableProperty]
    public partial NoticeKind NoteKind { get; set; }

    /// <summary>How the note begins, which says whether the label prints.</summary>
    [ObservableProperty]
    public partial string NoteOpening { get; set; } = string.Empty;

    /// <summary>The note in full: each finding, with its rule and what to do.</summary>
    public ObservableCollection<string> NoteLines { get; } = [];

    /// <summary>The rest of the note in brief, for the few lines there are beside a label.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NoteText))]
    public partial string NoteBrief { get; set; } = string.Empty;

    /// <summary>The note in brief, whole.</summary>
    public string NoteText => NoteBrief.Length == 0 ? string.Empty : $"{NoteOpening} {NoteBrief}";

    /// <summary>The note as a screen reader says it (D55, D59): once for each label, though the next has the same.</summary>
    [ObservableProperty]
    public partial string NoteSaid { get; set; } = string.Empty;

    /// <summary>Whether the note is shown in full: a tap on it says so, until another label is shown.</summary>
    [ObservableProperty]
    public partial bool ShowsWholeNote { get; set; }

    public ObservableCollection<string> LoadErrors { get; } = [];

    [ObservableProperty]
    public partial string StationTitle { get; set; } = "Gumption";

    [ObservableProperty]
    public partial string SinkDescription { get; set; } = "Not read yet";

    /// <summary>The site's logo, from its branding; null shows none.</summary>
    [ObservableProperty]
    public partial ImageSource? Logo { get; set; }

    /// <summary>Whose logo it is, for a screen reader.</summary>
    [ObservableProperty]
    public partial string LogoName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsTestSink { get; set; }

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    /// <summary>How many products the search found, which a screen reader says once the typing stops (D59).</summary>
    [ObservableProperty]
    public partial string FoundText { get; set; } = string.Empty;

    /// <summary>Said in the empty list's place when the search finds nothing; empty when it finds something.</summary>
    [ObservableProperty]
    public partial string NothingFound { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ProductRow? SelectedProduct { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(UsualDesignText))]
    [NotifyPropertyChangedFor(nameof(DesignHelp))]
    public partial TemplateSpec? SelectedTemplate { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand))]
    public partial string Quantity { get; set; } = "1";

    [ObservableProperty]
    public partial ImageSource? Preview { get; set; }

    /// <summary>The words on that label, for a screen reader (D55).</summary>
    [ObservableProperty]
    public partial string PreviewText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ImageSource? PreviewBackground { get; set; }

    /// <summary>The selected design's stock, in DIU, so the preview keeps any label's proportions.</summary>
    [ObservableProperty]
    public partial double PreviewWidth { get; set; } = 288;

    [ObservableProperty]
    public partial double PreviewHeight { get; set; } = 510;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand))]
    public partial bool LabelPrintable { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand))]
    [NotifyCanExecuteChangedFor(nameof(CloseGumptionCommand))]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial bool HasLoadErrors { get; set; }

    /// <summary>Whether the station needs its guided setup before it prints (D15): shown in place of the products, the preview and Print.</summary>
    [ObservableProperty]
    public partial bool NeedsSetup { get; set; }

    /// <summary>What the setup has yet to answer, one line each.</summary>
    public ObservableCollection<string> SetupGaps { get; } = [];

    [ObservableProperty]
    public partial bool ShowKeyboard { get; set; }

    /// <summary>
    /// Whether the menu is open (D15): a panel over the left of the screen, its full
    /// height, of what is done to the station rather than at it.
    /// </summary>
    [ObservableProperty]
    public partial bool IsMenuOpen { get; set; }

    /// <summary>Close Gumption, from the menu: the window closes, which ends the program.</summary>
    public event EventHandler? CloseRequested;

    [ObservableProperty]
    public partial string StatusMessage { get; set; } = string.Empty;

    /// <summary>That the products are being checked; empty once <see cref="StatusCounts"/> says what was found.</summary>
    [ObservableProperty]
    public partial string PreflightSummary { get; set; } = string.Empty;

    /// <summary>How many products have each mark, beside the mark: the key to the list's.</summary>
    public ObservableCollection<StatusCount> StatusCounts { get; } = [];

    /// <summary>The heading over what stops the station printing: errors in the configuration, or labels held.</summary>
    [ObservableProperty]
    public partial string LoadErrorTitle { get; set; } = string.Empty;

    /// <summary>The screens where it can be put right, each a button under what is wrong (D65).</summary>
    public ObservableCollection<LoadFix> LoadFixes { get; } = [];

    /// <summary>Whether this computer's own settings could not be read, nor the copy kept of them (D62).</summary>
    [ObservableProperty]
    public partial bool SettingsLost { get; set; }

    /// <summary>Whether they can be begun again: not while another program holds the file, which may be sound.</summary>
    [ObservableProperty]
    public partial bool CanStartSettingsAgain { get; set; }

    /// <summary>
    /// Between prints, read the item list and the facts again
    /// (<see cref="OfflineSpec.CheckMinutes"/>). What is unchanged is confirmed current. The
    /// station loads again when either changed, went away or came back, and once either has
    /// gone unconfirmed past the site's limit, which holds every label. Like the site check,
    /// it never interrupts a print: one that finds a print begun leaves the reload to the next.
    /// </summary>
    internal Task CheckSourcesAsync() =>
        !_session.Ready || !_sourcesChecked.IsCompleted || IsBusy || _session.IsLoading ? Task.CompletedTask : _sourcesChecked = ReadSourcesAsync();

    private async Task ReadSourcesAsync()
    {
        // A load reads both, so a change in the items needs no check of the facts.
        bool reload = Reloads(await _session.CheckItemsAsync());
        if (IsBusy)
        {
            return;
        }

        if (!reload)
        {
            reload = Reloads(await _session.CheckFactsAsync());
            if (IsBusy)
            {
                return;
            }
        }

        if (reload || _session.HoldNow(_session.Clock.GetUtcNow()) is not null)
        {
            await LoadBetweenPrintsAsync();
        }

        ShowAge(); // It grows while nothing else changes.
    }

    /// <summary>What to say of how old the product list and the facts are (D86); empty while there is nothing to.</summary>
    [ObservableProperty]
    public partial string AgeNote { get; set; } = string.Empty;

    /// <summary>Whether no label prints for it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AgeMark))]
    public partial bool AgeHolds { get; set; }

    /// <summary>The mark beside it: a product's that stops, or that is to review.</summary>
    public PreflightStatus AgeMark => AgeHolds ? PreflightStatus.Blocked : PreflightStatus.Review;

    private void ShowAge()
    {
        (IReadOnlyList<string> said, AgeHolds) = _session.AgeNotes(_session.Clock.GetUtcNow());
        AgeNote = string.Join(" ", said);
    }

    private static bool Reloads(SourceCheck check) => check is SourceCheck.Changed or SourceCheck.Unreachable or SourceCheck.NotTaken;

    // No parameter: one would make ReloadCommand an AsyncRelayCommand<bool>, which the
    // buttons, binding no parameter, could never run.
    [RelayCommand]
    private Task ReloadAsync() => LoadAsync();

    /// <summary>How long a load may take before the screen says what it waits for: most are over sooner, and would only flash it.</summary>
    internal static readonly TimeSpan LoadingShownAfter = TimeSpan.FromMilliseconds(500);

    private int _loadsWaited;

    /// <summary>
    /// Load everything again because someone asked for it, or opened Gumption (D46). The
    /// window answers meanwhile, but nothing prints: what is on screen is about to be
    /// replaced, perhaps because this computer's printer or station was just changed.
    /// </summary>
    /// <param name="refresh">False when the shared site was just checked.</param>
    public async Task LoadAsync(bool refresh = true)
    {
        _loadsWaited++;
        IsLoading = true;
        _siteAsked = refresh ? _session.Clock.GetUtcNow() : _siteAsked;
        try
        {
            Task load = _session.LoadAsync(refresh);
            if (await Task.WhenAny(load, Task.Delay(LoadingShownAfter)) != load)
            {
                ShowsLoading = true;
            }

            await load;
        }
        finally
        {
            if (--_loadsWaited == 0)
            {
                IsLoading = false;
                ShowsLoading = false;
            }
        }

        ShowSession();
    }

    /// <summary>
    /// Load again because a check found a change: the station prints from what it has until
    /// that is read, and keeps it if a print began meanwhile. What staff have picked and
    /// entered stays (D64).
    /// </summary>
    private async Task LoadBetweenPrintsAsync()
    {
        if (await _session.LoadUnlessAsync(() => IsBusy))
        {
            ShowSession(keepsPick: true);
        }
    }

    /// <summary>Whether a load someone waits for is being read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsLoaded))]
    [NotifyCanExecuteChangedFor(nameof(PrintCommand))]
    public partial bool IsLoading { get; set; }

    /// <summary>What the menu opens is of the station as loaded, so it waits while that is read.</summary>
    public bool IsLoaded => !IsLoading;

    /// <summary>Whether the screen says it is reading, in place of the products and the preview.</summary>
    [ObservableProperty]
    public partial bool ShowsLoading { get; set; }

    /// <summary>Show whatever the session holds now -- after a reload, or after settings were saved.</summary>
    public void ShowSession() => ShowSession(keepsPick: false);

    private void ShowSession(bool keepsPick)
    {
        Pick? pick = keepsPick ? Picked() : null;
        _shown = null; // What is on the screen is about to be emptied, and the run is not.
        LoadErrors.Clear();
        foreach (ConfigIssue issue in _session.Issues.Where(i => i.Severity == IssueSeverity.Error))
        {
            LoadErrors.Add($"{issue.Where}: {issue.Message}");
        }

        // A hold is not a fault in the configuration, and is not called one.
        if (_session.Held is { } held)
        {
            LoadErrors.Add(char.ToUpperInvariant(held[0]) + held[1..]);
        }

        (SettingsLost, CanStartSettingsAgain) = _session.Settings;
        LoadErrorTitle = CanStartSettingsAgain ? "This computer's settings are lost. Nothing can print until it is set up again."
            : SettingsLost ? "This computer's settings cannot be opened. Nothing can print until they can."
            : _session.Held is not null
            ? "Labels are held: this computer cannot confirm its designs are current."
            : _session.Unread is { } unread ? $"The {unread} cannot be read. Nothing can print until it can."
            : "The configuration has errors. Nothing can print until they are fixed.";
        HasLoadErrors = !_session.Ready && !_session.NeedsSetup;
        LoadFixes.Clear();
        foreach (LoadFix fix in LoadFix.For(_session))
        {
            LoadFixes.Add(fix);
        }

        // Not a fault, so not among the errors: what the guided setup has yet to answer (D15).
        SetupGaps.Clear();
        foreach (SetupGap gap in _session.SetupGaps)
        {
            SetupGaps.Add(gap.Message);
        }

        NeedsSetup = _session.NeedsSetup;
        _all = keepsPick ? RowsRenewed() : [.. _session.Products.Select(p => new ProductRow(p))];
        _swapping = pick is not null;
        Templates.Clear();

        IsFollowing = _session.Following is not null;
        SiteStatus = _session.SiteStatus;
        SiteNeedsAttention = _session.SiteNeedsAttention;
        SignInProblem = _session is { ItemsSignIn: { } signIn, ItemsConfirmed: { } asOf }
            ? $"{DatabaseSignInException.Say(signIn)}. Products and prices are as of {asOf.ToLocalTime():d MMM HH:mm}."
            : string.Empty;
        SignInFix = LoadFix.ForSignIn(_session);
        ShowAge();
        _siteCheck.Stop();
        _sourcesCheck.Stop();
        _dayCheck.Stop();
        _ordersCheck.Stop();
        ShowOrders(null);
        if (_session.Following is not null)
        {
            // With no copy to print from, look again every minute rather than wait.
            _siteCheck.Interval = TimeSpan.FromMinutes(_session.Config?.SiteCopy.CheckMinutes ?? 1);
            _siteCheck.Start();
        }

        if (!_session.Ready)
        {
            StationTitle = _session.Held is not null ? "Gumption: labels held"
                : _session.NeedsSetup ? "Gumption: not set up yet"
                : CanStartSettingsAgain ? "Gumption: settings lost"
                : SettingsLost ? "Gumption: settings not opened"
                : _session.Unread is { } missing ? $"Gumption: {missing} not read"
                : "Gumption: configuration needs attention";
            SinkDescription = SettingsLost || _session.Unread is not null ? string.Empty // What is wrong names its own files.
                : _session.Held is not null && _session.Following is { } following
                ? $"Designs from {following.Location}"
                : _session.ConfigPath;
            VisibleProducts.Clear();
            ShowsColumns = false;
            _swapping = false;
            NothingFound = string.Empty;
            StatusMessage = _session.Held is not null ? "Nothing prints: see above"
                : _session.NeedsSetup ? "Nothing prints until the station is set up"
                : "Nothing loaded: see above";
            PreflightSummary = string.Empty;
            StatusCounts.Clear();
            return;
        }

        foreach (TemplateSpec t in _session.Config!.Templates)
        {
            Templates.Add(t);
        }

        if (_session.ItemsConfirmed is not null || _session.FactsConfirmed is not null)
        {
            _sourcesCheck.Interval = TimeSpan.FromMinutes(_session.Station!.Products.Offline.CheckMinutes);
            _sourcesCheck.Start();
        }

        // A list read again in the middle of a batch does not change the day the batch is dated.
        ShowPackDays(Today == _today ? _batchDay : null);
        _dayCheck.Start();

        KeepRun();
        if (_session.Orders is not null)
        {
            _ordersCheck.Start();
            _ = CheckOrdersAsync();
        }

        ApplyBranding(_session.Config!);
        StationTitle = $"{_session.Config!.Branding?.Name ?? "Gumption"}: {_session.Station!.Name}";
        SinkDescription = _session.Sink!.Description;
        IsTestSink = !_session.Sink.IsLive;
        int warnings = _session.Issues.Count(i => i.Severity == IssueSeverity.Warning) + _session.DataProblems.Count;
        string copies = string.Concat(
            _session.ItemsFromCopy && SignInProblem.Length == 0 && _session.ItemsConfirmed is { } items ? $"; items from this station's copy, confirmed {OfflineAge(items)} ago" : string.Empty,
            _session.FactsFromCopy && _session.FactsConfirmed is { } facts ? $"; facts from this station's copy, {(_session.FactsMade is null ? $"confirmed {OfflineAge(facts)} ago" : $"{OfflineAge(facts)} old")}" : string.Empty);
        if (!keepsPick || StatusMessage != _printSaid) // What became of a print is not talked over by a load nobody asked for.
        {
            StatusMessage = _session.RouteWarnings.Count > 0
                ? $"Printer: {_session.RouteWarnings[0]}"
                : $"{_all.Count} products loaded{copies}" + (_session.SettingsNote is { } note ? $"; {note}" : string.Empty) + (warnings > 0 ? $", {Counted.Of(warnings, "warning")} in the preflight tool" : string.Empty);
        }

        TakeColumns();
        ApplyFilter();
        _swapping = false;
        if (keepsPick)
        {
            Keep(pick);
        }

        _stationShown = _session.Station.Id;
        _ = RunPreflightAsync();
    }

    private async Task RunPreflightAsync()
    {
        LabelConfig config = _session.Config!;
        StationProfile station = _session.Station!;
        List<ProductRow> rows = _all;
        PreflightSummary = "Checking every product...";
        StatusCounts.Clear();
        _checked = null;
        _onOthers = [];

        IReadOnlyList<PreflightRow> results = await Task.Run(() => Preflight.Run(config, station, rows.Select(r => r.Product)));

        if (!ReferenceEquals(rows, _all))
        {
            return; // reloaded meanwhile
        }

        for (int i = 0; i < rows.Count; i++)
        {
            rows[i].Status = rows[i].OnUsualDesign = results[i].Status;
        }

        _checked = rows;
        PreflightSummary = string.Empty;
        ShowMarks();
    }

    partial void OnSearchTextChanged(string value)
    {
        ApplyFilter();
        string search = value.Trim();

        // The search is in it, so that a letter which leaves as many is answered too.
        FoundText = search.Length == 0 ? $"All {Counted.Of(_all.Count, "product")}"
            : NothingFound.Length > 0 ? NothingFound
            : $"{VisibleProducts.Count} of {Counted.Of(_all.Count, "product")} for \"{search}\"";
    }

    // A print is the only thing that makes the station busy.
    partial void OnIsBusyChanged(bool value)
    {
        _session.Printing = value;
        if (!value && _siteWaits && _session.Following is { } follower)
        {
            _ = TakeSiteAsync(follower);
        }
    }

    private bool _filtering;

    private void ApplyFilter()
    {
        string search = SearchText.Trim();
        ProductRow? keep = SelectedProduct;
        _filtering = true;
        ProductRow[] found = [.. _all.Where(r => r.Matches(search))];
        if (!VisibleProducts.SequenceEqual(found)) // Left alone otherwise: emptied, the list would lose its place and the keyboard's.
        {
            VisibleProducts.Clear();
            foreach (ProductRow row in found)
            {
                VisibleProducts.Add(row);
            }
        }

        NothingFound = search.Length > 0 && VisibleProducts.Count == 0 ? $"No product matches \"{search}\"." : string.Empty;
        SelectedProduct = keep is not null && VisibleProducts.Contains(keep) ? keep : null;
        _filtering = false;
        if (SelectedProduct != keep)
        {
            OnSelectedProductChanged(SelectedProduct);
        }
    }

    partial void OnSelectedProductChanged(ProductRow? value)
    {
        if (_filtering)
        {
            return; // Emptied, the list on the screen chooses nothing for a moment. A product still in it keeps its quantity, lot and label (D59).
        }

        if (value is not null)
        {
            ShowsColumns = false; // Its label is what is wanted next.
            CheckSiteForPick();
        }

        UsualDesign = value is not null && _session.Ready ? TemplateSelection.For(_session.Config!, _session.Station!, value.Product) : null;

        _shown = null;
        NoteSaid = string.Empty; // Said again for the next product, though its note is the same.
        ShowsWholeNote = false;
        if (!_filling)
        {
            KeepBatchDay();
            if (value is { IsTicked: true } && _session.Ready)
            {
                RunLine line = Run.Last(l => l.Code == value.Code);
                if (ShowLine(line))
                {
                    return;
                }

                StatusMessage = $"{value.NameInFull} cannot print as it was ticked: {line.Problem}. Untick it, then tick it again to print it as shown here";
            }
        }

        Quantity = "1";
        _untyped = true;
        ClearEntries(); // One product's lot is not another's.
        if (value is not null && _session.Ready)
        {
            TemplateSpec template = TemplateSelection.For(_session.Config!, _session.Station!, value.Product);
            if (!ReferenceEquals(SelectedTemplate, template))
            {
                SelectedTemplate = template; // refreshes the preview
                return;
            }
        }

        RefreshPreview();
    }

    partial void OnSelectedTemplateChanged(TemplateSpec? value)
    {
        if (!_swapping)
        {
            RefreshPreview();
        }
    }

    /// <summary>The drawing of the label on screen that is under way; a finished one when there is none.</summary>
    public Task PreviewBeingDrawn { get; private set; } = Task.CompletedTask;

    private void RefreshPreview() => PreviewBeingDrawn = DrawPreviewAsync();

    private async Task DrawPreviewAsync()
    {
        int version = ++_previewVersion;
        LabelRender? before = _keptPick;
        _keptPick = _drawn = null;
        Problems.Clear();
        LabelPrintable = false;
        ShowQuestions();
        KeepShown();
        ShowMarks();

        if (SelectedProduct is not { } row || SelectedTemplate is not { } template || !_session.Ready)
        {
            Preview = null;
            PreviewText = string.Empty;
            PreviewBackground = null;
            ShowNote(NoticeKind.None, []); // Otherwise left until the new one is known, or the label would jump at every key.
            return;
        }

        PreviewBackground = Background(template);
        PreviewWidth = template.Stock.Width.ToDiu().Value;
        PreviewHeight = template.Stock.Height.ToDiu().Value;
        StationProfile station = _session.Station!;
        LabelRenderer renderer = _session.Renderer!;

        DateTime packed = PackDate;
        DateOnly today = Today;
        Dictionary<string, string> answers = Answers();
        LabelNumber? number = Numbers() is { } numbers ? numbers.Count > 0 ? numbers[0] : new LabelNumber(1, Math.Max(1, ParsedQuantity)) : null;

        IReadOnlyList<string> waiting = CounterQuestions.Waiting(Entries.Select(e => e.Question), answers, Math.Max(1, ParsedQuantity));
        LabelConfig config = _session.Config!;
        (LabelRender render, string? passed, IReadOnlyList<string> checks) = await Task.Run(() =>
        {
            LabelRender r = renderer.Render(station, template, row.Product, packed, answers: answers, number: number);
            bool own = ReferenceEquals(template, TemplateSelection.For(config, station, row.Product));
            return (r, BestByDate.Passed(station, template, r.Product, packed, today, answers), Preflight.Findings(r, own));
        });
        SayIfChanged(row, before, render); // Whatever was typed since: this is drawn from what was there before.
        if (version != _previewVersion)
        {
            return;
        }

        _drawn = render;
        Preview = render.Bitmap?.ToBitmapSource(render.Dpi, Colors.Transparent);
        PreviewText = $"Label preview: {render.Words}";
        foreach (string hold in render.Holds.Where(h => !waiting.Contains(h)))
        {
            Problems.Add(hold);
        }

        foreach (ZoneOutcome problem in render.Problems.Where(p => !waiting.Contains(p.Detail)))
        {
            Problems.Add($"{problem.ZoneId}: {problem.Detail}");
        }

        if (passed is not null)
        {
            Problems.Add(passed);
        }

        // Only what the label prints is waited for, and once, however many of its elements print it.
        bool wrong = Problems.Count > 0;
        foreach (string answer in waiting.Where(w => render.Problems.Any(p => p.Detail == w) || render.Holds.Contains(w)))
        {
            Problems.Add(answer);
        }

        bool choose = Entries.Any(e => e.MustChoose && e.IsMissing);
        if (choose)
        {
            Problems.Add($"{LabelNumbers.Question.Label}: enter which of the {Quantity} to print again, such as 7 or 7-12");
        }

        LabelPrintable = render.Printable && passed is null && !choose;
        // What stops a label is what to act on first, and the rest would bury it.
        ShowNote(LabelPrintable ? NoticeKind.Caution : wrong ? NoticeKind.Problem : NoticeKind.Waiting, LabelPrintable ? checks : [.. Problems]);
        if (_shown is { } line)
        {
            line.Problem = LabelPrintable ? null : Problems.FirstOrDefault();
        }
    }

    private void ShowNote(NoticeKind kind, IReadOnlyList<string> lines)
    {
        if (lines.Count == 0)
        {
            kind = NoticeKind.None;
        }

        if (kind != NoteKind || !NoteLines.SequenceEqual(lines))
        {
            ShowsWholeNote &= kind == NoteKind;
            NoteLines.Clear();
            foreach (string line in lines)
            {
                NoteLines.Add(line);
            }

            NoteOpening = kind switch
            {
                NoticeKind.Problem => "Will not print:",
                NoticeKind.Waiting => "Not ready to print:",
                NoticeKind.Caution => "Prints, but:",
                _ => string.Empty,
            };
            NoteBrief = string.Join("; ", lines.Select(Brief));
            NoteKind = kind;
        }

        NoteSaid = NoteText;
    }

    /// <summary>A line of the note in brief, with the name of what staff are asked for whole: "Net weight (lb)" is one.</summary>
    private string Brief(string line) =>
        Entries.Select(e => e.Question.Label).FirstOrDefault(label => line.StartsWith(label, StringComparison.Ordinal)) is { } asked
            ? asked + Preflight.Brief(line[asked.Length..])
            : Preflight.Brief(line);

    [RelayCommand]
    private void ToggleNote() => ShowsWholeNote = !ShowsWholeNote;

    private string OfflineAge(DateTimeOffset confirmed) => OfflineCopies.Age(_session.Clock.GetUtcNow() - confirmed);

    /// <summary>
    /// A site's name, logo and accent colour: configuration, never part of the program. A
    /// logo that cannot be read, or an accent that is not a colour, leaves Gumption's own;
    /// the configuration's warnings say which.
    /// </summary>
    private void ApplyBranding(LabelConfig config)
    {
        LogoName = config.Branding?.Name is { Length: > 0 } business ? $"{business} logo" : "Logo";
        Logo = config.Branding?.Logo is { } logo
            ? ImageFile.TryLoad(config.ResolvePath(logo), out _)
            : null;

        Palette.Accent = BrandingSpec.TryParseAccent(config.Branding?.Accent, out Color colour) ? colour : null;
    }

    private ImageSource? Background(TemplateSpec template)
    {
        if (template.EffectivePreviewBackground is not { } art)
        {
            return null;
        }

        string path = _session.Config!.ResolvePath(art);
        if (!_backgrounds.TryGetValue(path, out ImageSource? image))
        {
            // Preview only, so decoded small. One that cannot be read shows plain stock; the
            // configuration's warnings say why.
            image = ImageFile.TryLoad(path, out _, decodePixelWidth: 600);
            _backgrounds[path] = image;
        }

        return image;
    }

    // ---- quantity keypad ----

    /// <summary>Whether the quantity is one the screen put there: the first digit typed then replaces it, so that 1, 2 is 12 and not 112.</summary>
    private bool _untyped = true;

    [RelayCommand]
    private void Digit(string digit)
    {
        if (KeyWeight(w => (w * 10) + int.Parse(digit, CultureInfo.InvariantCulture)))
        {
            return;
        }

        string next = _untyped || Quantity == "0" ? digit : Quantity + digit;
        if (int.TryParse(next, NumberStyles.None, CultureInfo.InvariantCulture, out int n) && n <= MostAtOnce)
        {
            Quantity = n.ToString(CultureInfo.InvariantCulture);
            _untyped = false;
        }
    }

    [RelayCommand]
    private void Backspace()
    {
        if (!KeyWeight(w => w / 10))
        {
            Quantity = Quantity.Length > 1 ? Quantity[..^1] : "0";
            _untyped = false;
        }
    }

    [RelayCommand]
    private void ClearQuantity()
    {
        if (!KeyWeight(_ => 0))
        {
            Quantity = "0";
        }
    }

    [RelayCommand]
    private void Increment() => Quantity = Math.Min(MostAtOnce, ParsedQuantity + 1).ToString(CultureInfo.InvariantCulture);

    [RelayCommand]
    private void Decrement() => Quantity = Math.Max(1, ParsedQuantity - 1).ToString(CultureInfo.InvariantCulture);

    private int ParsedQuantity =>
        int.TryParse(Quantity, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;

    // ---- the menu ----

    [RelayCommand]
    private void ToggleMenu() => IsMenuOpen = !IsMenuOpen;

    /// <summary>
    /// Not while a print is under way: closing would end it part sent, as an update waits
    /// for it to finish (D11). The menu's entry is greyed until the print is done.
    /// </summary>
    private bool CanCloseGumption() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanCloseGumption))]
    private void CloseGumption()
    {
        IsMenuOpen = false;
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    // ---- on-screen keyboard, for the search and what a design asks ----

    [RelayCommand]
    private void ToggleKeyboard() => ShowKeyboard = !ShowKeyboard;

    [RelayCommand]
    private void Key(string key)
    {
        if (_typingInto is { } entry)
        {
            entry.Text += key;
        }
        else
        {
            SearchText += key;
        }
    }

    [RelayCommand]
    private void KeyBackspace()
    {
        if (_typingInto is { } entry)
        {
            entry.Text = entry.Text.Length > 0 ? entry.Text[..^1] : string.Empty;
        }
        else
        {
            SearchText = SearchText.Length > 0 ? SearchText[..^1] : string.Empty;
        }
    }

    [RelayCommand]
    private void ClearSearch() => SearchText = string.Empty;

    // ---- print ----

    private bool CanPrint() => !HasRun && !IsBusy && !IsLoading && LabelPrintable && ParsedQuantity is >= 1 and <= MaxQuantity;

    [RelayCommand(CanExecute = nameof(CanPrint))]
    private async Task PrintAsync()
    {
        if (SelectedProduct is not { } row || SelectedTemplate is not { } template || !_session.Ready || HasRun)
        {
            return;
        }

        // A copy that passed the site's limit while the station ran holds labels as it
        // would at a start: loading again shows why, and lifts the hold once reconnected.
        if (_session.HoldNow(_session.Clock.GetUtcNow()) is not null)
        {
            await LoadAsync(refresh: false);
            return;
        }

        // The day turned since the label was shown, and took the day chosen for it: what would
        // print is not what is on the screen, so it is shown before it can be printed.
        if (!CheckDay())
        {
            StatusMessage = $"NOT PRINTED: {char.ToLowerInvariant(StatusMessage[0])}{StatusMessage[1..]}. Check the label, and press Print again";
            return;
        }

        int quantity = ParsedQuantity;
        PackDay? day = SelectedPackDay;
        DateTime packed = PackDate;
        DateOnly today = Today;
        Dictionary<string, string> answers = Answers();
        IsBusy = true;
        StatusMessage = $"Printing {Numbers()?.Count ?? quantity} x {row.NameInFull}...";
        try
        {
            PrintOutcome outcome = await SendAsync(row.Product, template, packed, today, answers, quantity);
            string dated = day is { IsToday: false } ? $", packed {day.Day}" : string.Empty;
            if (outcome.Ok)
            {
                ClearNumbers();
            }

            string next = outcome.Ok && ClearWeight() ? ". Weigh the next package" : string.Empty;
            StatusMessage = outcome.Ok ? $"{row.NameInFull}{dated}: {outcome.Message}{next}" : $"NOT PRINTED: {outcome.Message}";
        }
        finally
        {
            _printSaid = StatusMessage;
            IsBusy = false;
        }
    }

    /// <summary>One product's labels, drawn, checked, sent to the printer and logged: what Print does, and a run (D28) does for each of its products.</summary>
    /// <param name="tried">Whether each label was tried just before, as a run's are, so that a large numbered set is not tried twice.</param>
    private async Task<PrintOutcome> SendAsync(Product product, TemplateSpec template, DateTime packed, DateOnly today, IReadOnlyDictionary<string, string> answers, int quantity, bool tried = false)
    {
        StationProfile station = _session.Station!;
        LabelRenderer renderer = _session.Renderer!;
        ILabelSink sink = _session.Sink!;
        try
        {
            if (LabelNumbers.Print(template))
            {
                return await SendNumberedAsync(product, template, packed, today, answers, quantity, tried);
            }

            (LabelRender render, PrintOutcome outcome) = await Task.Run(() =>
            {
                LabelRender r = renderer.Render(station, template, product, packed, answers: answers);
                if ((r.WhyNotPrintable ?? BestByDate.Passed(station, template, r.Product, packed, today, answers)) is { } why)
                {
                    // The preview said printable; data or configuration changed since. Never print it.
                    return (r, new PrintOutcome(false, $"this label can no longer be printed ({why}); nothing was printed"));
                }

                return (r, sink.Print(r, quantity));
            });

            return Logged(render, quantity, outcome, answers);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Print failed for {Code}", product.Code);
            return new PrintOutcome(false, ex.Message);
        }
    }

    /// <summary>Labels that say which of the set they are (D41): every one is checked before the first is sent, and the log keeps which printed.</summary>
    private async Task<PrintOutcome> SendNumberedAsync(Product product, TemplateSpec template, DateTime packed, DateOnly today, IReadOnlyDictionary<string, string> answers, int quantity, bool tried)
    {
        StationProfile station = _session.Station!;
        LabelRenderer renderer = _session.Renderer!;
        ILabelSink sink = _session.Sink!;
        IReadOnlyList<LabelNumber> numbers = LabelNumbers.Chosen(answers, quantity, out string? problem);
        if (problem is not null)
        {
            return new PrintOutcome(false, problem);
        }

        (LabelRender first, PrintOutcome outcome) = await Task.Run(() =>
        {
            LabelRender Draw(LabelNumber n)
            {
                LabelRender label = renderer.Render(station, template, product, packed, answers: answers, number: n);
                return label.WhyNotPrintable is { } not ? throw new InvalidOperationException($"label {n.Number} of {n.Count} can no longer be printed ({not}); see which came out") : label;
            }

            LabelRender one = renderer.Render(station, template, product, packed, rasterize: false, answers: answers, number: numbers[0]);
            return (tried ? null : WhyNotPrint(renderer, station, template, product, packed, today, answers, quantity)) is { } why
                ? (one, new PrintOutcome(false, $"this label can no longer be printed ({why}); nothing was printed"))
                : (one, sink.Print(numbers.Select(Draw), numbers.Count));
        });
        return Logged(first, numbers.Count, outcome, new Dictionary<string, string>(answers, StringComparer.OrdinalIgnoreCase)
        {
            [LabelNumbers.Question.Label] = LabelNumbers.Written(numbers),
        });
    }

    /// <summary>Why a product's labels cannot print, or null. Each of a numbered set is tried: 10 may not fit where 9 does.</summary>
    private static string? WhyNotPrint(LabelRenderer renderer, StationProfile station, TemplateSpec template, Product product, DateTime packed, DateOnly today, IReadOnlyDictionary<string, string> answers, int quantity)
    {
        IEnumerable<LabelNumber?> labels = [null];
        if (LabelNumbers.Print(template))
        {
            labels = LabelNumbers.Chosen(answers, quantity, out string? problem).Select(n => (LabelNumber?)n);
            if (problem is not null)
            {
                return problem;
            }
        }

        return labels.Select(n => renderer.Render(station, template, product, packed, rasterize: false, answers: answers, number: n).WhyNotPrintable).FirstOrDefault(why => why is not null)
            ?? BestByDate.Passed(station, template, product, packed, today, answers);
    }

    /// <summary>Puts what was sent in Gumption's log and the print log.</summary>
    private PrintOutcome Logged(LabelRender label, int quantity, PrintOutcome outcome, IReadOnlyDictionary<string, string> entered)
    {
        _logger.LogInformation("Print {Code} x{Quantity}, packed {Packed:yyyy-MM-dd}: {Ok} {Message}", label.Product.Code, quantity, label.PackDate, outcome.Ok, outcome.Message);
        try
        {
            _session.Log?.Append(label.Station, label, quantity, outcome, entered);
            return outcome;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // What was printed was printed: saying otherwise would have it printed twice.
            _logger.LogError(ex, "Print log not written for {Code}", label.Product.Code);
            return outcome with { Message = $"{outcome.Message} (not written to the print log: {ex.Message})" };
        }
    }
}
