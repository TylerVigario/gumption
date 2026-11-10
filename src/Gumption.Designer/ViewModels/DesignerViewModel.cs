using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gumption.Designer.ViewModels;

/// <summary>Command-line options: <c>--config &lt;path&gt;</c>.</summary>
public sealed class DesignerOptions
{
    public string? Config { get; set; }
}

/// <summary>
/// The designer: stocks and templates, the elements of the selected template, a live
/// preview rendered exactly as a station would print it, validation as you go, and a
/// preflight of every product against the design.
/// </summary>
public sealed partial class DesignerViewModel : ObservableObject
{
    private static readonly string[] KnownFields =
    [
        "{name}", "{price:0.00}", "{weight}", "{ingredients}", "{allergens}", "{warnings}", "{itemNumber}",
        "{packDate:yyjjj}", "{packDate:MM/dd/yy}", "{bestBy:MM/dd/yy}", "{station.packagedAt}", "{station.facilityStatement}",
    ];

    private readonly ILogger<DesignerViewModel> _logger;
    private readonly string? _requestedConfig;
    private readonly DispatcherTimer _refresh;
    private readonly HashSet<object> _dirty = new(ReferenceEqualityComparer.Instance);
    private readonly List<string> _pendingDeletes = [];
    private readonly Dictionary<string, IReadOnlyList<Product>> _products = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ImageSource?> _art = new(StringComparer.OrdinalIgnoreCase);
    private bool _loading;

    public DesignerViewModel(IOptions<DesignerOptions> options, ILogger<DesignerViewModel> logger)
    {
        _logger = logger;
        _requestedConfig = options.Value.Config;
        _refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
        _refresh.Tick += (_, _) =>
        {
            _refresh.Stop();
            Refresh();
        };
    }

    /// <summary>Raised when the label's size on the canvas changes, so the view can fit it to the window.</summary>
    public event EventHandler? CanvasResized;

    /// <summary>Asked before discarding unsaved work. The window supplies the dialog.</summary>
    public Func<string, bool> Confirm { get; set; } = _ => true;

    public LabelConfig? Config { get; private set; }

    public string ConfigPath { get; private set; } = string.Empty;

    public ObservableCollection<TemplateSpec> Templates { get; } = [];

    public ObservableCollection<StockSpec> Stocks { get; } = [];

    public ObservableCollection<ZoneViewModel> Zones { get; } = [];

    public ObservableCollection<StationProfile> Stations { get; } = [];

    public ObservableCollection<Product> Products { get; } = [];

    public ObservableCollection<string> Issues { get; } = [];

    public ObservableCollection<string> PreflightLines { get; } = [];

    // ---- choices for the property panel ----

    public static IReadOnlyList<ZoneType> ZoneTypes { get; } = Enum.GetValues<ZoneType>();

    public static IReadOnlyList<HorizontalAlign> Aligns { get; } = Enum.GetValues<HorizontalAlign>();

    public static IReadOnlyList<VerticalAlign> VAligns { get; } = Enum.GetValues<VerticalAlign>();

    public static IReadOnlyList<ImageStretch> Stretches { get; } = Enum.GetValues<ImageStretch>();

    public static IReadOnlyList<BarcodeSymbology> Symbologies { get; } = Enum.GetValues<BarcodeSymbology>();

    public static IReadOnlyList<int> Rotations { get; } = [0, 90, 270];

    public static IReadOnlyList<string> Weights { get; } = ["Light", "Normal", "Medium", "SemiBold", "Bold", "ExtraBold", "Black"];

    public static IReadOnlyList<string> FontStretches { get; } =
        ["UltraCondensed", "ExtraCondensed", "Condensed", "SemiCondensed", "Normal", "SemiExpanded", "Expanded"];

    public static IReadOnlyList<string> FontFamilies { get; } =
        [.. Fonts.SystemFontFamilies.Select(f => f.Source).Order(StringComparer.OrdinalIgnoreCase)];

    public IReadOnlyList<string> Fields => KnownFields;

    // ---- state ----

    [ObservableProperty]
    public partial TemplateSpec? SelectedTemplate { get; set; }

    [ObservableProperty]
    public partial StockSpec? SelectedStock { get; set; }

    [ObservableProperty]
    public partial ZoneViewModel? SelectedZone { get; set; }

    [ObservableProperty]
    public partial StationProfile? SelectedStation { get; set; }

    [ObservableProperty]
    public partial Product? SelectedProduct { get; set; }

    [ObservableProperty]
    public partial double Zoom { get; set; } = 1.4;

    [ObservableProperty]
    public partial ImageSource? Preview { get; set; }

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

    [ObservableProperty]
    public partial string PreflightSummary { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunPreflightCommand))]
    public partial bool IsPreflightRunning { get; set; }

    [ObservableProperty]
    public partial bool ShowOutlines { get; set; } = true;

    [ObservableProperty]
    public partial string? StockError { get; set; }

    public string Title => $"Gumption Designer: {Path.GetFileName(ConfigPath)}{(IsDirty ? " *" : string.Empty)}";

    // ---- loading ----

    public static string ResolveConfigPath(string? requested)
    {
        if (!string.IsNullOrWhiteSpace(requested))
        {
            return Path.GetFullPath(requested);
        }

        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
        {
            for (string? dir = start; dir is not null; dir = Path.GetDirectoryName(dir))
            {
                string candidate = Path.Combine(dir, "config", "gumption.jsonc");
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return Path.Combine(Environment.CurrentDirectory, "config", "gumption.jsonc");
    }

    [RelayCommand]
    public void Reload()
    {
        if (IsDirty && !Confirm("Discard unsaved changes and reload from disk?"))
        {
            return;
        }

        _loading = true;
        try
        {
            ConfigPath = ResolveConfigPath(_requestedConfig);
            LoadResult result = ConfigLoader.Load(ConfigPath);
            Config = result.Config;
            _dirty.Clear();
            _pendingDeletes.Clear();
            _products.Clear();
            _art.Clear();
            Templates.Clear();
            Stocks.Clear();
            Stations.Clear();
            Zones.Clear();
            PreflightLines.Clear();
            PreflightSummary = string.Empty;

            if (Config is null)
            {
                Issues.Clear();
                foreach (ConfigIssue issue in result.Issues)
                {
                    Issues.Add(issue.ToString());
                }

                Status = $"Could not load {ConfigPath}";
                return;
            }

            if (Config.DesignFolder is null)
            {
                Status = "This configuration has no designFolder; designs cannot be saved until it has one.";
            }

            foreach (StockSpec s in Config.Stocks)
            {
                Stocks.Add(s);
            }

            foreach (TemplateSpec t in Config.Templates)
            {
                Templates.Add(t);
            }

            foreach (StationProfile s in Config.Stations)
            {
                Stations.Add(s);
            }

            SelectedStation = Stations.FirstOrDefault();
            SelectedTemplate = Templates.FirstOrDefault();
            SelectedStock = SelectedTemplate?.Stock is { IsMissing: false } stock ? stock : Stocks.FirstOrDefault();
            IsDirty = false;
            Status = $"Loaded {Templates.Count} design(s) and {Stocks.Count} stock(s) from {Config.DesignFolderPath ?? ConfigPath}";
        }
        finally
        {
            _loading = false;
            OnPropertyChanged(nameof(Title));
            Refresh();
        }
    }

    partial void OnSelectedStationChanged(StationProfile? value)
    {
        Products.Clear();
        foreach (Product p in ProductsFor(value))
        {
            Products.Add(p);
        }

        SelectedProduct = Products.FirstOrDefault();
    }

    private IReadOnlyList<Product> ProductsFor(StationProfile? station)
    {
        if (station is null || Config is null)
        {
            return [Placeholder()];
        }

        if (!_products.TryGetValue(station.Id, out IReadOnlyList<Product>? list))
        {
            try
            {
                list = ProductLoader.Load(Config, station).Products;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _logger.LogWarning(ex, "Products for {Station} could not be read", station.Id);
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

    partial void OnSelectedProductChanged(Product? value) => ScheduleRefresh();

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

        PreflightLines.Clear();
        PreflightSummary = string.Empty;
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
    }

    partial void OnSelectedStockChanged(StockSpec? value) => OnStockPropertiesChanged();

    private ZoneViewModel Wrap(ZoneSpec zone)
    {
        var vm = new ZoneViewModel(zone);
        vm.Changed += (_, _) => MarkDirty(SelectedTemplate!);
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
                Status = $"Stations refer to \"{t.Id}\" -- update their configuration to \"{id}\" too, or validation will fail.";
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
        foreach (string p in new[] { nameof(TemplateId), nameof(TemplateName), nameof(TemplateStockId), nameof(TemplateNotes), nameof(TemplateBackground), nameof(WeightFormatsText) })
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
            : $"{SelectedStock.Width.ToDots(SelectedStation.Printer.Dpi)} x {SelectedStock.Height.ToDots(SelectedStation.Printer.Dpi)} dots at {SelectedStation.Printer.Dpi} dpi";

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

        edit(s);
        StockError = null;
        Config!.ResolveStocks();
        MarkDirty(s);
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

        StockSpec stock = SelectedStock ?? Stocks.FirstOrDefault() ?? AddStock();
        var template = new TemplateSpec
        {
            Id = UniqueId("design", Templates.Select(t => t.Id)),
            Name = "New design",
            StockId = stock.Id,
            // No form is assumed: the token asks the designer for one until it is written.
            WeightFormats = new(StringComparer.OrdinalIgnoreCase) { ["FW"] = "{netQuantity}" },
        };
        AddTemplate(template);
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

        string[] users = [.. Config.Stations.Where(s => s.Template.Equals(t.Id, StringComparison.OrdinalIgnoreCase) || s.TemplateCodes.ContainsValue(t.Id)).Select(s => s.Name)];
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
        if (t.SourceFile is not null)
        {
            _pendingDeletes.Add(t.SourceFile);
        }

        IsDirty = true;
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
        if (s.SourceFile is not null)
        {
            _pendingDeletes.Add(s.SourceFile);
        }

        IsDirty = true;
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
        double w = Math.Min(stockW - 8, type is ZoneType.Text or ZoneType.Barcode ? 192 : 96);
        double h = Math.Min(stockH - 8, type switch { ZoneType.Text => 24, ZoneType.Barcode => 40, ZoneType.Box => 4, _ => 48 });

        // Stagger new elements down the label so they do not land on top of each other.
        double y = 8 + (t.Zones.Count * 16 % Math.Max(16, stockH - h - 16));
        var zone = new ZoneSpec
        {
            Id = UniqueId(kind.ToLowerInvariant(), t.Zones.Select(z => z.Id)),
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
                zone.Face = new FaceConfig { Family = "Arial", ExpectFile = "arial.ttf" };
                zone.MinSize = Length.FromPoints(6);
                zone.MaxSize = Length.FromPoints(24);
                zone.Align = HorizontalAlign.Center;
                break;
            case ZoneType.Barcode:
                zone.Text = "{itemNumber}";
                zone.NarrowBar = Length.FromInches(0.0066);
                break;
            case ZoneType.Image:
                zone.Image = "assets/image.png";
                zone.ImageRequired = false;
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

    [RelayCommand]
    private void PinFaceFile() => SelectedZone?.PinFaceFile();

    public void Nudge(double dx, double dy)
    {
        if (SelectedZone is { } z)
        {
            z.MoveBy(dx, dy);
            z.Snap();
        }
    }

    // ---- save ----

    private bool CanSave() => IsDirty;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save()
    {
        if (Config is null)
        {
            return;
        }

        if (Config.DesignFolder is null)
        {
            Status = "Not saved: the configuration has no designFolder.";
            return;
        }

        try
        {
            int files = 0;
            foreach (StockSpec s in Stocks.Where(_dirty.Contains))
            {
                DesignStore.Save(Config, s);
                files++;
            }

            foreach (TemplateSpec t in Templates.Where(_dirty.Contains))
            {
                DesignStore.Save(Config, t);
                files++;
            }

            foreach (string path in _pendingDeletes)
            {
                DesignStore.Delete(path);
            }

            Status = $"Saved {files} file(s){(_pendingDeletes.Count > 0 ? $", removed {_pendingDeletes.Count}" : string.Empty)} in {Config.DesignFolderPath}";
            _dirty.Clear();
            _pendingDeletes.Clear();
            IsDirty = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Status = $"Not saved: {ex.Message}";
            _logger.LogError(ex, "Save failed");
        }
    }

    public bool ConfirmClose()
    {
        if (!IsDirty)
        {
            return true;
        }

        return Confirm("There are unsaved changes. Close without saving?");
    }

    // ---- preview, validation, preflight ----

    private void MarkDirty(object design)
    {
        if (_loading)
        {
            return;
        }

        _dirty.Add(design);
        IsDirty = true;
        ScheduleRefresh();
    }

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

        if (Config is null || SelectedTemplate is not { } t)
        {
            Preview = null;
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
            RenderSummary = $"No stock \"{t.StockId}\" -- choose one on the Design tab.";
            return;
        }

        try
        {
            // Rendered with no calibration, so the preview lines up with the design's own
            // coordinates; calibration belongs to a station, not to the design.
            StationProfile station = PreviewStation();
            Product product = SelectedProduct ?? Placeholder();
            LabelRender render = new LabelRenderer(Config).Render(station, t, product, DateTime.Today);
            Preview = render.Bitmap?.ToBitmapSource(render.Dpi, Colors.Transparent);

            foreach (ZoneViewModel z in Zones)
            {
                ZoneOutcome? o = render.Zones.FirstOrDefault(x => ReferenceEquals(t.Zones.FirstOrDefault(zz => zz.Id == x.ZoneId), z.Zone));
                z.Problem = o is { Status: ZoneStatus.Refused or ZoneStatus.Missing } ? o.Detail : null;
            }

            int problems = render.Problems.Count();
            RenderSummary = problems == 0
                ? $"Prints for {product.Name} at {station.Printer.Dpi} dpi ({render.Bitmap?.Width} x {render.Bitmap?.Height} dots)"
                : $"Will not print for {product.Name}: {problems} element(s) refused -- see the element list";
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException)
        {
            Preview = null;
            RenderSummary = $"Preview failed: {ex.Message}";
            _logger.LogWarning(ex, "Preview failed");
        }
    }

    private StationProfile PreviewStation()
    {
        StationProfile? source = SelectedStation;
        return new StationProfile
        {
            Id = source?.Id ?? "preview",
            Name = source?.Name ?? "Preview",
            Template = SelectedTemplate!.Id,
            Values = source?.Values ?? new(StringComparer.OrdinalIgnoreCase),
            Printer = new PrinterProfile { Dpi = source?.Printer.Dpi ?? 305 },
            Products = source?.Products ?? new ProductSourceSpec { Path = string.Empty },
        };
    }

    private void Validate()
    {
        Issues.Clear();
        if (Config is null)
        {
            return;
        }

        string? template = SelectedTemplate is { } t ? $"templates[{t.Id}]" : null;
        string? stock = SelectedStock is { } s ? $"stocks[{s.Id}]" : null;
        foreach (ConfigIssue issue in ConfigLoader.Validate(Config))
        {
            if ((template is not null && issue.Where.StartsWith(template, StringComparison.OrdinalIgnoreCase)) ||
                (stock is not null && issue.Where.StartsWith(stock, StringComparison.OrdinalIgnoreCase)) ||
                issue.Where.StartsWith("stations", StringComparison.OrdinalIgnoreCase))
            {
                Issues.Add(issue.ToString());
            }
        }
    }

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
        PreflightSummary = "Checking every product...";
        PreflightLines.Clear();

        // A snapshot, so editing can carry on while it runs.
        TemplateSpec snapshot = DesignStore.Clone(t);
        snapshot.Stock = t.Stock;
        StationProfile preview = PreviewStation();
        IReadOnlyList<Product> products = ProductsFor(station);
        LabelConfig config = Config;

        try
        {
            IReadOnlyList<PreflightRow> rows = await Task.Run(() => Preflight.Run(config, preview, products, snapshot));
            int ok = rows.Count(r => r.Status == PreflightStatus.Ok);
            int review = rows.Count(r => r.Status == PreflightStatus.Review);
            int blocked = rows.Count(r => r.Status == PreflightStatus.Blocked);
            PreflightSummary = $"{station.Name}: {ok} ok, {review} to review, {blocked} cannot print -- of {rows.Count}";

            foreach (PreflightRow r in rows.Where(r => r.Status == PreflightStatus.Blocked).Take(200))
            {
                PreflightLines.Add($"{r.Product.Code}  {r.Product.Name}: {r.Findings.FirstOrDefault()}");
            }
        }
        finally
        {
            IsPreflightRunning = false;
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
            image = null;
            if (File.Exists(full))
            {
                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.DecodePixelWidth = 1000;
                bmp.UriSource = new Uri(full);
                bmp.EndInit();
                bmp.Freeze();
                image = bmp;
            }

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
