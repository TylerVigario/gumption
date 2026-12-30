using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Sharing;
using Gumption.Station.Services;
using Gumption.Typography;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gumption.Station.ViewModels;

/// <summary>
/// Where the Design screen was opened from at the counter: the station's products, as
/// already loaded (and so available offline), and the design and product on screen.
/// </summary>
public sealed record DesignContext(string StationId, IReadOnlyList<Product> Products, string? TemplateId, string? ProductCode);

/// <summary>A kind of barcode, by the name people call it.</summary>
public sealed record SymbologyChoice(BarcodeSymbology Symbology, string Name)
{
    public override string ToString() => Name;
}

/// <summary>
/// The Design screen: stocks and templates, the elements of the selected template, a live
/// preview rendered exactly as a station would print it, validation as you go, a
/// preflight of every product against the design, and a test print on this machine's
/// printer.
/// </summary>
public sealed partial class DesignerViewModel : ObservableObject
{
    private static readonly string[] KnownFields =
    [
        "{name}", "{price:0.00}", "TOTAL ${totalPrice}", "{weight}", "{ingredients}", "{allergens}", "{warnings}", "{itemNumber}", "{barcodeDigits}", "{gs1Text}",
        "{packDate:yyjjj}", "{packDate:MM/dd/yy}", "BEST if Used by {bestBy:MM/dd/yy}", "USE by {bestBy:MM/dd/yy}", "{bestBy:MM/dd/yy}", "Lot {ask:Lot code}", "Box {labelNumber} of {labelCount}", "{station.packagedAt}", "{station.facilityStatement}",
    ];

    private readonly ILogger<DesignerViewModel> _logger;
    private readonly LabelAppOptions _options;
    private readonly TimeProvider _clock;
    private readonly DispatcherTimer _refresh;
    private readonly HashSet<object> _dirty = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Each design as Save would have written it when it was opened or last saved. A design
    /// is unsaved only while Save would write something else: tapping an element or a
    /// field, or a change undone by hand, leaves nothing to save.
    /// </summary>
    private readonly Dictionary<object, string> _saved = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _pendingDeletes = [];
    private readonly Dictionary<string, IReadOnlyList<Product>> _products = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Each item list read, or why it could not be, by where it is read from
    /// (<see cref="ListKey"/>): the preview and the column choices read a list once, and a
    /// database that does not answer is waited for once, until Reload or Test.
    /// </summary>
    private readonly Dictionary<string, (ItemList? List, Exception? Failed)> _lists = new(StringComparer.Ordinal);

    /// <summary>Why a station's products could not be read, by its id, while the preview shows a made-up one in their place.</summary>
    private readonly Dictionary<string, string> _productsFailed = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource?> _art = new(StringComparer.OrdinalIgnoreCase);
    private LocalSettings _local = new();
    private string? _settingsNote;
    private DesignContext? _context;
    private bool _loading;

    public DesignerViewModel(IOptions<LabelAppOptions> options, ILogger<DesignerViewModel> logger, TimeProvider clock)
    {
        _logger = logger;
        _clock = clock;
        _options = options.Value;
        _refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _refresh.Tick += (_, _) =>
        {
            _refresh.Stop();
            Refresh();
        };
        SelectedSection = Sections[0];
    }

    /// <summary>Raised when the label's size on the canvas changes, so the view can fit it to the window.</summary>
    public event EventHandler? CanvasResized;

    /// <summary>Asked before discarding unsaved work. The window supplies the dialog.</summary>
    public Func<string, bool> Confirm { get; set; } = _ => true;

    /// <summary>
    /// A question with two named answers, true for the first. The window supplies the
    /// dialog; with none, the answer is the second, the one that changes nothing elsewhere.
    /// </summary>
    public Func<string, string, string, bool> Choose { get; set; } = (_, _, _) => false;

    /// <summary>The shared site this machine follows and the working copy being edited, when it follows one (D8).</summary>
    private (SiteFollower Follower, SiteWork Work, WorkStatus Status)? _shared;

    /// <summary>What Save does here: publish to a shared site, or save on this computer. Shown under the Design screen's header.</summary>
    [ObservableProperty]
    public partial string SiteNote { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsPublishing { get; set; }

    /// <summary>Whether this machine follows a shared site, so Save publishes.</summary>
    [ObservableProperty]
    public partial bool IsShared { get; set; }

    public LabelConfig? Config { get; private set; }

    public string ConfigPath { get; private set; } = string.Empty;

    public ObservableCollection<TemplateSpec> Templates { get; } = [];

    public ObservableCollection<StockSpec> Stocks { get; } = [];

    public ObservableCollection<ZoneViewModel> Zones { get; } = [];

    public ObservableCollection<StationProfile> Stations { get; } = [];

    public ObservableCollection<Product> Products { get; } = [];

    public ObservableCollection<string> Issues { get; } = [];

    /// <summary>The element chosen from <see cref="PreflightRooms"/>, shown with the product that needs the most room in it.</summary>
    [ObservableProperty]
    public partial ElementRoom? ShownRoom { get; set; }

    /// <summary>What the last check of every product found, by reason (D58).</summary>
    public ObservableCollection<ReasonRow> PreflightReasons { get; } = [];

    /// <summary>How much room the elements need for the products of the last check (D67).</summary>
    public ObservableCollection<ElementRoom> PreflightRooms { get; } = [];

    // ---- choices for the property panel ----

    /// <summary>The elements this screen makes, by the names it shows them by.</summary>
    public static IReadOnlyList<Choice<ZoneType>> ZoneTypes { get; } =
    [
        new(ZoneType.Text, "Text"),
        new(ZoneType.Image, "Image"),
        new(ZoneType.Barcode, "Barcode"),
        new(ZoneType.Box, "Box"),
        new(ZoneType.NutritionFacts, "Nutrition Facts"),
    ];

    /// <summary>The graphics a Nutrition Facts panel may be drawn with (D22), none chosen for it.</summary>
    public static IReadOnlyList<Choice<string>> PanelGraphicsChoices { get; } = [new(PanelGraphicsNames.AppendixB, "Appendix B to Part 101")];

    public static IReadOnlyList<HorizontalAlign> Aligns { get; } = Enum.GetValues<HorizontalAlign>();

    public static IReadOnlyList<VerticalAlign> VAligns { get; } = Enum.GetValues<VerticalAlign>();

    public static IReadOnlyList<ImageStretch> Stretches { get; } = Enum.GetValues<ImageStretch>();

    public static IReadOnlyList<SymbologyChoice> Symbologies { get; } = [.. Enum.GetValues<BarcodeSymbology>().Select(s => new SymbologyChoice(s, BarcodeNames.Of(s)))];

    public static IReadOnlyList<int> Rotations { get; } = [0, 90, 270];

    public static IReadOnlyList<string> Weights { get; } = ["Light", "Normal", "Medium", "SemiBold", "Bold", "ExtraBold", "Black"];

    public static IReadOnlyList<string> FontStretches { get; } =
        ["UltraCondensed", "ExtraCondensed", "Condensed", "SemiCondensed", "Normal", "SemiExpanded", "Expanded"];

    public static IReadOnlyList<string> FontFamilies { get; } =
        [.. Fonts.SystemFontFamilies.Select(f => f.Source).Order(StringComparer.OrdinalIgnoreCase)];

    /// <summary>Where a face's font comes from, Windows' last: the others are the same on every computer (D16, D49).</summary>
    public static IReadOnlyList<Choice<FontSource>> FontSources { get; } =
        [new(FontSource.Gumption, "Gumption"), new(FontSource.Site, "This setup"), new(FontSource.Windows, "Windows")];

    public IReadOnlyList<string> Fields => KnownFields;

    // ---- state ----

    [ObservableProperty]
    public partial TemplateSpec? SelectedTemplate { get; set; }

    [ObservableProperty]
    public partial StockSpec? SelectedStock { get; set; }

    [ObservableProperty]
    public partial ZoneViewModel? SelectedZone { get; set; }

    /// <summary>The station the preview is for: its products, its values and its printer's dpi.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TestPrintNote))]
    public partial StationProfile? SelectedStation { get; set; }

    [ObservableProperty]
    public partial Product? SelectedProduct { get; set; }

    [ObservableProperty]
    public partial double Zoom { get; set; } = 1.4;

    [ObservableProperty]
    public partial ImageSource? Preview { get; set; }

    /// <summary>The words on that label, for a screen reader (D55).</summary>
    [ObservableProperty]
    public partial string PreviewText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ImageSource? Artwork { get; set; }

    [ObservableProperty]
    public partial double CanvasWidth { get; set; } = 288;

    [ObservableProperty]
    public partial double CanvasHeight { get; set; } = 288;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Title))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    public partial bool IsDirty { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RenderSummary { get; set; } = string.Empty;

    /// <summary>Whether the label in the preview would print: no element refused.</summary>
    [ObservableProperty]
    public partial bool RenderOk { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(TestPrintCommand))]
    public partial bool IsPrinting { get; set; }

    /// <summary>Whether anything was saved since the screen opened, so the station knows to reload.</summary>
    public bool SavedAny { get; private set; }

    public bool HasSelectedZone => SelectedZone is not null;

    [ObservableProperty]
    public partial string PreflightSummary { get; set; } = string.Empty;

    /// <summary>Says that what was checked has been changed since, so what was found may no longer be so.</summary>
    [ObservableProperty]
    public partial string PreflightNote { get; set; } = string.Empty;

    /// <summary>The design, its stock and the station as they were checked, as written; null while nothing is checked.</summary>
    private string? _checked;

    /// <summary>What a station would refuse to load the chosen design or its stock for, as last looked at.</summary>
    private readonly List<ConfigIssue> _errors = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunPreflightCommand))]
    public partial bool IsPreflightRunning { get; set; }

    [ObservableProperty]
    public partial bool ShowOutlines { get; set; } = true;

    [ObservableProperty]
    public partial string? StockError { get; set; }

    /// <summary>The window's title: the Design screen, as the guides and the station call it, and the file it edits.</summary>
    public string Title => $"Gumption: Design screen ({Path.GetFileName(ConfigPath)}){(IsDirty ? " *" : string.Empty)}";

    /// <summary>
    /// Which stations print the selected design, so whoever saves it knows whose labels
    /// change: every station reading this configuration prints the saved version once it
    /// reloads.
    /// </summary>
    public string SaveScope
    {
        get
        {
            if (Config is null || SelectedTemplate is not { } t)
            {
                return string.Empty;
            }

            string[] users = StationsUsing(t.Id);
            string printedBy = users.Length == 0 ? "No station prints this design yet." : $"Printed by {string.Join(", ", users)}.";
            return _shared is { } shared
                ? $"{printedBy} Publish sends it to every station that follows {shared.Follower.Location}."
                : $"{printedBy} Save changes the designs in {Config.DesignFolderPath}; a station using another copy is not changed.";
        }
    }

    /// <summary>
    /// Said under the preview's station while it is another one: Test print is always this
    /// machine's station, with its printer and its values, whichever station the preview is
    /// for. Only the product comes from the preview.
    /// </summary>
    public string? TestPrintNote =>
        SelectedStation is { } previewed && ThisStation() is { } own && !own.Id.Equals(previewed.Id, StringComparison.OrdinalIgnoreCase)
            ? $"Test print uses {own.Name}, this machine's station."
            : null;

    /// <summary>
    /// This machine's station as it prints: the configuration's, with this machine's own
    /// settings applied, which may name another printer, dpi or items file.
    /// </summary>
    private StationProfile? ThisStation() => Config is null ? null : _local.Apply(Config, _options.Station);

    /// <summary>
    /// A station as it prints. This machine's takes its own settings; another station's
    /// are on that computer, so it is as the configuration has it.
    /// </summary>
    private StationProfile AsPrinted(StationProfile station) =>
        ThisStation() is { } own && own.Id.Equals(station.Id, StringComparison.OrdinalIgnoreCase) ? own : station;

    /// <summary>Whether <paramref name="station"/> is the one this computer prints as.</summary>
    private bool IsThisStation(StationProfile station) =>
        ThisStation() is { } own && own.Id.Equals(station.Id, StringComparison.OrdinalIgnoreCase);

    private string[] StationsUsing(string templateId) =>
    [
        .. Config!.Stations
            .Where(s => s.Template.Equals(templateId, StringComparison.OrdinalIgnoreCase) || s.TemplateCodes.ContainsValue(templateId))
            .Select(s => s.Name),
    ];

    // ---- loading ----

    /// <summary>Load the configuration and show it, opened from the counter (with a context) or alone at a desk.</summary>
    public void Start(DesignContext? context)
    {
        _context = context;
        Reload();
    }

    /// <summary>
    /// Whether the Design screen is the program here, with no station screen under it
    /// (<c>--design</c>, or a computer for designing, D45). A station checks its shared site
    /// as it runs; here this screen does, each time it reads the designs.
    /// </summary>
    public bool IsAlone { get; private set; }

    /// <summary>
    /// Open as the program's only screen, on the designs this computer has.
    /// <see cref="FetchAtStartAsync"/> then brings those published last.
    /// </summary>
    public void StartAlone()
    {
        IsAlone = true;
        _publishedAsked = _clock.GetUtcNow(); // The fetch that follows asks.
        Start(null);
    }

    /// <summary>
    /// Fetch what was published last and open it, once the screen is up. A change made here
    /// before it came is kept, and Reload opens the newer designs when it is saved or let go.
    /// </summary>
    public async Task FetchAtStartAsync()
    {
        if (!Fetches)
        {
            return;
        }

        string? notFetched = await FetchPublishedAsync();
        if (IsDirty)
        {
            Status = "Not opened again, since something was changed here first: Reload opens what was published last.";
            return;
        }

        Open(notFetched, _settingsNote); // Said a moment ago, as the screen came up.
    }

    /// <summary>Whether this screen asks a shared site for what was published last, as no station here does.</summary>
    private bool Fetches => IsAlone && string.IsNullOrWhiteSpace(_options.Config) && _local.Shared is not null;

    /// <summary>Read everything again after the guided setup, whatever was unsaved having been given up before it opened.</summary>
    public void Reopen()
    {
        IsDirty = false;
        _localEdited = false;
        NewDatabasePassword = string.Empty; // The setup asks for it too.
        Reload();
    }

    /// <summary>Why Gumption cannot close to install an update now, in a sentence; null when it can.</summary>
    public string? KeepsOpen =>
        IsDirty || _localEdited ? "There are changes not yet saved. Save or undo them, then install: installing closes Gumption."
        : NewDatabasePassword.Length > 0 ? "The database password typed on Stations is not kept yet. Keep it there, then install: installing closes Gumption."
        : IsPrinting ? "Gumption is printing. Install once the print has finished."
        : IsPublishing ? "Gumption is publishing. Install once it has finished."
        : null;

    /// <summary>
    /// Fetch what was published last, waiting no longer than a station does as it loads.
    /// What stopped it, or null: the copy already here is opened then, and the screen says so.
    /// </summary>
    private async Task<string?> FetchPublishedAsync()
    {
        _local = LocalSettings.Load(_options.SettingsPath, out _);
        if (!Fetches || _local.Shared is not { } shared)
        {
            return null;
        }

        Status = $"Checking {shared.Read.Location} for what was published last...";
        _publishedAsked = _clock.GetUtcNow();
        var follower = new SiteFollower(Path.GetDirectoryName(_options.SettingsPath)!, shared.Read, clock: _clock);
        FollowResult? result = await Task.Run(() => LabelSession.Refresh(follower, TimeSpan.FromSeconds(15)));
        _logger.LogInformation("Shared site {Location}: {Outcome} {Problem}", shared.Read.Location, result?.Outcome.ToString() ?? "still checking", result?.Problem);
        return result switch
        {
            null => "it has not answered yet",
            { Outcome: FollowOutcome.Installed or FollowOutcome.Current } => null,
            _ => result.Problem ?? "it has nothing newer to give",
        };
    }

    /// <summary>
    /// What Reload does: where this screen is the program, it fetches what was published last
    /// first, away from the screen. What is changed here meanwhile is asked about like any
    /// other change.
    /// </summary>
    [RelayCommand]
    public async Task ReloadAsync()
    {
        if (!MayDiscard())
        {
            return;
        }

        IsDirty = false;
        _localEdited = false;
        string? notFetched = await FetchPublishedAsync();
        if (MayDiscard())
        {
            Open(notFetched);
        }
    }

    /// <summary>Read everything again as it is on this computer, without asking a shared site for anything newer.</summary>
    public void Reload()
    {
        if (MayDiscard())
        {
            Open(notFetched: null);
        }
    }

    private bool MayDiscard() => !(IsDirty || _localEdited) || Confirm("Discard unsaved changes and reload from disk?");

    /// <param name="notFetched">Why what was published last could not be asked for, or null.</param>
    /// <param name="settingsNote">What an opening just before this one found to say of this computer's settings, to be said again.</param>
    private void Open(string? notFetched, string? settingsNote = null)
    {

        // What was on screen, so a reload comes back to it.
        string? keepTemplate = SelectedTemplate?.Id ?? _context?.TemplateId;
        string? keepStation = SelectedStation?.Id ?? _context?.StationId;
        string? keepProduct = _productWanted ?? SelectedProduct?.Code ?? _context?.ProductCode;

        _loading = true;
        try
        {
            _local = LabelSession.ReadLocal(_options.SettingsPath, _logger, out string? note);
            _settingsNote = note ?? settingsNote;
            _localEdited = false; // What is typed as the database password stays: it is this computer's, and nothing read again is.
            string machineFolder = Path.GetDirectoryName(_options.SettingsPath)!;
            ConfigLocation where = LabelSession.Locate(_options.Config, _local, machineFolder);
            ConfigPath = where.Path;
            _shared = null;
            ForgetNewer();
            SiteNote = string.Empty;
            if (where is { Following: { } follower, Problem: null })
            {
                // A shared site is edited in this machine's working copy, and Save publishes it.
                var work = new SiteWork(follower.SharedFolder);
                WorkStatus status = work.Prepare(follower.State.Installed!, follower.InstalledFolder!);
                _shared = (follower, work, status);
                ConfigPath = work.ConfigPath;
                SiteNote = status switch
                {
                    { HasChanges: true, Behind: true } => $"This computer has changes not yet published, made before the latest publish to {follower.Location}. Publish asks whose to keep.",
                    { HasChanges: true } => $"This computer has changes not yet published to {follower.Location}. Publish sends them.",
                    _ => $"Editing the shared setup at {follower.Location}. Publish sends what you change to every station that follows it.",
                };
                if (notFetched is not null)
                {
                    SiteNote += $" Whether anything newer is published could not be checked: {notFetched.TrimEnd('.')}. Reload tries again.";
                }
            }

            IsShared = _shared is not null;
            LoadResult result = _local.Fault is { Lost: true } ? new LoadResult(null, []) : ConfigLoader.Load(ConfigPath, _shared is null ? null : machineFolder);
            Config = result.Config;

            _dirty.Clear();
            _saved.Clear();
            _pendingDeletes.Clear();
            _inConfigFile.Clear();
            _deletedStations.Clear();
            _products.Clear();
            ForgetReads();
            _art.Clear();

            // At the counter the station's products are already loaded, and may have come
            // from its offline copy: use them rather than reading the source again.
            if (_context is { Products.Count: > 0 })
            {
                _products[_context.StationId] = _context.Products;
            }
            Templates.Clear();
            Stocks.Clear();
            Stations.Clear();
            ForgetStatuses();
            Zones.Clear();
            ForgetPreflight();

            if (Config is null)
            {
                Issues.Clear();
                if (where.Problem is { } problem)
                {
                    Issues.Add(problem);
                    if (_local.Fault is { Lost: true } lost)
                    {
                        Issues.Add($"{lost.Why}.");
                        Issues.Add($"{lost.Copy}.");
                    }
                }

                foreach (ConfigIssue issue in result.Issues)
                {
                    Issues.Add(issue.ToString());
                }

                Status = _local.Fault is not { Lost: true } fault ? $"Could not load {ConfigPath}"
                    : fault.Damaged ? "This computer's settings are lost, so it does not know which designs to open. Set up asks for them again."
                    : "This computer's settings could not be opened, so it does not know which designs to open. Reload tries again.";
                return;
            }

            if (Config.DesignFolder is null)
            {
                Status = "This configuration has no designFolder; designs cannot be saved until it has one.";
            }

            foreach (StockSpec s in Config.Stocks)
            {
                Stocks.Add(s);
                _saved[s] = Written(s);
            }

            foreach (TemplateSpec t in Config.Templates)
            {
                Templates.Add(t);
                _saved[t] = Written(t);
            }

            foreach (StationProfile s in Config.Stations)
            {
                Stations.Add(s);
                _saved[s] = Written(s);
                if (s.SourceFile is null)
                {
                    _inConfigFile.Add(s);
                }
            }

            // The preview starts as this machine's station, so it shows what this machine prints.
            string? machine = keepStation ?? _options.Station ?? _local.Station ?? Config.DefaultStation;
            SelectedStation = Stations.FirstOrDefault(s => s.Id.Equals(machine, StringComparison.OrdinalIgnoreCase)) ?? Stations.FirstOrDefault();
            // The design on screen, or opened alone, the one that station prints.
            string? design = keepTemplate ?? SelectedStation?.Template;
            SelectedTemplate = Templates.FirstOrDefault(t => t.Id.Equals(design, StringComparison.OrdinalIgnoreCase)) ?? Templates.FirstOrDefault();
            SelectedStock = SelectedTemplate?.Stock is { IsMissing: false } stock ? stock : Stocks.FirstOrDefault();
            if (Products.FirstOrDefault(p => p.Code.Equals(keepProduct, StringComparison.OrdinalIgnoreCase)) is { } product)
            {
                SelectedProduct = product;
            }
            else if (IsReadingProducts)
            {
                _productWanted = keepProduct;
            }

            IsDirty = false;
            Status = $"Loaded {Counted.Of(Templates.Count, "design")} and {Counted.Of(Stocks.Count, "stock")} from {Config.DesignFolderPath ?? ConfigPath}" + (_settingsNote is null ? string.Empty : $"; {_settingsNote}");
        }
        finally
        {
            _loading = false;
            StartHistory();
            OnPropertyChanged(nameof(Title));
            OnPropertyChanged(nameof(SaveScope));
            SaveCommand.NotifyCanExecuteChanged();
            Refresh();
        }
    }

    partial void OnSelectedStationChanged(StationProfile? value)
    {
        if (_reselecting)
        {
            return;
        }

        ListTest = null;
        StationListOpen = false;
        _productWanted = null;
        ForgetPreflight();
        ShowProducts(value);
        SelectedProduct = Products.FirstOrDefault();
        ShowStation();
    }

    private void ShowProducts(StationProfile? station)
    {
        Products.Clear();
        foreach (Product p in ProductsFor(station))
        {
            Products.Add(p);
        }

        ShowProductsNote();
    }

    private IReadOnlyList<Product> ProductsFor(StationProfile? station)
    {
        if (station is null || Config is null)
        {
            return [Placeholder()];
        }

        if (!_products.TryGetValue(station.Id, out IReadOnlyList<Product>? list))
        {
            StationProfile printed = AsPrinted(station);
            if (IsUnread(printed.Products))
            {
                _ = ReadElsewhereAsync(printed.Products);
                return [Placeholder()];
            }

            _productsFailed.Remove(station.Id);
            try
            {
                // A station with no list yet shows a made-up product, without reading.
                list = printed.Products.HasList
                    ? ProductLoader.Load(printed.Products, ItemsLoad.Read(ReadList(printed.Products)), FactsOf(printed.Products), ProductSources.ItemValues(Config, printed.Products)).Products
                    : [];
            }
            // ArgumentException: a pattern typed in this working copy that does not parse yet.
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException)
            {
                _logger.LogWarning(ex, "Products for {Station} could not be read", station.Id);
                _productsFailed[station.Id] = ex.Message;
                list = [];
            }

            if (list.Count == 0)
            {
                list = [Placeholder()];
            }

            _products[station.Id] = list;
        }

        return list;
    }

    private static Product Placeholder() => Product.FromFields("000000", new Dictionary<string, string>
    {
        ["name"] = "Product Name",
        ["price"] = "0.00",
        ["uom"] = "FW",
        ["fixedWeight"] = "7",
        ["fixedWeightGrams"] = "198",
        ["ingredients"] = "Ingredient one, ingredient two (sub-ingredient), ingredient three.",
        ["allergens"] = "Contains Milk, Soy.",
    });

    partial void OnSelectedProductChanged(Product? value)
    {
        foreach (ReasonRow reason in PreflightReasons)
        {
            // Chosen under one reason, or in the preview's own list, it is no longer the one chosen under another.
            if (reason.Shown is { } shown && !ReferenceEquals(shown.Product, value))
            {
                reason.Shown = null;
            }
        }

        if (ShownRoom is { } room && !ReferenceEquals(room.Neediest, value))
        {
            ShownRoom = null;
        }

        ScheduleRefresh();
    }

    partial void OnSelectedTemplateChanged(TemplateSpec? value)
    {
        Zones.Clear();
        SelectedZone = null;
        if (value is not null)
        {
            foreach (ZoneSpec zone in value.Zones)
            {
                Zones.Add(Wrap(zone));
            }

            if (!value.Stock.IsMissing)
            {
                SelectedStock = value.Stock;
            }
        }

        ForgetPreflight();
        OnTemplatePropertiesChanged();
        Refresh();
    }

    partial void OnSelectedZoneChanged(ZoneViewModel? oldValue, ZoneViewModel? newValue)
    {
        if (oldValue is not null)
        {
            oldValue.IsSelected = false;
        }

        if (newValue is not null)
        {
            newValue.IsSelected = true;
        }

        OnPropertyChanged(nameof(HasSelectedZone));
    }

    partial void OnSelectedStockChanged(StockSpec? value) => OnStockPropertiesChanged();

    private ZoneViewModel Wrap(ZoneSpec zone)
    {
        var vm = new ZoneViewModel(zone, Config?.SiteFonts);
        vm.Changed += (_, _) =>
        {
            if (vm.IsMoving)
            {
                // Not a step to undo until it is put down.
                _changing++;
                MarkDirty(SelectedTemplate!);
                _changing--;
            }
            else
            {
                MarkDirty(SelectedTemplate!);
            }
        };
        return vm;
    }

    // ---- design (template) properties ----

    public string TemplateId
    {
        get => SelectedTemplate?.Id ?? string.Empty;
        set => EditTemplate(t =>
        {
            string id = value.Trim();
            if (Config!.Stations.Any(s => s.Template.Equals(t.Id, StringComparison.OrdinalIgnoreCase) || s.TemplateCodes.ContainsValue(t.Id)))
            {
                Status = $"Stations refer to \"{t.Id}\" -- change their design to \"{id}\" on Stations too, or validation will fail.";
            }

            t.Id = id;
        });
    }

    public string TemplateName { get => SelectedTemplate?.Name ?? string.Empty; set => EditTemplate(t => t.Name = value); }

    public string TemplateStockId
    {
        get => SelectedTemplate?.StockId ?? string.Empty;
        set => EditTemplate(t =>
        {
            t.StockId = value;
            Config!.ResolveStocks();
        });
    }

    public string TemplateNotes { get => SelectedTemplate?.Notes ?? string.Empty; set => EditTemplate(t => t.Notes = Blank(value)); }

    public string TemplateBackground { get => SelectedTemplate?.PreviewBackground ?? string.Empty; set => EditTemplate(t => t.PreviewBackground = Blank(value)); }

    /// <summary>The weight formats as <c>UOM=format</c> lines.</summary>
    public string WeightFormatsText
    {
        get => SelectedTemplate is null ? string.Empty : string.Join("\n", SelectedTemplate.WeightFormats.Select(kv => $"{kv.Key}={kv.Value}"));
        set => EditTemplate(t =>
        {
            var formats = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in value.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                int eq = line.IndexOf('=');
                if (eq > 0)
                {
                    formats[line[..eq].Trim()] = line[(eq + 1)..].Trim();
                }
            }

            t.WeightFormats = formats;
        });
    }

    private void EditTemplate(Action<TemplateSpec> edit)
    {
        if (SelectedTemplate is not { } t)
        {
            return;
        }

        edit(t);
        MarkDirty(t);
        CollectionViewSource.GetDefaultView(Templates).Refresh();
        OnTemplatePropertiesChanged();
    }

    private void OnTemplatePropertiesChanged()
    {
        foreach (string p in new[] { nameof(TemplateId), nameof(TemplateName), nameof(TemplateStockId), nameof(TemplateNotes), nameof(TemplateBackground), nameof(WeightFormatsText), nameof(SaveScope) })
        {
            OnPropertyChanged(p);
        }
    }

    // ---- stock properties ----

    public string StockId { get => SelectedStock?.Id ?? string.Empty; set => EditStock(s => RenameStock(s, value.Trim())); }

    public string StockName { get => SelectedStock?.Name ?? string.Empty; set => EditStock(s => s.Name = Blank(value)); }

    public string StockWidth { get => SelectedStock?.Width.ToString() ?? string.Empty; set => EditStockLength(value, (s, l) => s.Width = l); }

    public string StockHeight { get => SelectedStock?.Height.ToString() ?? string.Empty; set => EditStockLength(value, (s, l) => s.Height = l); }

    public string StockBackground { get => SelectedStock?.PreviewBackground ?? string.Empty; set => EditStock(s => s.PreviewBackground = Blank(value)); }

    public string StockNotes { get => SelectedStock?.Notes ?? string.Empty; set => EditStock(s => s.Notes = Blank(value)); }

    public string StockDots =>
        SelectedStock is null || SelectedStation is null
            ? string.Empty
            : Dots(SelectedStock, AsPrinted(SelectedStation).Printer.Dpi);

    private static string Dots(StockSpec stock, int dpi) => $"{stock.Width.ToDots(dpi)} x {stock.Height.ToDots(dpi)} dots at {dpi} dpi";

    private void RenameStock(StockSpec stock, string id)
    {
        foreach (TemplateSpec t in Templates.Where(t => t.StockId.Equals(stock.Id, StringComparison.OrdinalIgnoreCase)))
        {
            t.StockId = id;
            MarkDirty(t);
        }

        stock.Id = id;
    }

    private void EditStock(Action<StockSpec> edit)
    {
        if (SelectedStock is not { } s)
        {
            return;
        }

        // A stock renamed changes the designs on it too: one step to undo.
        AsOneChange(() =>
        {
            edit(s);
            StockError = null;
            Config!.ResolveStocks();
            MarkDirty(s);
        });
        CollectionViewSource.GetDefaultView(Stocks).Refresh();
        OnStockPropertiesChanged();
        OnTemplatePropertiesChanged();
    }

    private void EditStockLength(string text, Action<StockSpec, Length> set)
    {
        if (Length.TryParse(text, out Length l, out string? error))
        {
            EditStock(s => set(s, l));
        }
        else
        {
            StockError = error;
        }
    }

    private void OnStockPropertiesChanged()
    {
        foreach (string p in new[] { nameof(StockId), nameof(StockName), nameof(StockWidth), nameof(StockHeight), nameof(StockBackground), nameof(StockNotes), nameof(StockDots) })
        {
            OnPropertyChanged(p);
        }
    }

    // ---- commands: designs and stocks ----

    [RelayCommand]
    private void NewTemplate()
    {
        if (Config is null)
        {
            return;
        }

        AsOneChange(() =>
        {
            StockSpec stock = SelectedStock ?? Stocks.FirstOrDefault() ?? AddStock();
            AddTemplate(new TemplateSpec
            {
                Id = UniqueId("design", Templates.Select(t => t.Id)),
                Name = "New design",
                StockId = stock.Id,
                // No form is assumed: the token asks the designer for one until it is written.
                WeightFormats = new(StringComparer.OrdinalIgnoreCase) { ["FW"] = "{netQuantity}" },
            });
        });
    }

    [RelayCommand]
    private void DuplicateTemplate()
    {
        if (SelectedTemplate is not { } source)
        {
            return;
        }

        TemplateSpec copy = DesignStore.Clone(source);
        copy.Id = UniqueId(source.Id + "-copy", Templates.Select(t => t.Id));
        copy.Name = source.Name + " (copy)";
        copy.SourceFile = null;
        AddTemplate(copy);
    }

    private void AddTemplate(TemplateSpec template)
    {
        Config!.Templates.Add(template);
        Config.ResolveStocks();
        Templates.Add(template);
        MarkDirty(template);
        SelectedTemplate = template;
    }

    [RelayCommand]
    private void DeleteTemplate()
    {
        if (SelectedTemplate is not { } t || Config is null)
        {
            return;
        }

        string[] users = StationsUsing(t.Id);
        if (users.Length > 0)
        {
            Status = $"\"{t.Id}\" is used by {string.Join(", ", users)}; change their configuration first.";
            return;
        }

        if (!Confirm($"Delete the design \"{t.Name}\"? The file is removed when you save."))
        {
            return;
        }

        Config.Templates.Remove(t);
        Templates.Remove(t);
        _dirty.Remove(t);
        UpdateDeleted();
        UpdateDirty();
        Record();
        SelectedTemplate = Templates.FirstOrDefault();
    }

    [RelayCommand]
    private void NewStock() => SelectedStock = AddStock();

    private StockSpec AddStock()
    {
        var stock = new StockSpec
        {
            Id = UniqueId("stock", Stocks.Select(s => s.Id)),
            Name = "New stock",
            Width = Length.FromInches(3),
            Height = Length.FromInches(2),
        };
        Config!.Stocks.Add(stock);
        Stocks.Add(stock);
        MarkDirty(stock);
        return stock;
    }

    [RelayCommand]
    private void DeleteStock()
    {
        if (SelectedStock is not { } s || Config is null)
        {
            return;
        }

        string[] users = [.. Templates.Where(t => t.StockId.Equals(s.Id, StringComparison.OrdinalIgnoreCase)).Select(t => t.Name)];
        if (users.Length > 0)
        {
            Status = $"Stock \"{s.Id}\" is used by {string.Join(", ", users)}.";
            return;
        }

        Config.Stocks.Remove(s);
        Stocks.Remove(s);
        _dirty.Remove(s);
        UpdateDeleted();
        UpdateDirty();
        Record();
        SelectedStock = Stocks.FirstOrDefault();
    }

    // ---- commands: elements ----

    [RelayCommand]
    private void AddElement(string kind)
    {
        if (SelectedTemplate is not { } t)
        {
            return;
        }

        ZoneType type = Enum.Parse<ZoneType>(kind, ignoreCase: true);
        double stockW = t.Stock.Width.ToDiu().Value;
        double stockH = t.Stock.Height.ToDiu().Value;
        // A panel starts about as large as a vertical one in Gumption's own face needs (docs/designs.md).
        double w = Math.Min(stockW - 8, type switch { ZoneType.Text or ZoneType.Barcode => 192, ZoneType.NutritionFacts => 288, _ => 96 });
        double h = Math.Min(stockH - 8, type switch { ZoneType.Text => 24, ZoneType.Barcode => 40, ZoneType.Box => 4, ZoneType.NutritionFacts => 528, _ => 48 });

        // Stagger new elements down the label so they do not land on top of each other.
        double y = 8 + (t.Zones.Count * 16 % Math.Max(16, stockH - h - 16));
        var zone = new ZoneSpec
        {
            Id = UniqueId(type == ZoneType.NutritionFacts ? "nutrition" : kind.ToLowerInvariant(), t.Zones.Select(z => z.Id)),
            Type = type,
            X = Length.FromDiu(Math.Round((stockW - w) / 2)),
            Y = Length.FromDiu(Math.Round(y)),
            Width = Length.FromDiu(Math.Max(8, w)),
            Height = Length.FromDiu(Math.Max(2, h)),
        };

        switch (type)
        {
            case ZoneType.Text:
                zone.Text = "{name}";
                zone.Face = ZoneViewModel.NewFace();
                zone.MinSize = Length.FromPoints(6);
                zone.MaxSize = Length.FromPoints(24);
                zone.Align = HorizontalAlign.Center;
                break;
            case ZoneType.Barcode:
                zone.Text = "{itemNumber}";
                zone.NarrowBar = RegisterBarcode.StartingBar;
                break;
            case ZoneType.Image:
                zone.Image = "assets/image.png";
                zone.ImageRequired = false;
                break;
            case ZoneType.NutritionFacts:
                ZoneViewModel.StartPanel(zone);
                break;
        }

        t.Zones.Add(zone);
        ZoneViewModel vm = Wrap(zone);
        Zones.Add(vm);
        SelectedZone = vm;
        MarkDirty(t);
    }

    [RelayCommand]
    private void DeleteZone()
    {
        if (SelectedTemplate is not { } t || SelectedZone is not { } z)
        {
            return;
        }

        t.Zones.Remove(z.Zone);
        Zones.Remove(z);
        SelectedZone = null;
        MarkDirty(t);
    }

    [RelayCommand]
    private void DuplicateZone()
    {
        if (SelectedTemplate is not { } t || SelectedZone is not { } z)
        {
            return;
        }

        ZoneSpec copy = DesignStore.Clone(z.Zone);
        copy.Id = UniqueId(z.Zone.Id, t.Zones.Select(x => x.Id));
        copy.X = Length.FromDiu(z.X + 8);
        copy.Y = Length.FromDiu(z.Y + 8);
        t.Zones.Add(copy);
        ZoneViewModel vm = Wrap(copy);
        Zones.Add(vm);
        SelectedZone = vm;
        MarkDirty(t);
    }

    /// <summary>Later elements draw over earlier ones.</summary>
    [RelayCommand]
    private void BringForward() => MoveZone(+1);

    [RelayCommand]
    private void SendBackward() => MoveZone(-1);

    private void MoveZone(int by)
    {
        if (SelectedTemplate is not { } t || SelectedZone is not { } z)
        {
            return;
        }

        int i = t.Zones.IndexOf(z.Zone);
        int j = Math.Clamp(i + by, 0, t.Zones.Count - 1);
        if (i == j)
        {
            return;
        }

        t.Zones.RemoveAt(i);
        t.Zones.Insert(j, z.Zone);
        Zones.Move(i, j);
        MarkDirty(t);
    }

    [RelayCommand]
    private void InsertField(string field)
    {
        if (SelectedZone is { } z)
        {
            z.Text += field;
        }
    }

    public void Nudge(double dx, double dy)
    {
        if (SelectedZone is { } z)
        {
            z.MoveBy(dx, dy);
            z.Snap();
        }
    }

    // ---- save ----

    // Always enabled once loaded: on a touchscreen the edit being typed is committed only
    // when focus leaves its field, which tapping Save does, so a disabled Save could not be
    // tapped to commit it. Saving with nothing changed says so.
    private bool CanSave() => Config is not null && !IsPublishing;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task SaveAsync()
    {
        if (Config is null)
        {
            return;
        }

        if (!IsDirty && HasLocalChanges)
        {
            if (SaveLocal() is { } failed)
            {
                Status = $"Not saved: {failed}";
                return;
            }

            Status = $"Saved this computer's own settings in {_options.SettingsPath}.";
            SavedAny = true; // The station loaded with the settings as they were.
            return;
        }

        if (!IsDirty)
        {
            if (_shared is { Status.HasChanges: true })
            {
                await PublishAsync(replaceTheirs: false);
                return;
            }

            Status = "Nothing to save: no changes since the last save.";
            return;
        }

        if (Config.DesignFolder is null)
        {
            Status = "Not saved: the configuration has no designFolder.";
            return;
        }

        // D7: never into Gumption's own folder, which an update replaces.
        if (SiteFolder.IsInside(Config.DesignFolderPath!, SiteFolder.ProgramFolder) || SiteFolder.IsInside(StationStore.FolderPath(Config), SiteFolder.ProgramFolder))
        {
            Status = $"Not saved: this site is inside Gumption's own folder, which an update replaces. Keep it elsewhere, such as {SiteFolder.DefaultRoot}.";
            return;
        }

        if (UnloadableStation() is { } refused)
        {
            Status = $"Not saved: {refused}";
            return;
        }

        // Here a station reads what Save writes, and one design it cannot load stops every
        // label. On a shared site this is a working copy, so it is kept, and not published.
        if (_shared is null && Unloadable(changedOnly: true) is { } broken)
        {
            Show(broken);
            Status = $"Not saved: {broken.Said}";
            return;
        }

        string? localNotSaved = null;
        try
        {
            // One save, so a design renamed, or deleted and its name given to another, never
            // loses a file to another's.
            List<StockSpec> stocks = [.. Stocks.Where(_dirty.Contains)];
            List<TemplateSpec> templates = [.. Templates.Where(_dirty.Contains)];
            int files = DesignStore.Save(Config, stocks, templates, _pendingDeletes, keepEarlier: _shared is null).Count;
            foreach (StockSpec s in stocks)
            {
                _saved[s] = Written(s);
            }

            foreach (TemplateSpec t in templates)
            {
                _saved[t] = Written(t);
            }

            int removed = _pendingDeletes.Count + _deletedStations.Count;
            files += SaveStations();
            Status = $"Saved {Counted.Of(files, "file")}{(removed > 0 ? $", removed {removed}" : string.Empty)} in {Config.BaseDirectory}";
            if (HasLocalChanges)
            {
                localNotSaved = SaveLocal() is { } failed ? $"This computer's own settings were not saved: {failed}" : null;
                Status += localNotSaved is null ? ", and this computer's own settings" : $". {localNotSaved}";
            }

            ForgetStatuses();
            OnStationPropertiesChanged();
            _dirty.Clear();
            _pendingDeletes.Clear();
            ForgetDeleted();
            IsDirty = false;
            SavedAny = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Status = $"Not saved: {ex.Message}";
            _logger.LogError(ex, "Save failed");
            return;
        }

        if (_shared is null && Unloadable(changedOnly: false) is { } still)
        {
            Status += $". This computer's station still cannot load the setup: {still.Said}";
        }

        if (_shared is { } shared)
        {
            _shared = shared with { Status = shared.Status with { HasChanges = true } };
            await PublishAsync(replaceTheirs: false);
            if (localNotSaved is not null)
            {
                Status += $" {localNotSaved}"; // What publishing says took its place.
            }
        }
    }

    /// <summary>
    /// Publish the working copy to the shared site (D8), and install it here at once. On a
    /// conflict, the person saving chooses: theirs is kept unless they say to replace it.
    /// </summary>
    private async Task PublishAsync(bool replaceTheirs)
    {
        if (_shared is not { } shared || _local.Shared is not { } settings || Config is null)
        {
            return;
        }

        if (Unloadable(changedOnly: false) is { } broken)
        {
            Show(broken);
            Status = $"Not published, but kept on this computer: {broken.Said} Stations print what was published last.";
            SiteNote = $"This computer has changes not yet published to {shared.Follower.Location}. Publish sends them.";
            return;
        }

        string machine = Path.GetDirectoryName(_options.SettingsPath)!;
        string by = _context?.StationId is { } id && Config.FindStation(id) is { } station
            ? $"{station.Name} on {Environment.MachineName}"
            : Environment.MachineName;
        Status = "Publishing...";
        IsPublishing = true;
        PublishResult result;
        try
        {
            using SiteRemote target = SiteRemotes.Open(settings.PublishTarget);
            result = await SitePublisher.PublishAsync(target, shared.Work.Folder, machine, shared.Status.BasedOn, replaceTheirs, by, DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (SiteRemotes.IsUnreachable(ex))
        {
            Status = $"Saved on this computer, not published: {ex.Message}. Every station, this one too, prints the last published designs until Publish sends these.";
            _logger.LogWarning(ex, "Publish failed");
            SiteNote = $"This computer has changes not yet published to {shared.Follower.Location}. Publish sends them.";
            return;
        }
        finally
        {
            IsPublishing = false;
        }

        switch (result.Outcome)
        {
            case PublishOutcome.Published:
                // It is published, whatever happens on this computer next: say so first.
                _shared = shared with { Status = new WorkStatus(shared.Work.Folder, result.Pointer!.Snapshot, HasChanges: false, Behind: false) };
                SavedAny = true;
                ForgetNewer();
                SiteNote = $"Editing the shared setup at {shared.Follower.Location}. Publish sends what you change to every station that follows it.";
                FollowResult installed;
                try
                {
                    shared.Work.Published(result.Pointer!);
                    installed = shared.Follower.Install(result.Pointer!, result.Zip!);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogError(ex, "Published, but not installed here");
                    installed = new FollowResult(FollowOutcome.Failed, result.Pointer, ex.Message);
                }

                Status = installed.Outcome is FollowOutcome.Installed or FollowOutcome.Current
                    ? $"{result.Message} Stations that follow it change to these designs within {Config.SiteCopy.CheckMinutes:0} minutes; this one now."
                    : $"{result.Message} This computer did not install it yet: {installed.Problem}";
                return;

            case PublishOutcome.Conflict when !replaceTheirs:
                if (Choose($"{result.Message}\n\nPublishing yours replaces theirs at every station. Keeping theirs discards your changes here.", "Publish mine", "Keep theirs"))
                {
                    await PublishAsync(replaceTheirs: true);
                    return;
                }

                // Discard only once theirs is here to open in its place: if it cannot be
                // fetched, or the location still names an earlier one, the changes stay.
                FollowResult fetched = await shared.Follower.RefreshAsync();
                if (fetched.Outcome is not (FollowOutcome.Installed or FollowOutcome.Current)
                    || shared.Follower.State.Installed is not { } latest
                    || (result.Theirs is { } theirs && !string.Equals(latest.Snapshot, theirs.Snapshot, StringComparison.Ordinal))
                    || shared.Follower.InstalledFolder is not { } folder)
                {
                    Status = $"Theirs could not be opened here ({fetched.Problem ?? $"{shared.Follower.Location} does not name it yet"}), so your changes are kept on this computer, not published. Press Publish again later to choose.";
                    return;
                }

                try
                {
                    shared.Work.Reset(latest, folder);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    _logger.LogError(ex, "Keeping theirs failed");
                    Status = $"Theirs could not be copied in to edit: {ex.Message}. Close the Design screen and open it again.";
                    return;
                }

                IsDirty = false;
                Reload();
                Status = "Kept theirs: your changes were discarded, and the designs published last are open.";
                return;

            default:
                Status = $"{result.Message} Your changes are saved on this computer and nothing was published.";
                return;
        }
    }

    public bool ConfirmClose() => MayLeave("Close");

    /// <summary>Whether what is not saved here may be given up, asked only when there is something: changes, or a database password typed and not kept.</summary>
    /// <param name="what">What is about to happen, as the question's start: "Close".</param>
    public bool MayLeave(string what) => (IsDirty || _localEdited, NewDatabasePassword.Length > 0) switch
    {
        (true, true) => Confirm($"There are unsaved changes, and the database password you typed is not kept yet. {what} without saving?"),
        (true, false) => Confirm($"There are unsaved changes. {what} without saving?"),
        (false, true) => Confirm($"The database password you typed is not kept yet. {what} without keeping it?"),
        _ => true,
    };

    // ---- test print ----

    private bool CanTestPrint() => !IsPrinting;

    /// <summary>
    /// One label of the design as it stands, saved or not, with the product in the
    /// preview, printed as this machine's station prints: its printer, its alignment.
    /// Refused, as at the counter, when the label does not fit at a legal size. With no
    /// printer installed it is written as a picture, as the station does.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanTestPrint))]
    private async Task TestPrintAsync()
    {
        if (Config is null || SelectedTemplate is not { } t)
        {
            return;
        }

        Config.ResolveStocks();
        if (t.Stock.IsMissing)
        {
            Status = $"Not printed: the design has no stock \"{t.StockId}\".";
            return;
        }

        if (ThisStation() is not { } station)
        {
            Status = "Not printed: this machine's station is not in the configuration.";
            return;
        }

        Product product = SelectedProduct ?? Placeholder();
        LabelRender render;
        try
        {
            // Rendered here, on the thread that owns the design being edited.
            render = new LabelRenderer(Config).Render(station, t, product, DateTime.Today, answers: CounterQuestions.StandIns(t, product));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException)
        {
            Status = $"Not printed: {ex.Message}";
            return;
        }

        if (!render.Printable)
        {
            Status = $"Not printed: {render.WhyNotPrintable}";
            return;
        }

        Validate();
        if (FirstError(t) is { } error)
        {
            Status = $"Not printed, as no station would load this design: {error}";
            return;
        }

        PrintRoute route = LabelSinks.Resolve(Config, station);
        PrintLog? log = station.PrintLog is { } path
            ? new PrintLog(Config.ResolveRuntimePath(path), _shared is { } s ? $"unpublished, from {Path.GetFileNameWithoutExtension(s.Status.BasedOn)}" : null)
            : null;
        IsPrinting = true;
        Status = $"Test print: {product.Name} as {station.Name}, {route.Sink.Description}";
        try
        {
            PrintOutcome outcome = await Task.Run(() => route.Sink.Print(render, 1));
            log?.Append(station, render, 1, outcome with { Message = $"{PrintLog.DesignTest}: {outcome.Message}" });
            Status = outcome.Ok
                ? $"Test print of \"{t.Name}\" with {product.Name} as {station.Name}: {outcome.Message}"
                : $"NOT PRINTED: {outcome.Message}";
            _logger.LogInformation("Test print {Template} {Code}: {Ok} {Message}", t.Id, product.Code, outcome.Ok, outcome.Message);
        }
        catch (Exception ex)
        {
            Status = $"NOT PRINTED: {ex.Message}";
            _logger.LogError(ex, "Test print failed for {Template}", t.Id);
        }
        finally
        {
            IsPrinting = false;
        }
    }

    // ---- preview, validation, preflight ----

    /// <summary>
    /// A design was edited: unsaved if Save would now write something other than it would
    /// have when the design was opened or last saved. A new design is unsaved until saved.
    /// </summary>
    private void MarkDirty(object design)
    {
        if (_loading)
        {
            return;
        }

        CheckSaved(design);
        UpdateDirty();
        Record();
        ScheduleRefresh();
    }

    private void CheckSaved(object design)
    {
        if (_saved.TryGetValue(design, out string? saved) && saved == Written(design))
        {
            _dirty.Remove(design);
        }
        else
        {
            _dirty.Add(design);
        }
    }

    private void UpdateDirty() => IsDirty = _dirty.Count > 0 || _pendingDeletes.Count > 0 || _deletedStations.Count > 0;

    /// <summary>The design as its file would be written.</summary>
    private static string Written(object design) => design switch
    {
        TemplateSpec t => DesignStore.Serialize(t),
        StockSpec s => DesignStore.Serialize(s),
        StationProfile s => StationStore.Serialize(s),
        _ => throw new ArgumentException($"not a design: {design.GetType().Name}", nameof(design)),
    };

    partial void OnShowOutlinesChanged(bool value) => ScheduleRefresh();

    private void ScheduleRefresh()
    {
        _refresh.Stop();
        _refresh.Start();
    }

    /// <summary>Re-render the preview and re-validate. Runs on the UI thread, which owns the design objects.</summary>
    private void Refresh()
    {
        Validate();
        PreflightNote = _checked is null || _checked == Checked() ? string.Empty : "Changed since this check. Check again to see it as it is now.";

        RenderOk = false;
        if (Config is null || SelectedTemplate is not { } t)
        {
            Preview = null;
            PreviewText = string.Empty;
            Artwork = null;
            RenderSummary = string.Empty;
            return;
        }

        Config.ResolveStocks();
        double width = t.Stock.Width.ToDiu().Value;
        double height = t.Stock.Height.ToDiu().Value;
        bool resized = Math.Abs(width - CanvasWidth) > 0.01 || Math.Abs(height - CanvasHeight) > 0.01;
        CanvasWidth = width;
        CanvasHeight = height;
        if (resized)
        {
            CanvasResized?.Invoke(this, EventArgs.Empty);
        }
        OnPropertyChanged(nameof(StockDots));
        Artwork = Art(t.EffectivePreviewBackground);

        if (t.Stock.IsMissing)
        {
            Preview = null;
            PreviewText = string.Empty;
            RenderSummary = $"No stock \"{t.StockId}\" -- choose one on the Design tab.";
            return;
        }

        try
        {
            // Rendered with no calibration, so the preview lines up with the design's own
            // coordinates; calibration belongs to a station, not to the design.
            (StationProfile station, Product product, LabelRender render) = Render(t);
            Preview = render.Bitmap?.ToBitmapSource(render.Dpi, Colors.Transparent);
            PreviewText = $"Label preview: {render.Words}";

            foreach (ZoneViewModel z in Zones)
            {
                bool bars = z.Zone is { Type: ZoneType.Barcode, NarrowBar: not null };
                z.BarSize = bars ? RegisterBarcode.BarSize(z.Zone, render.Dpi) : null;
                z.BarcodeAdvice = bars ? Preflight.AdviceFor(t, z.Zone, render.Dpi) : null;
                ZoneOutcome? o = render.Zones.FirstOrDefault(x => ReferenceEquals(t.Zones.FirstOrDefault(zz => zz.Id == x.ZoneId), z.Zone));
                z.Problem = o is { Status: ZoneStatus.Refused or ZoneStatus.Missing } ? o.Detail : ErrorOf(t, z.Zone, _errors);
            }

            // What a station would not load does not print, though it could be drawn here.
            int problems = Math.Max(render.Problems.Count(), Zones.Count(z => z.Problem is not null));
            RenderOk = problems == 0 && _errors.Count == 0;
            RenderSummary = problems > 0
                ? $"Will not print for {product.Name}: {Counted.Of(problems, "element")} refused -- see the element list"
                : RenderOk
                    ? $"Prints for {product.Name} at {station.Printer.Dpi} dpi ({render.Bitmap?.Width} x {render.Bitmap?.Height} dots)"
                    : $"Will not print: {Counted.Of(_errors.Count, "error")} in the design itself -- see Checks";
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException)
        {
            Preview = null;
            PreviewText = string.Empty;
            RenderSummary = $"Preview failed: {ex.Message}";
            _logger.LogWarning(ex, "Preview failed");
        }
    }

    private (StationProfile Station, Product Product, LabelRender Render) Render(TemplateSpec t)
    {
        StationProfile station = PreviewStation(t);
        Product product = SelectedProduct ?? Placeholder();
        return (station, product, new LabelRenderer(Config!).Render(station, t, product, DateTime.Today, answers: CounterQuestions.StandIns(t, product)));
    }

    private StationProfile PreviewStation(TemplateSpec t)
    {
        StationProfile? source = SelectedStation is { } s ? AsPrinted(s) : null;
        return new StationProfile
        {
            Id = source?.Id ?? "preview",
            Name = source?.Name ?? "Preview",
            Template = t.Id,
            Values = source?.Values ?? new(StringComparer.OrdinalIgnoreCase),
            Printer = new PrinterProfile { Dpi = source?.Printer.Dpi ?? 305 },
            Products = source?.Products ?? new ProductSourceSpec { Path = string.Empty },
        };
    }

    private void Validate()
    {
        if (Config is null)
        {
            return; // Why it did not load, which Open listed, stays listed.
        }

        Issues.Clear();
        _errors.Clear();
        string? template = SelectedTemplate is { } t ? $"templates[{t.Id}]" : null;
        string? stock = SelectedStock is { } s ? $"stocks[{s.Id}]" : null;
        foreach (ConfigIssue issue in ConfigLoader.Validate(Config))
        {
            bool ofDesign = (template is not null && issue.Where.StartsWith(template, StringComparison.OrdinalIgnoreCase)) ||
                (stock is not null && issue.Where.StartsWith(stock, StringComparison.OrdinalIgnoreCase));
            if (ofDesign && issue.Severity == IssueSeverity.Error)
            {
                _errors.Add(issue);
            }

            if (ofDesign || issue.Where.StartsWith("stations", StringComparison.OrdinalIgnoreCase))
            {
                Issues.Add(issue.ToString());
            }
        }

        if (SelectedTemplate is { } design)
        {
            foreach ((string zone, string advice) in Preflight.OfDesign(design, PreviewStation(design).Printer.Dpi))
            {
                Issues.Add(new ConfigIssue(IssueSeverity.Warning, $"{template}.zones[{zone}]", advice).ToString());
            }
        }
    }

    /// <summary>Why no station would load the design with this element as it is; null when nothing is wrong with it.</summary>
    private static string? ErrorOf(TemplateSpec template, ZoneSpec zone, IEnumerable<ConfigIssue> errors) =>
        errors.FirstOrDefault(e => IsAt(e, $"templates[{template.Id}].zones[{zone.Id}]")) is { } wrong
            ? LabelRenderer.Unfinished(zone) ?? wrong.Message
            : null;

    private static bool IsAt(ConfigIssue issue, string at) => issue.Where.StartsWith(at, StringComparison.OrdinalIgnoreCase);

    /// <summary>What no station would load the setup for: the design, or the stock, and the element of it where it is one's.</summary>
    /// <param name="Said">What is wrong, in a sentence.</param>
    private sealed record NotLoadable(TemplateSpec? Design, ZoneSpec? Element, StockSpec? Stock, string Said);

    /// <summary>
    /// The first design or stock no station would load as it is; null when there is none. Two
    /// of one name are left to Save, which says so itself.
    /// </summary>
    /// <param name="changedOnly">Only what Save would write, and the designs on a stock it would.</param>
    private NotLoadable? Unloadable(bool changedOnly)
    {
        if (Config is null)
        {
            return null;
        }

        Config.ResolveStocks();
        List<ConfigIssue> errors = [.. ConfigLoader.Validate(Config).Where(i => i.Severity == IssueSeverity.Error)];
        foreach (StockSpec s in Stocks.Where(s => !changedOnly || _dirty.Contains(s)))
        {
            if (Stocks.Count(o => o.Id.Equals(s.Id, StringComparison.OrdinalIgnoreCase)) == 1 && errors.FirstOrDefault(e => IsAt(e, $"stocks[{s.Id}]")) is { } wrong)
            {
                return new NotLoadable(null, null, s, $"no station could load the stock \"{s.Name ?? s.Id}\": {wrong.Message}.");
            }
        }

        foreach (TemplateSpec t in Templates.Where(t => !changedOnly || _dirty.Contains(t) || _dirty.Contains(t.Stock)))
        {
            string design = $"no station could load the design \"{t.Name}\"";
            if (t.Zones.FirstOrDefault(z => ErrorOf(t, z, errors) is not null) is { } zone)
            {
                return new NotLoadable(t, zone, null, $"{design}. Element \"{zone.Id}\": {ErrorOf(t, zone, errors)}.");
            }

            if (errors.FirstOrDefault(e => IsAt(e, $"templates[{t.Id}].")) is { } wrong)
            {
                return new NotLoadable(t, null, null, $"{design}: {wrong.Message}.");
            }
        }

        return null;
    }

    /// <summary>Bring up what is to be put right.</summary>
    private void Show(NotLoadable broken)
    {
        if (broken.Stock is { } stock)
        {
            SelectedStock = stock;
            return;
        }

        SelectedTemplate = broken.Design;
        SelectedZone = Zones.FirstOrDefault(z => z.Zone == broken.Element);
    }

    /// <summary>The first thing no station would load the design for, with the element it is about; null when there is none.</summary>
    private string? FirstError(TemplateSpec template) =>
        template.Zones.Select(z => ErrorOf(template, z, _errors) is { } wrong ? $"{z.Id}: {wrong}" : null).FirstOrDefault(e => e is not null)
            ?? _errors.FirstOrDefault()?.Message;

    private bool CanRunPreflight() => !IsPreflightRunning;

    /// <summary>Every product of the selected station against this design -- how a design is judged before it goes live.</summary>
    [RelayCommand(CanExecute = nameof(CanRunPreflight))]
    private async Task RunPreflightAsync()
    {
        if (Config is null || SelectedTemplate is not { } t || SelectedStation is not { } station)
        {
            return;
        }

        IsPreflightRunning = true;
        ForgetPreflight();

        // A snapshot, so editing can carry on while it runs.
        TemplateSpec snapshot = DesignStore.Clone(t);
        snapshot.Stock = t.Stock;
        StationProfile preview = PreviewStation(t);
        LabelConfig config = Config;
        string asChecked = Checked();

        // Another design or station chosen meanwhile, or everything opened again: what comes of this is not about it.
        bool Left() => !ReferenceEquals(config, Config) || !ReferenceEquals(t, SelectedTemplate) || !ReferenceEquals(station, SelectedStation);

        try
        {
            // Every product means the station's own, not the made-up one shown until they are read.
            if (!_products.ContainsKey(station.Id) && AsPrinted(station).Products is var list && IsUnread(list))
            {
                PreflightSummary = "Reading the product list...";
                await ReadElsewhereAsync(list);
                if (Left())
                {
                    ForgetPreflight();
                    return;
                }
            }

            PreflightSummary = "Checking every product...";
            IReadOnlyList<Product> products = ProductsFor(station);
            IReadOnlyList<PreflightRow> rows = await Task.Run(() => Preflight.Run(config, preview, products, snapshot));
            if (Left())
            {
                ForgetPreflight();
                return;
            }

            int ok = rows.Count(r => r.Status == PreflightStatus.Ok);
            int review = rows.Count(r => r.Status == PreflightStatus.Review);
            int blocked = rows.Count(r => r.Status == PreflightStatus.Blocked);
            PreflightSummary = $"{station.Name}: {ok} ok, {review} to review, {blocked} cannot print -- of {rows.Count}";
            foreach (PreflightReason reason in Preflight.ByReason(rows))
            {
                PreflightReasons.Add(new ReasonRow(reason, ShowFound));
            }

            foreach (ElementRoom room in ElementRoom.Of(snapshot, rows))
            {
                PreflightRooms.Add(room);
            }

            _checked = asChecked;
            Refresh(); // Which says so if anything was changed while it ran.
        }
        finally
        {
            IsPreflightRunning = false;
        }
    }

    private void ForgetPreflight()
    {
        PreflightReasons.Clear();
        PreflightRooms.Clear();
        ShownRoom = null;
        PreflightSummary = string.Empty;
        PreflightNote = string.Empty;
        _checked = null;
    }

    private string Checked() =>
        string.Join('\n', new object?[] { SelectedTemplate, SelectedTemplate?.Stock is { IsMissing: false } stock ? stock : null, SelectedStation }
            .OfType<object>().Select(Written));

    /// <summary>Shows a product a reason is said of, with the element it is about chosen, so what is wrong can be seen where it is.</summary>
    private void ShowFound(ReasonRow reason, FoundProduct found) =>
        Show(found.Product, z => reason.Brief.StartsWith($"{z.Id}: ", StringComparison.Ordinal));

    partial void OnShownRoomChanged(ElementRoom? value)
    {
        if (value is not null)
        {
            Show(value.Neediest, z => z.Id == value.ZoneId);
        }
    }

    private void Show(Product product, Func<ZoneSpec, bool> element)
    {
        SelectedProduct = product;
        if (Zones.FirstOrDefault(z => element(z.Zone)) is { } zone)
        {
            SelectedZone = zone;
        }
    }

    private ImageSource? Art(string? path)
    {
        if (path is null || Config is null)
        {
            return null;
        }

        string full = Config.ResolvePath(path);
        if (!_art.TryGetValue(full, out ImageSource? image))
        {
            // One that cannot be read shows plain stock; the checks below the preview say why.
            image = ImageFile.TryLoad(full, out _, decodePixelWidth: 1000);
            _art[full] = image;
        }

        return image;
    }

    /// <summary>A path relative to the configuration when the file is under it, as the files expect.</summary>
    public string RelativeToConfig(string path)
    {
        if (Config is null)
        {
            return path;
        }

        string rel = Path.GetRelativePath(Config.BaseDirectory, path);
        return rel.StartsWith("..", StringComparison.Ordinal) ? path : rel.Replace('\\', '/');
    }

    private static string UniqueId(string stem, IEnumerable<string> taken)
    {
        var set = new HashSet<string>(taken, StringComparer.OrdinalIgnoreCase);
        if (!set.Contains(stem))
        {
            return stem;
        }

        for (int i = 2; ; i++)
        {
            string id = $"{stem}-{i}";
            if (!set.Contains(id))
            {
                return id;
            }
        }
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
