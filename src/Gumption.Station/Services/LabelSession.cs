using Gumption.Configuration;
using Gumption.Data;
using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Sharing;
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

    /// <summary>
    /// Whether this run may use the machine folder, <c>C:\ProgramData\Gumption</c>: for its
    /// settings, or for its site when no configuration is named. A run that names both
    /// keeps out of it, as the tests and the UI checks do.
    /// </summary>
    public bool UsesMachineFolder => string.IsNullOrWhiteSpace(Settings) || string.IsNullOrWhiteSpace(Config);

    /// <summary>Gumption's own log, beside this machine's settings.</summary>
    public string LogFolder => Path.Combine(Path.GetDirectoryName(SettingsPath)!, "logs");
}

/// <summary>Where the configuration is, why it cannot be used if it cannot, and the shared site it is a copy of, if any.</summary>
public sealed record ConfigLocation(string Path, string? Problem, SiteFollower? Following = null);

/// <summary>
/// The loaded state of one station: configuration, products, renderer and printer.
/// Reloadable, so a configuration or data change needs no restart.
/// </summary>
public sealed class LabelSession(IOptions<LabelAppOptions> options, ILogger<LabelSession> logger, TimeProvider clock)
{
    public LabelConfig? Config { get; private set; }

    public StationProfile? Station { get; private set; }

    public IReadOnlyList<Product> Products { get; private set; } = [];

    public IReadOnlyList<ConfigIssue> Issues { get; private set; } = [];

    public IReadOnlyList<string> DataProblems { get; private set; } = [];

    /// <summary>
    /// When the facts this station prints from were last confirmed current: when it read
    /// them from their source, or, printing from its offline copy, when that copy was.
    /// Null when there is no facts source. The site's limit on their age counts from this.
    /// </summary>
    public DateTimeOffset? FactsConfirmed { get; private set; }

    /// <summary>Whether the facts came from this station's offline copy, because their source could not be read, or what it held was not a whole table.</summary>
    public bool FactsFromCopy { get; private set; }

    // Whether the load already held every label for the facts' age, whether it printed
    // from the copy because the source's table was not whole, and the hash of the facts
    // it loaded, which a check compares with what the source holds now.
    private bool _factsHeld;
    private bool _factsNotTaken;
    private string? _factsHash;

    public LabelRenderer? Renderer { get; private set; }

    public ILabelSink? Sink { get; private set; }

    /// <summary>Things about the printer route worth showing, e.g. a resolution mismatch.</summary>
    public IReadOnlyList<string> RouteWarnings { get; private set; } = [];

    public PrintLog? Log { get; private set; }

    public string ConfigPath { get; private set; } = string.Empty;

    /// <summary>The shared site this machine follows (D8), or null when it has a site of its own.</summary>
    public SiteFollower? Following { get; private set; }

    /// <summary>One line on the shared site: who published what this machine prints, and how current its copy is. Empty when it follows none.</summary>
    public string SiteStatus { get; private set; } = string.Empty;

    /// <summary>Whether <see cref="SiteStatus"/> is something to act on: the copy has not been confirmed current for a while, or a publish was refused.</summary>
    public bool SiteNeedsAttention { get; private set; }

    /// <summary>
    /// Why every label is held though the configuration is sound: this machine's copy of
    /// the shared site has gone unconfirmed past the site's limit. Null otherwise. Not one
    /// of <see cref="Issues"/>, which are faults in the configuration to fix.
    /// </summary>
    public string? Held { get; private set; }

    /// <summary>The time, for every age and hold the station judges: the system's, or a test's.</summary>
    public TimeProvider Clock => clock;

    /// <summary>This machine's settings, as loaded. The settings screen edits a copy and saves it back.</summary>
    public LocalSettings Local { get; private set; } = new();

    public string LocalSettingsPath => options.Value.SettingsPath;

    /// <summary>The folder of this machine's settings: its offline copies, and what it writes when it follows a shared site.</summary>
    public string MachineFolder => Path.GetDirectoryName(LocalSettingsPath)!;

    /// <summary>Whether <c>--config</c> named the configuration, which sets aside any shared site this machine follows.</summary>
    public bool ConfigNamed => !string.IsNullOrWhiteSpace(options.Value.Config);

    public bool Ready => Config is not null && Station is not null && Renderer is not null && Sink is not null;

    /// <summary>
    /// What stops this computer's station printing its own labels (D15), read from the files
    /// at each load: empty when it is ready, and when the configuration could not be loaded,
    /// which is an error rather than a setup to finish. While there are gaps,
    /// <see cref="Config"/> and <see cref="Station"/> are loaded for the setup, and nothing
    /// else is: no products, no printer.
    /// </summary>
    public IReadOnlyList<SetupGap> SetupGaps { get; private set; } = [];

    /// <summary>Whether the station needs its guided setup before it prints (D15).</summary>
    public bool NeedsSetup => SetupGaps.Count > 0;

    /// <summary>Whether the station is printing now: an update waits for it to finish (D11).</summary>
    public bool Printing { get; internal set; }

    /// <summary>
    /// Where the configuration is (D7, D8), in order:
    /// <list type="number">
    /// <item><c>--config</c>;</item>
    /// <item>the copy of the shared site this machine follows, if it follows one;</item>
    /// <item><c>config\gumption.jsonc</c> in the working folder or a folder above it, outside
    /// Gumption's own folder: a site folder's, or, in Gumption's own source tree, a copy of
    /// its starter in <c>out\site\</c> (<see cref="SiteFolder.InWorkingFolder"/>);</item>
    /// <item>this machine's site, <c>C:\ProgramData\Gumption\gumption.jsonc</c>, made from the
    /// starter shipped beside the executable the first time nothing else is found.</item>
    /// </list>
    /// </summary>
    /// <remarks>
    /// A shared site comes before the working folder because following one is this
    /// machine's own setting, where the working folder is only where it was started. The
    /// working folder comes before ProgramData so that a run from a source tree uses its
    /// copy of the starter, not this machine's site. Gumption's own folder is never used:
    /// what is there is edited in place, and an update replaces it.
    /// </remarks>
    public static ConfigLocation Locate(string? explicitPath, LocalSettings local, string machineFolder, TimeProvider? clock = null) =>
        Locate(explicitPath, local, machineFolder, make: true, clock);

    /// <param name="make">Whether to make this machine's site from the starter when nothing else is found, or only say where it would be.</param>
    private static ConfigLocation Locate(string? explicitPath, LocalSettings local, string machineFolder, bool make, TimeProvider? clock = null)
    {
        if (!string.IsNullOrWhiteSpace(explicitPath))
        {
            return new ConfigLocation(Path.GetFullPath(explicitPath), null);
        }

        if (local.Shared is { } shared)
        {
            var follower = new SiteFollower(machineFolder, shared.Read, clock: clock);
            return follower.InstalledConfig is { } installed
                ? new ConfigLocation(installed, null, follower)
                : new ConfigLocation(
                    follower.SharedFolder,
                    $"this computer follows the shared setup at {follower.Location} and has no copy of it yet: {follower.State.Problem ?? "it has not been read"}",
                    follower);
        }

        if (SiteFolder.InWorkingFolder(Environment.CurrentDirectory, SiteFolder.ProgramFolder, make) is { } found)
        {
            return new ConfigLocation(found.Path, found.Problem);
        }

        string? problem = make ? SiteFolder.MakeFromStarter(SiteFolder.ShippedStarter, SiteFolder.DefaultRoot) : null;
        return new ConfigLocation(Path.Combine(SiteFolder.DefaultRoot, SiteFolder.ConfigFileName), problem);
    }

    /// <summary>
    /// This computer's own site, as it would be found if it followed no shared site: what it
    /// publishes to start one. Made from the starter only when <paramref name="make"/>, so
    /// that asking where it is changes nothing.
    /// </summary>
    public ConfigLocation OwnSite(bool make = false) => Locate(options.Value.Config, new LocalSettings(), MachineFolder, make);

    /// <summary>
    /// Check the shared site for a newer publish, waiting no longer than
    /// <paramref name="within"/>. Null if it took longer: the check finishes on its own, and
    /// the station's next check of the shared site loads what it installed.
    /// </summary>
    public static FollowResult? Refresh(SiteFollower follower, TimeSpan within)
    {
        Task<FollowResult> check = Task.Run(() => follower.RefreshAsync());
        try
        {
            return check.Wait(within) ? check.Result : null;
        }
        catch (AggregateException ex)
        {
            // A fault in the check is no reason not to start: the station prints from its copy.
            return new FollowResult(FollowOutcome.Unreachable, null, (ex.InnerException ?? ex).Message);
        }
    }

    /// <summary>
    /// Why labels must be held now, though they were not when the station loaded: its copy
    /// of the shared site, or of the facts, has passed the site's limit while it ran. Null
    /// while both are within it.
    /// </summary>
    public string? HoldNow(DateTimeOffset now)
    {
        if (Config is not { } config || Station is not { } station)
        {
            return null;
        }

        if (Following is { } follower && DescribeSite(follower, config.SiteCopy, now).Hold is { } site)
        {
            return site;
        }

        return FactsConfirmed is { } confirmed && !_factsHeld ? OfflineFactsSource.Hold(station.Products.Offline, now - confirmed) : null;
    }

    /// <summary>
    /// Read the facts source again, as a running station does every
    /// <see cref="OfflineSpec.CheckMinutes"/>. What is read is kept as the offline copy, as
    /// at a load. Facts unchanged are confirmed current, so their age starts again; for
    /// anything else, the station loads again to print what is current.
    /// </summary>
    public async Task<FactsCheck> CheckFactsAsync()
    {
        if (Config is not { } config || Station is not { } station || _factsHash is not { } loaded || OfflineFacts(config, station) is not { } facts)
        {
            return FactsCheck.NotChecked;
        }

        bool fromCopy = FactsFromCopy;
        FactsLoad read;
        try
        {
            read = await Task.Run(facts.Load);
        }
        catch (Exception ex)
        {
            // No reason to stop printing what was read: its age grows, and the site's
            // limit holds every label in time, as it would at a load.
            logger.LogWarning(ex, "The facts could not be checked");
            return FactsCheck.Failed;
        }

        if (!ReferenceEquals(Config, config))
        {
            return FactsCheck.NotChecked; // loaded again meanwhile, and that load read them
        }

        if (read.CopyConfirmed is not null)
        {
            // From the copy still, and for the same reason: nothing to say anew.
            logger.LogWarning("Facts check: {Problem}", read.Problems.FirstOrDefault());
            bool notTaken = read.NotTaken is not null;
            bool same = fromCopy && notTaken == _factsNotTaken;
            return notTaken
                ? same ? FactsCheck.StillNotTaken : FactsCheck.NotTaken
                : same ? FactsCheck.StillUnreachable : FactsCheck.Unreachable;
        }

        if (fromCopy || !string.Equals(FactsCopy.Hash(read.Copy.ToJson()), loaded, StringComparison.Ordinal))
        {
            logger.LogInformation(fromCopy ? "Facts check: the source can be read again" : "Facts check: the facts changed at their source");
            return FactsCheck.Changed;
        }

        FactsConfirmed = clock.GetUtcNow();
        return FactsCheck.Confirmed;
    }

    /// <summary>
    /// What to say about a following machine's copy of the shared site, whether it needs
    /// attention, and, past the site's limit, why labels are held.
    /// </summary>
    public static (string Status, bool Attention, string? Hold) DescribeSite(SiteFollower follower, SiteCopySpec policy, DateTimeOffset now)
    {
        FollowerState state = follower.State;
        if (state.Installed is not { } p)
        {
            return ($"No copy yet of the shared setup at {follower.Location}", true, null);
        }

        string published = $"Designs published {p.Published.ToLocalTime():d MMM HH:mm} by {p.By}";
        if (state.Problem is null)
        {
            return (published, false, null);
        }

        TimeSpan age = now - (state.Confirmed ?? p.Published);
        bool old = policy.WarnAfterHours is { } warn && age > TimeSpan.FromHours(warn);
        // What the station does first, then why: the why holds a location, which can be long.
        string? hold = policy.RefuseAfterDays is { } refuse && age > TimeSpan.FromDays(refuse)
            ? $"this computer's copy of the shared setup was last confirmed current {OfflineFactsSource.Age(age)} ago, more than the {refuse} days this setup allows; reconnect {follower.Location} before printing"
            : null;
        bool refusal = state.Refused is not null && string.Equals(state.Problem, state.Refusal, StringComparison.Ordinal);
        string copy = $"confirmed current {OfflineFactsSource.Age(age)} ago, of the designs published {p.Published.ToLocalTime():d MMM HH:mm} by {p.By}: {state.Problem}";
        string status = hold is not null ? $"Labels held. This computer's copy, {copy}"
            : refusal ? $"{published}. A newer publish was {state.Problem}"
            : $"Printing from this computer's copy, {copy}";
        return (status, old || state.Refused is not null || hold is not null, hold);
    }


    /// <summary>Load everything again.</summary>
    /// <param name="refresh">
    /// Whether to check the shared site first, waiting up to 15 s. False when the caller has
    /// just checked it, so a reload never waits on the network twice.
    /// </param>
    public void Load(bool refresh = true)
    {
        Config = null;
        Station = null;
        Renderer = null;
        Sink = null;
        Log = null;
        Products = [];
        DataProblems = [];
        FactsConfirmed = null;
        FactsFromCopy = false;
        _factsHeld = false;
        _factsNotTaken = false;
        _factsHash = null;
        Following = null;
        SiteStatus = string.Empty;
        SiteNeedsAttention = false;
        Held = null;
        SetupGaps = [];

        // This machine's settings first: they say whether the site is a shared one.
        Local = LocalSettings.Load(LocalSettingsPath, out string? localError);
        IReadOnlyList<ConfigIssue> early = localError is null ? [] : [new ConfigIssue(IssueSeverity.Warning, "settings", localError)];
        if (localError is not null)
        {
            logger.LogWarning("{Error}", localError);
        }

        if (refresh && !ConfigNamed && Local.Shared is { } shared)
        {
            var follower = new SiteFollower(MachineFolder, shared.Read, clock: clock);
            FollowResult? checkedNow = Refresh(follower, TimeSpan.FromSeconds(15));
            logger.LogInformation("Shared site {Location}: {Outcome} {Problem}", follower.Location, checkedNow?.Outcome.ToString() ?? "still checking", checkedNow?.Problem);
        }

        ConfigLocation where = Locate(options.Value.Config, Local, MachineFolder, clock);
        ConfigPath = where.Path;
        Following = where.Following;
        if (where.Problem is { } problem)
        {
            Issues = [.. early, new ConfigIssue(IssueSeverity.Error, "configuration", problem)];
            SiteStatus = Following is null ? string.Empty : problem;
            SiteNeedsAttention = Following is not null;
            logger.LogError("{Problem}", problem);
            return;
        }

        logger.LogInformation("Loading configuration from {Path}", ConfigPath);

        LoadResult result = ConfigLoader.Load(ConfigPath, Following is null ? null : MachineFolder);
        Issues = [.. early, .. result.Issues];
        if (!result.Ok)
        {
            logger.LogError("Configuration has {Count} error(s)", result.Issues.Count(i => i.Severity == IssueSeverity.Error));
            return;
        }

        LabelConfig config = result.Config!;
        if (Following is not null)
        {
            (string status, bool attention, string? hold) = DescribeSite(Following, config.SiteCopy, clock.GetUtcNow());
            SiteStatus = status;
            SiteNeedsAttention = attention;
            if (hold is not null)
            {
                Held = hold;
                logger.LogWarning("Labels held: {Hold}", hold);
                return;
            }
        }

        // This machine's settings, applied to a copy of its station: which station it is,
        // its printer, where its product file lands.
        StationProfile? station = Local.Apply(config, options.Value.Station);
        string? asked = options.Value.Station ?? Local.Station ?? config.DefaultStation;
        if (station is null && asked is not null)
        {
            Issues = [.. Issues, new ConfigIssue(IssueSeverity.Error, "station", $"no station \"{asked}\" in the configuration")];
            return;
        }

        // Not ready to print its own labels: the guided setup, before anything is read
        // that the setup has yet to name, such as the product list (D15).
        station = StationSetup.Chosen(config, station, asked);
        IReadOnlyList<SetupGap> gaps = StationSetup.Gaps(config, station);
        if (station is null || gaps.Count > 0)
        {
            Config = config;
            Station = station;
            SetupGaps = gaps;
            logger.LogInformation("Not set up yet: {Gaps}", string.Join(" ", gaps.Select(g => g.Message)));
            return;
        }

        ProductLoadResult products;
        try
        {
            products = LoadProducts(config, station);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Issues = [.. Issues, new ConfigIssue(IssueSeverity.Error, $"{StationStore.Where(config, station)}.products", ex.Message)];
            logger.LogError(ex, "Products could not be loaded");
            return;
        }

        Config = config;
        Station = station;
        Products = products.Products;
        DataProblems = products.Problems;
        if (products.Facts is { } facts)
        {
            FactsFromCopy = facts.CopyConfirmed is not null;
            FactsConfirmed = facts.CopyConfirmed ?? clock.GetUtcNow();
            _factsHeld = facts.Hold is not null;
            _factsNotTaken = facts.NotTaken is not null;
            _factsHash = FactsCopy.Hash(facts.Copy.ToJson());
            if (FactsFromCopy)
            {
                logger.LogWarning("Printing from the offline copy of the facts, last confirmed current at {Confirmed}. {Why}", FactsConfirmed, facts.Problems.FirstOrDefault());
            }
        }
        Renderer = new LabelRenderer(config);
        PrintRoute route = LabelSinks.Resolve(config, station);
        Sink = route.Sink;
        RouteWarnings = route.Warnings;
        foreach (string warning in route.Warnings)
        {
            logger.LogWarning("Printer route: {Warning}", warning);
        }

        Log = station.PrintLog is { } log ? new PrintLog(config.ResolveRuntimePath(log), Following?.State.Installed?.Name) : null;

        logger.LogInformation("Station {Station}: {Count} products, sink: {Sink}", station.Id, Products.Count, Sink.Description);
    }

    /// <summary>
    /// The station's products, with its facts source behind an offline copy: kept on
    /// every read, printed from when the source cannot be read.
    /// </summary>
    private ProductLoadResult LoadProducts(LabelConfig config, StationProfile station) =>
        ProductLoader.Load(station.Products, ProductSources.Items(config, station.Products), OfflineFacts(config, station));

    /// <summary>The station's facts source behind its offline copy; null when it has none.</summary>
    private OfflineFactsSource? OfflineFacts(LabelConfig config, StationProfile station)
    {
        ProductSourceSpec spec = station.Products;
        if (ProductSources.Facts(config, spec) is not { } facts)
        {
            return null;
        }

        string folder = spec.Offline.Folder is { Length: > 0 } f
            ? config.ResolveRuntimePath(f)
            : Path.Combine(MachineFolder, "facts", station.Id);
        return new OfflineFactsSource(facts, new FactsCopyStore(folder), spec.Offline, clock);
    }

    /// <summary>Save this machine's settings and load everything again with them.</summary>
    public void SaveLocal(LocalSettings settings)
    {
        settings.Save(LocalSettingsPath);
        logger.LogInformation("Saved this machine's settings to {Path}", LocalSettingsPath);
        Load();
    }
}

/// <summary>What a station found when it read its facts source again.</summary>
public enum FactsCheck
{
    /// <summary>Not checked: the station has no facts source, or loaded again meanwhile.</summary>
    NotChecked,

    /// <summary>Read, and the same as the station prints: confirmed current, so their age starts again.</summary>
    Confirmed,

    /// <summary>Read, and not what the station prints, or readable again after it printed from its copy: load again.</summary>
    Changed,

    /// <summary>Not readable, while the station printed what it had read, or a table it did not take: load again, from the copy, to say so.</summary>
    Unreachable,

    /// <summary>Still not readable; the station goes on printing from its copy while the site's limit allows.</summary>
    StillUnreachable,

    /// <summary>
    /// Read, but not a whole table, while the station printed what it had read, or its copy
    /// because the source could not be read: load again, from the copy, to say so.
    /// </summary>
    NotTaken,

    /// <summary>Still not a whole table; the station goes on printing from its copy while the site's limit allows.</summary>
    StillNotTaken,

    /// <summary>Failed other than by being unreachable; the station goes on printing what it read, which ages.</summary>
    Failed,
}
