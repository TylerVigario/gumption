using Gumption.Configuration;
using Gumption.Data;
using Gumption.Printing;
using Gumption.Rendering;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Gumption.Station.Services;

/// <summary>
/// Command-line options: <c>--config &lt;path&gt;</c>, <c>--station &lt;id&gt;</c>,
/// <c>--settings &lt;path&gt;</c>, and <c>--design</c> for the Design screen alone.
/// </summary>
public sealed class LabelAppOptions
{
    public string? Config { get; set; }

    public string? Station { get; set; }

    /// <summary>This machine's settings file; ProgramData by default.</summary>
    public string? Settings { get; set; }

    /// <summary>Open the Design screen on its own, as at a desk, rather than the station screen.</summary>
    public bool Design { get; set; }

    /// <summary>This machine's settings file, as <see cref="Settings"/> asks or the default.</summary>
    public string SettingsPath => Settings is { Length: > 0 } p ? Path.GetFullPath(p) : LocalSettings.DefaultPath;
}

/// <summary>
/// The loaded state of one station: configuration, products, renderer and printer.
/// Reloadable, so a configuration or data change needs no restart.
/// </summary>
public sealed class LabelSession(IOptions<LabelAppOptions> options, ILogger<LabelSession> logger)
{
    public LabelConfig? Config { get; private set; }

    public StationProfile? Station { get; private set; }

    public IReadOnlyList<Product> Products { get; private set; } = [];

    public IReadOnlyList<ConfigIssue> Issues { get; private set; } = [];

    public IReadOnlyList<string> DataProblems { get; private set; } = [];

    /// <summary>
    /// When the facts came from this station's offline copy, because the facts source
    /// could not be read: when that copy was last confirmed current. Null when the
    /// source was read.
    /// </summary>
    public DateTimeOffset? FactsCopyConfirmed { get; private set; }

    public LabelRenderer? Renderer { get; private set; }

    public ILabelSink? Sink { get; private set; }

    /// <summary>Things about the printer route worth showing, e.g. a resolution mismatch.</summary>
    public IReadOnlyList<string> RouteWarnings { get; private set; } = [];

    public PrintLog? Log { get; private set; }

    public string ConfigPath { get; private set; } = string.Empty;

    /// <summary>This machine's settings, as loaded. The settings screen edits a copy and saves it back.</summary>
    public LocalSettings Local { get; private set; } = new();

    public string LocalSettingsPath => options.Value.SettingsPath;

    public bool Ready => Config is not null && Station is not null && Renderer is not null && Sink is not null;

    /// <summary>
    /// Where the configuration is looked for, in order: <c>--config</c>; the ProgramData
    /// copy a site would edit; <c>config\gumption.jsonc</c> in the working folder or a
    /// folder above it, which in a source tree is the repository's own; the copy shipped
    /// beside the executable.
    /// </summary>
    /// <remarks>
    /// The working folder comes before the executable's so that, run from a source tree,
    /// the Design screen saves into the repository's configuration, not into the copy the
    /// build put beside the executable, which the next build overwrites.
    /// </remarks>
    public static string ResolveConfigPath(string? explicitPath)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return Path.GetFullPath(explicitPath);
        }

        string programData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Gumption", "gumption.jsonc");
        if (File.Exists(programData))
        {
            return programData;
        }

        for (string? dir = Environment.CurrentDirectory; dir is not null; dir = Path.GetDirectoryName(dir))
        {
            string candidate = Path.Combine(dir, "config", "gumption.jsonc");
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        return Path.Combine(AppContext.BaseDirectory, "config", "gumption.jsonc");
    }

    public void Load()
    {
        Config = null;
        Station = null;
        Renderer = null;
        Sink = null;
        Log = null;
        Products = [];
        DataProblems = [];
        FactsCopyConfirmed = null;

        ConfigPath = ResolveConfigPath(options.Value.Config);
        logger.LogInformation("Loading configuration from {Path}", ConfigPath);

        LoadResult result = ConfigLoader.Load(ConfigPath);
        Issues = result.Issues;
        if (!result.Ok)
        {
            logger.LogError("Configuration has {Count} error(s)", result.Issues.Count(i => i.Severity == IssueSeverity.Error));
            return;
        }

        LabelConfig config = result.Config!;
        Local = LocalSettings.Load(LocalSettingsPath, out string? localError);
        if (localError is not null)
        {
            Issues = [.. Issues, new ConfigIssue(IssueSeverity.Warning, "settings", localError)];
            logger.LogWarning("{Error}", localError);
        }

        // This machine's settings, applied to a copy of its station: which station it is,
        // its printer, where its product file lands.
        StationProfile? station = Local.Apply(config, options.Value.Station);
        if (station is null)
        {
            string? asked = options.Value.Station ?? Local.Station ?? config.DefaultStation;
            Issues = [.. Issues, new ConfigIssue(IssueSeverity.Error, "station", $"no station \"{asked}\" in the configuration")];
            return;
        }

        ProductLoadResult products;
        try
        {
            products = LoadProducts(config, station);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Issues = [.. Issues, new ConfigIssue(IssueSeverity.Error, $"stations[{station.Id}].products", ex.Message)];
            logger.LogError(ex, "Products could not be loaded");
            return;
        }

        Config = config;
        Station = station;
        Products = products.Products;
        DataProblems = products.Problems;
        FactsCopyConfirmed = products.FactsCopyConfirmed;
        if (FactsCopyConfirmed is { } confirmed)
        {
            logger.LogWarning("Printing from the offline copy of the facts, last confirmed current at {Confirmed}", confirmed);
        }
        Renderer = new LabelRenderer(config);
        PrintRoute route = LabelSinks.Resolve(config, station);
        Sink = route.Sink;
        RouteWarnings = route.Warnings;
        foreach (string warning in route.Warnings)
        {
            logger.LogWarning("Printer route: {Warning}", warning);
        }

        Log = station.PrintLog is { } log ? new PrintLog(config.ResolvePath(log)) : null;

        logger.LogInformation("Station {Station}: {Count} products, sink: {Sink}", station.Id, Products.Count, Sink.Description);
    }

    /// <summary>
    /// The station's products, with its facts source behind an offline copy: kept on
    /// every read, printed from when the source cannot be read.
    /// </summary>
    private ProductLoadResult LoadProducts(LabelConfig config, StationProfile station)
    {
        ProductSourceSpec spec = station.Products;
        IFactsSource? facts = ProductSources.Facts(config, spec);
        if (facts is not null)
        {
            string folder = spec.Offline.Folder is { Length: > 0 } f
                ? config.ResolvePath(f)
                : Path.Combine(Path.GetDirectoryName(LocalSettingsPath)!, "facts", station.Id);
            facts = new OfflineFactsSource(facts, new FactsCopyStore(folder), spec.Offline, TimeProvider.System);
        }

        return ProductLoader.Load(spec, ProductSources.Items(config, spec), facts);
    }

    /// <summary>Save this machine's settings and load everything again with them.</summary>
    public void SaveLocal(LocalSettings settings)
    {
        settings.Save(LocalSettingsPath);
        logger.LogInformation("Saved this machine's settings to {Path}", LocalSettingsPath);
        Load();
    }
}
