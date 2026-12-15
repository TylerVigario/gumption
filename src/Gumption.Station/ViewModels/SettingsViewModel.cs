using System.Collections.ObjectModel;
using System.Globalization;
using Gumption.Station.Services;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Printing;
using Gumption.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Gumption.Station.ViewModels;

/// <summary>One option in a row of large touch buttons.</summary>
public sealed record Choice<T>(T Value, string Label, bool Enabled = true)
{
    /// <summary>The label, which is also what UI Automation, and so a screen reader, names the choice.</summary>
    public override string ToString() => Label;
}

/// <summary>A printer installed on this machine, as the settings list shows it.</summary>
public sealed record PrinterRow(InstalledPrinter Printer)
{
    public string Name => Printer.Name;

    public string Detail =>
        string.Join("  ·  ", new[]
        {
            Printer.Language is { } l ? $"{l.ToString().ToUpperInvariant()} detected" : "language not recognised: Windows driver",
            Printer.Dpi is { } d ? $"{d} dpi" : null,
            Printer.Driver,
            Printer.Port,
        }.Where(s => !string.IsNullOrEmpty(s)));

    /// <summary>What the list shows first, and so what UI Automation, and a screen reader, names the row.</summary>
    public override string ToString() => Name;
}

/// <summary>
/// This machine's settings: which station it is, its printer, how labels sit in it,
/// and where its product file is. Edits a copy; nothing changes until Save, and the
/// test prints use the settings as edited, so a change can be proved first.
/// </summary>
public sealed partial class SettingsViewModel : ObservableObject
{
    private readonly LabelSession _session;
    private readonly LabelConfig _config;
    private readonly PrinterCatalog _catalog = new();
    private readonly PrinterProfile _printer;
    private string? _pin;
    private string? _savedDatabasePassword;
    private readonly bool _ready;

    public SettingsViewModel(LabelSession session)
    {
        _session = session;
        _config = session.Config ?? throw new InvalidOperationException("settings need a loaded configuration");
        _printer = DesignStore.Clone(session.Station?.Printer ?? new PrinterProfile());
        SharedSite = SharedSiteViewModel.Describe(session);

        foreach (StationProfile s in _config.Stations)
        {
            Stations.Add(s);
        }

        foreach (StockSpec stock in _config.Stocks.Where(s => _config.Templates.Any(t => t.Stock == s)))
        {
            Stocks.Add(stock);
        }

        Outputs =
        [
            new(PrinterOutput.Auto, "Automatic"),
            new(PrinterOutput.Spooler, "Printer language"),
            new(PrinterOutput.Driver, "Windows driver"),
            new(PrinterOutput.Tcp, "Network printer"),
            new(PrinterOutput.File, "Files (test)"),
            new(PrinterOutput.Png, "Pictures (test)"),
        ];

        Languages =
        [
            new(PrinterLanguage.Auto, "Detect"),
            .. Enum.GetValues<PrinterLanguage>()
                .Where(l => l != PrinterLanguage.Auto)
                .Select(l => new Choice<PrinterLanguage>(l, l.ToString().ToUpperInvariant(), LabelEncoders.Supported.Contains(l))),
        ];

        SelectedStation = Stations.FirstOrDefault(s => s.Id.Equals(session.Station?.Id, StringComparison.OrdinalIgnoreCase)) ?? Stations.FirstOrDefault();
        SelectedStock = Stocks.FirstOrDefault();
        ItemsPath = session.Local.ItemsPath ?? string.Empty;
        _savedDatabasePassword = session.Local.DatabasePassword;
        _pin = session.Local.SettingsPin;
        LoadPrinters();
        _ready = true;
        Refresh();
    }

    public ObservableCollection<StationProfile> Stations { get; } = [];

    public ObservableCollection<PrinterRow> Printers { get; } = [];

    public ObservableCollection<StockSpec> Stocks { get; } = [];

    public ObservableCollection<string> Warnings { get; } = [];

    public IReadOnlyList<Choice<PrinterOutput>> Outputs { get; }

    public IReadOnlyList<Choice<PrinterLanguage>> Languages { get; }

    /// <summary>
    /// What this computer is set to, and only that. Gumption's updates and About are not
    /// settings but news about this build and what is done about it: the menu's About shows
    /// them, to anyone (D11).
    /// </summary>
    public IReadOnlyList<string> Sections { get; } = ["Printer", "Alignment", "Station", "Product list", "Sharing", "PIN"];

    /// <summary>Which Gumption this is, for whoever is asked what a station runs.</summary>
    public string Build => BuildInfo.Description;

    /// <summary>Where this computer gets its designs, changed on the Sharing screen (D8).</summary>
    [ObservableProperty]
    public partial string SharedSite { get; set; } = string.Empty;

    public IReadOnlyList<int> Resolutions { get; } = [203, 300, 305, 600];

    public IReadOnlyList<int> Rotations { get; } = [0, 180];

    public IReadOnlyList<Choice<int>> Steps { get; } = [new(1, "1 dot"), new(5, "5 dots"), new(20, "20 dots")];

    [ObservableProperty]
    public partial string Section { get; set; } = "Printer";

    [ObservableProperty]
    public partial StationProfile? SelectedStation { get; set; }

    [ObservableProperty]
    public partial PrinterRow? SelectedPrinter { get; set; }

    [ObservableProperty]
    public partial StockSpec? SelectedStock { get; set; }

    [ObservableProperty]
    public partial int Step { get; set; } = 1;

    [ObservableProperty]
    public partial string ItemsPath { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string RouteDescription { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool RouteIsLive { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool ShowHostKeyboard { get; set; }

    public bool Saved { get; private set; }

    public string SettingsPath => _session.LocalSettingsPath;

    // ---- printer ----

    public PrinterOutput Output
    {
        get => _printer.Output;
        set => Edit(() => _printer.Output = value, nameof(Output), nameof(IsNetwork));
    }

    public bool IsNetwork => _printer.Output == PrinterOutput.Tcp;

    public PrinterLanguage Language
    {
        get => _printer.Language;
        set => Edit(() => _printer.Language = value, nameof(Language), nameof(DarknessText), nameof(SpeedText));
    }

    public int Dpi
    {
        get => _printer.Dpi;
        set => Edit(() => _printer.Dpi = value, nameof(Dpi), nameof(OffsetText));
    }

    public int Rotation
    {
        get => _printer.Rotation;
        set => Edit(() => _printer.Rotation = value, nameof(Rotation));
    }

    public string Host
    {
        get => _printer.Host ?? string.Empty;
        set => Edit(() => _printer.Host = string.IsNullOrWhiteSpace(value) ? null : value.Trim(), nameof(Host));
    }

    public string PortText => _printer.Port.ToString(CultureInfo.InvariantCulture);

    public string DarknessText => _printer.Darkness is { } d ? d.ToString(CultureInfo.InvariantCulture) : "Printer's own";

    public string SpeedText => _printer.Speed is { } s ? s.ToString(CultureInfo.InvariantCulture) : "Printer's own";

    partial void OnSelectedPrinterChanged(PrinterRow? value)
    {
        if (!_ready || value is null)
        {
            return;
        }

        _printer.Queue = value.Name;
        if (value.Printer.Dpi is { } dpi && dpi != _printer.Dpi)
        {
            _printer.Dpi = dpi;
            OnPropertyChanged(nameof(Dpi));
            Status = $"Resolution set to {dpi} dpi from the printer's name.";
        }

        if (_printer.Output is PrinterOutput.Png or PrinterOutput.File or PrinterOutput.Tcp)
        {
            _printer.Output = PrinterOutput.Auto;
            OnPropertyChanged(nameof(Output));
            OnPropertyChanged(nameof(IsNetwork));
        }

        Refresh();
    }

    partial void OnSelectedStationChanged(StationProfile? value)
    {
        ListTest = null;
        OnPropertyChanged(nameof(ReadsDatabase));
        OnPropertyChanged(nameof(StationListNote));
        OnPropertyChanged(nameof(OwnFileHelp));
        Refresh();
    }

    partial void OnSelectedStockChanged(StockSpec? value) => OnPropertyChanged(nameof(OffsetText));

    partial void OnItemsPathChanged(string value)
    {
        ListTest = null;
        OnPropertyChanged(nameof(ReadsDatabase));
        Refresh();
    }

    // ---- product list ----

    /// <summary>
    /// Where the chosen station's products come from, as its file says. That is set for
    /// every computer at the station, on the Design screen's Station tab (D14), so this
    /// screen only says it. A database is named as the station's file names it: never with
    /// a password, which each computer keeps.
    /// </summary>
    public string StationListNote => SelectedStation is not { } station
        ? string.Empty
        : station.Products switch
        {
            { HasList: false } => $"{station.Name} has no product list yet.",
            { Kind: ProductSourceKind.Odbc, Odbc: { } odbc } => $"{station.Name} reads its products from a database: {odbc.Connection}",
            { } file => $"{station.Name} reads its products from the file {_config.ResolvePath(file.Path)}",
        };

    /// <summary>
    /// What a file chosen here does. It takes the place of the station's list on this
    /// computer alone, with the station's columns, so for a station reading a database it
    /// says that this computer then stops reading the database.
    /// </summary>
    public string OwnFileHelp => SelectedStation?.Products.Kind == ProductSourceKind.Odbc
        ? "Only to print from a file in place of the database, on this computer alone: while one is chosen, this computer does not read the database, and the station's other computers still do. The file's columns are matched as the station's are."
        : "Only when the station's file arrives somewhere else on this machine. Its columns are matched as the station's are.";

    /// <summary>Whether the chosen station reads its products from a database, whose user's password this computer keeps.</summary>
    public bool ReadsDatabase => SelectedStation?.Products.Kind == ProductSourceKind.Odbc && string.IsNullOrWhiteSpace(ItemsPath);

    /// <summary>
    /// A database password typed to replace the one saved, set by the window from its
    /// password field. Empty keeps the saved one. Encrypted for this computer on Save.
    /// </summary>
    public string NewDatabasePassword
    {
        get;
        set
        {
            field = value;
            ListTest = null;
        }
    } = string.Empty;

    public string DatabasePasswordHint => HasSavedDatabasePassword ? "Saved; type to replace it" : "None saved";

    /// <summary>Whether this computer keeps a database password, which it may be told to forget.</summary>
    public bool HasSavedDatabasePassword => _savedDatabasePassword is not null;

    /// <summary>Forget the saved database password, on Save; the window empties its field.</summary>
    [RelayCommand]
    public void ForgetDatabasePassword()
    {
        _savedDatabasePassword = null;
        NewDatabasePassword = string.Empty;
        OnPropertyChanged(nameof(DatabasePasswordHint));
        OnPropertyChanged(nameof(HasSavedDatabasePassword));
    }

    /// <summary>What Test read, or why it could not, or null before a Test.</summary>
    [ObservableProperty]
    public partial string? ListTest { get; set; }

    /// <summary>
    /// Read the product list as these settings would, the password as typed or as saved,
    /// away from the screen, and say what came back, before anything is saved.
    /// </summary>
    [RelayCommand]
    private async Task TestListAsync()
    {
        if (SelectedStation is null)
        {
            return;
        }

        ProductSourceSpec spec = Station().Products;
        if (spec.Odbc is { } odbc)
        {
            odbc.ProtectedPassword = NewDatabasePassword.Length > 0 ? SecretStore.Protect(NewDatabasePassword, SecretUse.Database) : _savedDatabasePassword;
        }

        ListTest = "Reading the list...";
        ListTest = (await ItemListTest.RunAsync(_config, spec)).Said;
    }

    [RelayCommand]
    private void RefreshPrinters() => LoadPrinters();

    private void LoadPrinters()
    {
        Printers.Clear();
        foreach (InstalledPrinter p in new PrinterCatalog().Printers)
        {
            Printers.Add(new PrinterRow(p));
        }

        SelectedPrinter = Printers.FirstOrDefault(p => p.Name.Equals(_printer.Queue, StringComparison.OrdinalIgnoreCase));
        Status = Printers.Count == 0 ? "No printers are installed on this machine." : $"{Printers.Count} printer(s) on this machine.";
    }

    [RelayCommand]
    private void Darkness(string change) => Edit(() => _printer.Darkness = Bump(_printer.Darkness, change, LabelEncoderRange(e => e.DarknessRange)), nameof(DarknessText));

    [RelayCommand]
    private void Speed(string change) => Edit(() => _printer.Speed = Bump(_printer.Speed, change, LabelEncoderRange(e => e.SpeedRange)), nameof(SpeedText));

    private (int Min, int Max) LabelEncoderRange(Func<ILabelEncoder, (int, int)?> range)
    {
        PrinterLanguage language = _printer.Language != PrinterLanguage.Auto
            ? _printer.Language
            : SelectedPrinter?.Printer.Language ?? PrinterLanguage.Sbpl;
        return LabelEncoders.TryGet(language, out ILabelEncoder? e) && range(e!) is { } r ? r : (1, 10);
    }

    private static int? Bump(int? value, string change, (int Min, int Max) range) => change switch
    {
        "clear" => null,
        "+" => Math.Min(range.Max, (value ?? ((range.Min + range.Max) / 2)) + 1),
        "-" => Math.Max(range.Min, (value ?? ((range.Min + range.Max) / 2)) - 1),
        _ => value,
    };

    // ---- the network printer's address, typed on the on-screen keypad ----

    [RelayCommand]
    private void HostKey(string key) => Host += key;

    [RelayCommand]
    private void HostBackspace() => Host = Host.Length > 0 ? Host[..^1] : string.Empty;

    [RelayCommand]
    private void ToggleHostKeyboard() => ShowHostKeyboard = !ShowHostKeyboard;

    [RelayCommand]
    private void Port(string change) => Edit(
        () => _printer.Port = change == "+" ? Math.Min(65535, _printer.Port + 1) : change == "-" ? Math.Max(1, _printer.Port - 1) : 9100,
        nameof(PortText));

    // ---- alignment, per stock ----

    /// <summary>Where labels on the selected stock sit, as the operator sees it.</summary>
    public string OffsetText
    {
        get
        {
            if (SelectedStock is null)
            {
                return string.Empty;
            }

            (Length x, Length y) = _printer.OffsetFor(SelectedStock.Id);
            return $"{Describe(x, "right", "left")}   ·   {Describe(y, "down", "up")}";
        }
    }

    private string Describe(Length offset, string positive, string negative)
    {
        int dots = offset.ToDots(_printer.Dpi);
        if (dots == 0)
        {
            return $"0 {positive}/{negative}";
        }

        int n = Math.Abs(dots);
        return $"{n} {(n == 1 ? "dot" : "dots")} {(dots > 0 ? positive : negative)} ({Math.Abs(offset.Inches) * 25.4:0.00} mm)";
    }

    [RelayCommand]
    private void Nudge(string direction)
    {
        if (SelectedStock is not { } stock)
        {
            return;
        }

        Edit(
            () =>
            {
                Calibration c = CalibrationFor(stock);
                double step = Step / (double)_printer.Dpi;
                switch (direction)
                {
                    case "left":
                        c.OffsetX = Length.FromInches(Math.Round(c.OffsetX.Inches - step, 5));
                        break;
                    case "right":
                        c.OffsetX = Length.FromInches(Math.Round(c.OffsetX.Inches + step, 5));
                        break;
                    case "up":
                        c.OffsetY = Length.FromInches(Math.Round(c.OffsetY.Inches - step, 5));
                        break;
                    case "down":
                        c.OffsetY = Length.FromInches(Math.Round(c.OffsetY.Inches + step, 5));
                        break;
                }
            },
            nameof(OffsetText));
    }

    [RelayCommand]
    private void ResetAlignment()
    {
        if (SelectedStock is { } stock)
        {
            Edit(() => _printer.Calibration.Remove(stock.Id), nameof(OffsetText));
        }
    }

    /// <summary>The stock's own calibration, created from the station-wide offset the first time it is nudged.</summary>
    private Calibration CalibrationFor(StockSpec stock)
    {
        if (!_printer.Calibration.TryGetValue(stock.Id, out Calibration? c))
        {
            c = new Calibration { OffsetX = _printer.OffsetX, OffsetY = _printer.OffsetY };
            _printer.Calibration[stock.Id] = c;
        }

        return c;
    }

    // ---- test prints: the settings as edited, before they are saved ----

    [RelayCommand]
    private void PrintTestPattern() => TestPrint(pattern: true);

    [RelayCommand]
    private void PrintTestLabel() => TestPrint(pattern: false);

    private void TestPrint(bool pattern)
    {
        StationProfile station = Station();
        PrintRoute route = LabelSinks.Resolve(_config, station, _catalog);
        IReadOnlyList<Product> products = _session.Products.Count > 0 ? _session.Products : ProductLoader.Load(_config, station).Products;
        Product product = products.FirstOrDefault() ?? Product.FromFields("000000", new Dictionary<string, string> { ["name"] = "Test" });
        TemplateSpec design = TemplateSelection.For(_config, station, product);
        if (SelectedStock is { } stock && pattern)
        {
            design = _config.Templates.FirstOrDefault(t => t.Stock == stock) ?? design;
        }

        // The pattern prints the item number and nothing of the facts, so what holds a
        // product's label, such as an offline copy of the facts gone too old, does not hold
        // it: aligning the printer is what a technician does while the facts are away.
        TemplateSpec template = pattern ? TestPattern.For(design.Stock, _printer.Dpi) : design;
        Product printed = pattern ? Product.FromFields(product.Code, product.Fields) : product;
        LabelRender render = new LabelRenderer(_config).Render(station, template, printed, DateTime.Today);
        if (!render.Printable)
        {
            Status = $"Not printed: {render.WhyNotPrintable}";
            return;
        }

        PrintOutcome outcome = route.Sink.Print(render, 1);
        Status = outcome.Ok ? $"Test {(pattern ? "pattern" : "label")}: {outcome.Message}" : $"NOT PRINTED: {outcome.Message}";
    }

    // ---- PIN ----

    /// <summary>What opening settings will ask for once saved.</summary>
    public string PinStatus => _pin switch
    {
        LocalSettings.NoPin => "No PIN: settings open straight away on this computer.",
        null when !string.IsNullOrEmpty(_config.SettingsPin) => "The shared PIN is asked for (set for every station in the configuration).",
        null => "No PIN: settings open straight away on this computer.",
        _ => "A PIN is asked for before settings open on this computer.",
    };

    /// <summary>Set by the view after asking for the new PIN twice.</summary>
    public void SetPin(string pin)
    {
        _pin = LocalSettings.HashPin(pin);
        OnPropertyChanged(nameof(PinStatus));
        Status = "New PIN set; it takes effect when you save.";
    }

    [RelayCommand]
    private void RemovePin()
    {
        _pin = LocalSettings.NoPin;
        OnPropertyChanged(nameof(PinStatus));
        Status = "PIN removed; it takes effect when you save.";
    }

    [RelayCommand]
    private void UseSharedPin()
    {
        _pin = null;
        OnPropertyChanged(nameof(PinStatus));
        Status = "This computer will follow the shared setting when you save.";
    }

    public bool HasSharedPin => !string.IsNullOrEmpty(_config.SettingsPin);

    // ---- save ----

    [RelayCommand]
    private void Save() => TrySave();

    /// <summary>Saves this computer's settings; false, with <see cref="Status"/> saying why, when they were not saved.</summary>
    public bool TrySave()
    {
        if (ConfigLoader.ValidatePrinter(_printer).FirstOrDefault(i => i.Severity == IssueSeverity.Error) is { } problem)
        {
            Status = $"Not saved: {problem.Message}";
            Section = "Printer";
            return false;
        }

        var settings = new LocalSettings
        {
            Station = SelectedStation?.Id,
            Printer = DesignStore.Clone(_printer),
            ItemsPath = string.IsNullOrWhiteSpace(ItemsPath) ? null : ItemsPath,
            DatabasePassword = NewDatabasePassword.Length > 0 ? SecretStore.Protect(NewDatabasePassword, SecretUse.Database) : _savedDatabasePassword,
            SettingsPin = _pin,

            // Set on the Sharing screen, not here: kept as it is on disk.
            Shared = LocalSettings.Load(SettingsPath, out _).Shared,
        };

        try
        {
            _session.SaveLocal(settings);
            Saved = true;
            Status = $"Saved to {SettingsPath}";
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Status = $"Not saved: {ex.Message}";
            return false;
        }
    }

    [RelayCommand]
    private void ShowSection(string section) => Section = section;

    private StationProfile Station()
    {
        StationProfile shared = SelectedStation ?? _config.Stations[0];
        StationProfile station = DesignStore.Clone(shared);
        station.Printer = DesignStore.Clone(_printer);
        if (!string.IsNullOrWhiteSpace(ItemsPath))
        {
            station.Products.Kind = ProductSourceKind.Csv;
            station.Products.Path = ItemsPath;
        }

        return station;
    }

    private void Edit(Action change, params string[] properties)
    {
        change();
        foreach (string p in properties)
        {
            OnPropertyChanged(p);
        }

        Refresh();
    }

    /// <summary>The route these settings would take, shown live as they change.</summary>
    private void Refresh()
    {
        if (!_ready)
        {
            return;
        }

        PrintRoute route = LabelSinks.Resolve(_config, Station(), _catalog);
        RouteDescription = route.Sink.Description;
        RouteIsLive = route.Sink.IsLive;
        Warnings.Clear();
        foreach (string w in route.Warnings)
        {
            Warnings.Add(w);
        }

        foreach (ConfigIssue issue in ConfigLoader.ValidatePrinter(_printer))
        {
            Warnings.Add(issue.Message);
        }
    }
}
