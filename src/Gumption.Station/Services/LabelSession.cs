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
/// <c>--settings &lt;path&gt;</c>, <c>--design</c> for the Design screen alone, and to see
/// the screens as another person's Windows has them, <c>--contrast &lt;theme file&gt;</c> for
/// a contrast theme's colors and <c>--textSize &lt;percent&gt;</c> for larger text.
/// </summary>
public sealed class LabelAppOptions
{
    public string? Config { get; set; }

    public string? Station { get; set; }

    /// <summary>This machine's settings file; ProgramData by default.</summary>
    public string? Settings { get; set; }

    /// <summary>Open the Design screen on its own, as at a desk, rather than the station screen.</summary>
    public bool Design { get; set; }

    /// <summary>
    /// A Windows contrast theme's file, whose colors Gumption's screens are drawn in without
    /// the theme being on (D56): for checking a screen in one, since turning a theme on
    /// changes the whole computer.
    /// </summary>
    public string? Contrast { get; set; }

    /// <summary>
    /// Windows' text size, 100 to 225, to show Gumption's screens at whatever it is set to
    /// (D57): for checking a screen, as <see cref="Contrast"/> is.
    /// </summary>
    public int? TextSize { get; set; }

    /// <summary>
    /// What Gumption is started with again once its guided setup changed what this computer
    /// is for (D45): as it was started, without <c>--design</c>, which would overrule the answer.
    /// </summary>
    public static IReadOnlyList<string> WithoutDesign(IEnumerable<string> arguments) =>
        [.. arguments.Where(a => !IsDesignSwitch(a) && !a.StartsWith("--design=", StringComparison.OrdinalIgnoreCase))];

    /// <summary>Whether <paramref name="argument"/> is the <c>--design</c> switch, given no value.</summary>
    public static bool IsDesignSwitch(string argument) =>
        argument.Equals("--design", StringComparison.OrdinalIgnoreCase) || argument.Equals("/design", StringComparison.OrdinalIgnoreCase);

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
/// Reloadable, so a configuration or data change needs no restart. A load is read away from
/// the screen and put in place whole (D46): until then the station has what it had.
/// </summary>
public sealed class LabelSession(IOptions<LabelAppOptions> options, ILogger<LabelSession> logger, TimeProvider clock)
{
    public LabelConfig? Config => _now.Config;

    public StationProfile? Station => _now.Station;

    public IReadOnlyList<Product> Products => _now.Products;

    public IReadOnlyList<ConfigIssue> Issues => _now.Issues;

    /// <summary>The configuration as read when an error in it stops the station, to find where the error is; null otherwise.</summary>
    public LabelConfig? Refused => _now.Refused;

    /// <summary>What could not be read, with no copy of it to print from: "product list" or "facts table". Null otherwise.</summary>
    public string? Unread => _now.Unread;

    public IReadOnlyList<string> DataProblems => _now.DataProblems;

    /// <summary>
    /// When the items this station prints from were last confirmed current: when it read
    /// them from their source, or, printing from its offline copy, when that copy was.
    /// Null until the station has loaded. The site's limit on their age counts from this.
    /// </summary>
    public DateTimeOffset? ItemsConfirmed => _now.Items?.Confirmed;

    /// <summary>Whether the items came from this station's offline copy, because their source could not be read, or what it held was not a whole list.</summary>
    public bool ItemsFromCopy => _now.Items?.FromCopy ?? false;

    /// <summary>What stopped this computer signing in to its station's database, when that is why the items came from the copy, or could not be read at all; null otherwise.</summary>
    public DatabaseSignIn? ItemsSignIn => _now.Items?.SignIn ?? _now.UnreadSignIn;

    /// <summary>
    /// When the facts this station prints from were last confirmed current, as for the
    /// items, or, for a file from Larder, when it was made (D86). Null when there is no facts source.
    /// </summary>
    public DateTimeOffset? FactsConfirmed => _now.Facts?.Confirmed;

    /// <summary>When Larder says that it made the facts; null for facts from a table.</summary>
    public DateTimeOffset? FactsMade => _now.Facts?.Made;

    /// <summary>Whether the facts came from this station's offline copy, because their source could not be read, or what it held was not a whole table.</summary>
    public bool FactsFromCopy => _now.Facts?.FromCopy ?? false;

    /// <summary>What the last load read, replaced whole by the next.</summary>
    private Loaded _now = new();

    /// <summary>How many loads have begun: one that ends after a later one began is not put in place.</summary>
    private int _loads;
    private Task _loading = Task.CompletedTask;

    /// <summary>Everything one load reads, as it is gathered.</summary>
    private sealed class Loaded
    {
        public LabelConfig? Config { get; set; }

        public LabelConfig? Refused { get; set; }

        public string? Unread { get; set; }

        public DatabaseSignIn? UnreadSignIn { get; set; }

        /// <summary>What to say once of the machine's settings, or null (<see cref="LabelSession.SettingsNote"/>).</summary>
        public string? SettingsNote { get; init; }

        public StationProfile? Station { get; set; }

        public IReadOnlyList<Product> Products { get; set; } = [];

        public IReadOnlyList<ConfigIssue> Issues { get; set; } = [];

        public IReadOnlyList<string> DataProblems { get; set; } = [];

        public LabelRenderer? Renderer { get; set; }

        public ILabelSink? Sink { get; set; }

        public IReadOnlyList<string> RouteWarnings { get; set; } = [];

        public PrintLog? Log { get; set; }

        public string ConfigPath { get; set; } = string.Empty;

        public SiteFollower? Following { get; set; }

        public string SiteStatus { get; set; } = string.Empty;

        public bool SiteNeedsAttention { get; set; }

        public string? Held { get; set; }

        public LocalSettings Local { get; set; } = new();

        public IReadOnlyList<SetupGap> SetupGaps { get; set; } = [];

        public Kept? Items { get; set; }

        public Kept? Facts { get; set; }
    }

    /// <summary>One source the station keeps a copy of, as it loaded it.</summary>
    /// <param name="Name">What the log calls it: "Items", "Facts".</param>
    /// <param name="FromCopy">Whether it printed from the copy.</param>
    /// <param name="Held">Whether the load already held every label for the copy's age.</param>
    /// <param name="NotTaken">Whether it printed from the copy because what the source held was not whole.</param>
    /// <param name="Hash">The hash of what it loaded, which a check compares with what the source holds now.</param>
    private sealed record Kept(string Name, bool FromCopy, bool Held, bool NotTaken, string Hash)
    {
        /// <summary>What its age counts from: when it was last confirmed current, or when Larder made it. A check that finds it unchanged moves this on.</summary>
        public required DateTimeOffset Confirmed { get; set; }

        /// <summary>When Larder says that it made the file; null for any other source.</summary>
        public DateTimeOffset? Made { get; set; }

        /// <summary>What stopped the sign-in to a database, when that is why it came from the copy.</summary>
        public DatabaseSignIn? SignIn { get; init; }
    }

    /// <summary>What a check read: whether from the copy and why, and the content's hash.</summary>
    /// <param name="AsOf">When what was read was so, where that is not now: when Larder made its file.</param>
    private sealed record CheckRead(
        DateTimeOffset? CopyConfirmed, bool NotTaken, string? Why, string Hash, DatabaseSignIn? SignIn = null, DateTimeOffset? AsOf = null, DateTimeOffset? Made = null, bool Held = false);

    public LabelRenderer? Renderer => _now.Renderer;

    public ILabelSink? Sink
    {
        get => _now.Sink;
        internal set => _now.Sink = value;
    }

    /// <summary>Things about the printer route worth showing, e.g. a resolution mismatch.</summary>
    public IReadOnlyList<string> RouteWarnings => _now.RouteWarnings;

    public PrintLog? Log => _now.Log;

    public string ConfigPath => _now.ConfigPath;

    /// <summary>The shared site this machine follows (D8), or null when it has a site of its own.</summary>
    public SiteFollower? Following => _now.Following;

    /// <summary>One line on the shared site: who published what this machine prints, and how current its copy is. Empty when it follows none.</summary>
    public string SiteStatus => _now.SiteStatus;

    /// <summary>Whether <see cref="SiteStatus"/> is something to act on: the copy has not been confirmed current for a while, or a publish was refused.</summary>
    public bool SiteNeedsAttention => _now.SiteNeedsAttention;

    /// <summary>
    /// Why every label is held though the configuration is sound: this machine's copy of
    /// the shared site has gone unconfirmed past the site's limit. Null otherwise. Not one
    /// of <see cref="Issues"/>, which are faults in the configuration to fix.
    /// </summary>
    public string? Held => _now.Held;

    /// <summary>The time, for every age and hold the station judges: the system's, or a test's.</summary>
    public TimeProvider Clock => clock;

    /// <summary>This machine's settings, as loaded. The settings screen edits a copy and saves it back.</summary>
    public LocalSettings Local => _now.Local;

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
    public IReadOnlyList<SetupGap> SetupGaps => _now.SetupGaps;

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

    /// <summary>What a computer whose settings are lost says, and what to do about it.</summary>
    private static string LostText(SettingsFault lost) => lost.Damaged
        ? "This computer no longer knows what it is for, the shared setup it follows, which station it is, its printer and alignment, its PIN or its database password. "
            + $"The guided setup asks for each again. The damaged files are not thrown away: they are kept in {LocalSettings.KeptFolder}."
        : "Another program may have the file open, or this account may not be allowed to read it. Reload tries again.";

    /// <param name="make">Whether to make this machine's site from the starter when nothing else is found, or only say where it would be.</param>
    private static ConfigLocation Locate(string? explicitPath, LocalSettings local, string machineFolder, bool make, TimeProvider? clock = null)
    {
        // Which setup this computer uses is in its settings, and so is which station it is (D62):
        // its own setup, or the site's default station, may be another store's.
        if (local.Fault is { Lost: true } lost)
        {
            return new ConfigLocation(Path.Combine(machineFolder, SiteFolder.ConfigFileName), LostText(lost));
        }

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

        OfflineSpec policy = station.Products.Offline;
        if (_now.Items is { Held: false } items && OfflineItemSource.Hold(policy, now - items.Confirmed) is { } itemsHold)
        {
            return itemsHold;
        }

        return _now.Facts is { Held: false } facts ? OfflineFactsSource.Hold(policy, now - facts.Confirmed, facts.Made is not null) : null;
    }

    /// <summary>
    /// What to say at the counter of how old the product list and the facts are (D86): nothing
    /// until either is older than the site's warning, or a file from Larder is dated later than
    /// this computer's clock was. What says that a sign-in to the list's database failed has the
    /// list's age in it, so that is not said twice, until no label prints for it.
    /// </summary>
    /// <returns>What to say, and whether no label prints for it.</returns>
    public (IReadOnlyList<string> Said, bool Holds) AgeNotes(DateTimeOffset now)
    {
        if (Station is not { Products.Offline: { } policy })
        {
            return ([], false);
        }

        bool listHolds = _now.Items is { } items && OfflineItemSource.Hold(policy, now - items.Confirmed) is not null;
        bool factsHold = _now.Facts is { } facts && OfflineFactsSource.Hold(policy, now - facts.Confirmed) is not null;
        string? ofList = _now.Items is { } list && (list.SignIn is null || listHolds) ? OfflineItemSource.Old(policy, now - list.Confirmed) : null;
        string? ofFacts = _now.Facts is { } table ? OfflineFactsSource.Old(policy, now - table.Confirmed, table.Made is not null) : null;
        string? ofClocks = _now.Facts is { Made: { } made } file ? OfflineFactsSource.Ahead(made, file.Confirmed) : null;
        return ([.. new[] { ofList, ofFacts, ofClocks }.OfType<string>()], listHolds || factsHold);
    }

    /// <summary>
    /// Read the item list's source again, as a running station does every
    /// <see cref="OfflineSpec.CheckMinutes"/>. What is read is kept as the offline copy, as
    /// at a load. Items unchanged are confirmed current, so their age starts again; for
    /// anything else, the station loads again to print what is current.
    /// </summary>
    public Task<SourceCheck> CheckItemsAsync() =>
        Config is { } config && Station is { } station && _now.Items is { } items
            ? CheckAsync(items, () =>
            {
                ItemsLoad read = OfflineItems(config, station).Load();
                return new CheckRead(read.CopyConfirmed, read.NotTaken is not null, read.Problems.FirstOrDefault(), read.Items.ContentHash(), read.SignIn);
            })
            : Task.FromResult(SourceCheck.NotChecked);

    /// <summary>Read the facts source again, as <see cref="CheckItemsAsync"/> does the items.</summary>
    public Task<SourceCheck> CheckFactsAsync() =>
        Config is { } config && Station is { } station && _now.Facts is { } facts && OfflineFacts(config, station) is { } source
            ? CheckAsync(facts, () =>
            {
                FactsLoad read = source.Load();
                return new CheckRead(read.CopyConfirmed, read.NotTaken is not null, read.Problems.FirstOrDefault(), read.Copy.ContentHash(), AsOf: read.AsOf, Made: read.Copy.MadeAt, Held: read.Hold is not null);
            })
            : Task.FromResult(SourceCheck.NotChecked);

    private async Task<SourceCheck> CheckAsync(Kept kept, Func<CheckRead> check)
    {
        CheckRead read;
        try
        {
            read = await Task.Run(check);
        }
        catch (Exception ex)
        {
            // No reason to stop printing what was read: its age grows, and the site's
            // limit holds every label in time, as it would at a load.
            logger.LogWarning(ex, "{Name} check: the source could not be checked", kept.Name);
            return SourceCheck.Failed;
        }

        if (!ReferenceEquals(kept, _now.Items) && !ReferenceEquals(kept, _now.Facts))
        {
            return SourceCheck.NotChecked; // loaded again meanwhile, and that load read it
        }

        if (read.CopyConfirmed is not null)
        {
            // From the copy still, and for the same reason: nothing to say anew.
            logger.LogWarning("{Name} check: {Problem}", kept.Name, read.Why);
            bool same = kept.FromCopy && read.NotTaken == kept.NotTaken && read.SignIn == kept.SignIn;
            return read.NotTaken
                ? same ? SourceCheck.StillNotTaken : SourceCheck.NotTaken
                : same ? SourceCheck.StillUnreachable : SourceCheck.Unreachable;
        }

        // Held for its age, and made again since: the same labels, which print again once loaded.
        if (kept.FromCopy || (kept.Held && !read.Held) || !string.Equals(read.Hash, kept.Hash, StringComparison.Ordinal))
        {
            logger.LogInformation("{Name} check: {What}", kept.Name, kept.FromCopy ? "the source can be read again" : "changed at the source");
            return SourceCheck.Changed;
        }

        (kept.Confirmed, kept.Made) = (read.AsOf ?? clock.GetUtcNow(), read.Made);
        return SourceCheck.Confirmed;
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

        // The age counts whatever the last check found. One that found nothing wrong may be
        // long ago, with none finished since: a computer switched off, whose first check is
        // still out, slower than the start waits for.
        TimeSpan age = now - (state.Confirmed ?? p.Published);
        bool old = policy.WarnAfterHours is { } warn && age > TimeSpan.FromHours(warn);
        // What the station does first, then why: the why holds a location, which can be long.
        string? hold = policy.RefuseAfterDays is { } refuse && age > TimeSpan.FromDays(refuse)
            ? $"this computer's copy of the shared setup was last confirmed current {OfflineCopies.Age(age)} ago, more than the {refuse} days this setup allows; reconnect {follower.Location} before printing"
            : null;
        if (state.Problem is null && !old && hold is null)
        {
            return (published, false, null);
        }

        bool refusal = state.Refused is not null && string.Equals(state.Problem, state.Refusal, StringComparison.Ordinal);
        string why = state.Problem is { } problem ? $": {problem}" : string.Empty;
        string copy = $"confirmed current {OfflineCopies.Age(age)} ago, of the designs published {p.Published.ToLocalTime():d MMM HH:mm} by {p.By}{why}";
        string status = hold is not null ? $"Labels held. This computer's copy, {copy}"
            : refusal ? $"{published}. A newer publish was {state.Problem}"
            : $"Printing from this computer's copy, {copy}";
        return (status, old || state.Refused is not null || hold is not null, hold);
    }

    /// <summary>Whether a load is being read.</summary>
    public bool IsLoading => !_loading.IsCompleted;

    /// <summary>
    /// Load everything again, away from the screen: a database or a share that does not
    /// answer is waited for there. Called while another load is read, it takes that one's
    /// place, and both callers wait for this one. Loads are begun, and put in place, on the
    /// thread that shows the station.
    /// </summary>
    /// <param name="refresh">
    /// Whether to check the shared site first, waiting up to 15 s. False when the caller has
    /// just checked it, so a reload never waits on the network twice.
    /// </param>
    public Task LoadAsync(bool refresh = true)
    {
        int load = ++_loads;
        return _loading = LoadingAsync(load, refresh);
    }

    private async Task LoadingAsync(int load, bool refresh)
    {
        Loaded read = await ReadAsync(refresh);
        if (load != _loads)
        {
            await _loading;
            return;
        }

        _now = read;
        LogIssues();
    }

    /// <summary>
    /// Load again without being asked to, as a check that found something changed does: not
    /// while another load is read, and what was read is dropped when one began meanwhile or
    /// <paramref name="busy"/> says the station is printing. False when it was not put in
    /// place; the next check finds the same change.
    /// </summary>
    public async Task<bool> LoadUnlessAsync(Func<bool> busy)
    {
        if (IsLoading)
        {
            return false;
        }

        int load = _loads;
        Loaded read = await ReadAsync(refresh: false);
        if (load != _loads || busy())
        {
            return false;
        }

        _loads++;
        _now = read;
        LogIssues();
        return true;
    }

    /// <summary>
    /// Each problem the load found, in words, in the log: what a technician reads from
    /// somewhere else, when the screen that shows them is at a counter they cannot see.
    /// </summary>
    private void LogIssues()
    {
        foreach (ConfigIssue issue in Issues)
        {
            logger.Log(issue.Severity == IssueSeverity.Error ? LogLevel.Error : LogLevel.Warning,
                "Configuration {Severity} at {Where}: {Message}", issue.Severity == IssueSeverity.Error ? "error" : "warning", issue.Where, issue.Message);
        }
    }

    /// <summary>
    /// Reads everything, away from the screen but for this machine's settings. Those are a
    /// small file here, saved on the screen's thread: read there too, they are never read
    /// while they are written.
    /// </summary>
    private Task<Loaded> ReadAsync(bool refresh)
    {
        LocalSettings local = ReadLocal(LocalSettingsPath, logger, out string? note);
        return Task.Run(() => Read(local, note, refresh));
    }

    /// <summary>
    /// This machine's settings, with the file and the copy kept of it made to agree (D62), and
    /// what a person should hear of it, or null: that they came from the copy.
    /// </summary>
    public static LocalSettings ReadLocal(string path, ILogger logger, out string? note)
    {
        LocalSettings local = LocalSettings.Load(path, out _);
        note = null;
        if (local.Fault is { } fault)
        {
            logger.LogWarning("This computer's settings: {Why}", fault.All);
        }

        bool putBack = false;
        try
        {
            putBack = local.KeepBoth(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "The copy kept of this computer's settings, and the file, could not be made to agree");
        }

        if (local.Fault is { Lost: false } read)
        {
            note = putBack ? "this computer's settings were damaged, and are put back from their copy"
                : read.Damaged ? "this computer's settings are damaged and could not be put back, so their copy is used"
                : "this computer's settings could not be opened, so their copy is used";
            logger.LogWarning("Settings: {Note}", note);
        }

        return local;
    }

    private Loaded Read(LocalSettings local, string? note, bool refresh)
    {
        // This machine's settings first: they say whether the site is a shared one.
        var now = new Loaded { Local = local, SettingsNote = note };
        if (refresh && !ConfigNamed && now.Local.Shared is { } shared)
        {
            var follower = new SiteFollower(MachineFolder, shared.Read, clock: clock);
            FollowResult? checkedNow = Refresh(follower, TimeSpan.FromSeconds(15));
            logger.LogInformation("Shared site {Location}: {Outcome} {Problem}", follower.Location, checkedNow?.Outcome.ToString() ?? "still checking", checkedNow?.Problem);
        }

        ConfigLocation where = Locate(options.Value.Config, now.Local, MachineFolder, clock);
        now.ConfigPath = where.Path;
        now.Following = where.Following;
        if (where.Problem is { } problem)
        {
            now.Issues = local.Fault is { Lost: true } lost
                ? [.. new[] { problem, $"{lost.Why}.", $"{lost.Copy}." }.Select(m => new ConfigIssue(IssueSeverity.Error, "settings", m))]
                : [new ConfigIssue(IssueSeverity.Error, "configuration", problem)];
            now.SiteStatus = now.Following is null ? string.Empty : problem;
            now.SiteNeedsAttention = now.Following is not null;
            return now;
        }

        logger.LogInformation("Loading configuration from {Path}", now.ConfigPath);

        LoadResult result = ConfigLoader.Load(now.ConfigPath, now.Following is null ? null : MachineFolder);
        now.Issues = result.Issues;
        if (!result.Ok)
        {
            now.Refused = result.Config;
            return now;
        }

        LabelConfig config = result.Config!;
        if (now.Following is not null)
        {
            (string status, bool attention, string? hold) = DescribeSite(now.Following, config.SiteCopy, clock.GetUtcNow());
            now.SiteStatus = status;
            now.SiteNeedsAttention = attention;
            if (hold is not null)
            {
                now.Held = hold;
                logger.LogWarning("Labels held: {Hold}", hold);
                return now;
            }
        }

        // Begun again after its settings were lost (D62): the site's default station is not taken
        // for this computer's until its setup has asked. One for designing is no station.
        if (now.Local is { SetUpAgain: true, Use: not ComputerUse.Design })
        {
            now.Config = config;
            now.SetupGaps = [new SetupGap(SetupStep.Use, "This computer's settings were lost. The setup asks again what it is for, where its setup comes from and which station it is.")];
            return now;
        }

        // This machine's settings, applied to a copy of its station: which station it is,
        // its printer, where its product file lands.
        StationProfile? station = now.Local.Apply(config, options.Value.Station);
        string? asked = options.Value.Station ?? now.Local.Station ?? config.DefaultStation;
        if (station is null && asked is not null)
        {
            // Something set that stopped working (D15): the station this computer chose was
            // deleted, or the shared site it now follows does not have it. An error, not a
            // setup; but the configuration loaded, so it is kept and Settings can open to
            // choose another (D14). Named on the command line instead, Settings cannot
            // overrule it, so the command line is what to change.
            if (options.Value.Station is null)
            {
                now.Config = config;
            }

            string remedy = options.Value.Station is not null
                ? "; --station names it, so start Gumption with one the configuration has, or without --station"
                : "; choose this computer's station in Settings";
            now.Issues = [.. now.Issues, new ConfigIssue(IssueSeverity.Error, "station", $"no station \"{asked}\" in the configuration{remedy}")];
            return now;
        }

        // Not ready to print its own labels: the guided setup, before anything is read
        // that the setup has yet to name, such as the product list (D15).
        station = StationSetup.Chosen(config, station, asked);
        IReadOnlyList<SetupGap> gaps = StationSetup.Gaps(config, station);
        if (station is null || gaps.Count > 0)
        {
            now.Config = config;
            now.Station = station;
            now.SetupGaps = gaps;
            logger.LogInformation("Not set up yet: {Gaps}", string.Join(" ", gaps.Select(g => g.Message)));
            return now;
        }

        // A computer for designing prints no station's labels (D45), so it does not wait for one's products.
        if (now.Local.Use == ComputerUse.Design)
        {
            now.Config = config;
            now.Station = station;
            return now;
        }

        ProductLoadResult products;
        ItemsLoad? list = null;
        try
        {
            // Each source is behind an offline copy: kept on every read, printed from when the source cannot be read.
            list = OfflineItems(config, station).Load();
            products = ProductLoader.Load(station.Products, list, OfflineFacts(config, station), ProductSources.ItemValues(config, station.Products));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // With no copy the sign-in's failure is inside the one that says so.
            var refused = ex as DatabaseSignInException ?? ex.InnerException as DatabaseSignInException;
            string why = refused is { Problem: not DatabaseSignIn.Unreadable } signIn // whose own words say where to enter it
                ? $"{DatabaseSignInException.Say(signIn.Problem)}: enter the password {SecretUse.Database.EnteredOn}. {ex.Message}"
                : ex.Message;
            now.Issues = [.. now.Issues, new ConfigIssue(IssueSeverity.Error, $"{StationStore.Where(config, station)}.products", why)];
            logger.LogError(ex, "Products could not be loaded");

            // The configuration loaded; only the list could not be read, and there is no copy.
            // Kept, though the station is not ready, so that Settings can open.
            now.Unread = list is null ? "product list" : "facts table";
            now.UnreadSignIn = refused?.Problem;
            now.Config = config;
            now.Station = station;
            return now;
        }

        now.Config = config;
        now.Station = station;
        now.Products = products.Products;
        now.DataProblems = products.Problems;
        if (products.Items is { } items)
        {
            now.Items = Track("Items", items.CopyConfirmed, items.Hold, items.NotTaken, items.Problems, items.Items.ContentHash()) with { SignIn = items.SignIn };
        }

        if (products.Facts is { } facts)
        {
            now.Facts = Track("Facts", facts.CopyConfirmed, facts.Hold, facts.NotTaken, facts.Problems, facts.Copy.ContentHash(), facts.AsOf);
            now.Facts.Made = facts.Copy.MadeAt;
        }

        now.Renderer = new LabelRenderer(config);
        PrintRoute route = LabelSinks.Resolve(config, station);
        now.Sink = route.Sink;
        now.RouteWarnings = route.Warnings;
        foreach (string warning in route.Warnings)
        {
            logger.LogWarning("Printer route: {Warning}", warning);
        }

        now.Log = station.PrintLog is { } log ? new PrintLog(config.ResolveRuntimePath(log), now.Following?.State.Installed?.Name) : null;

        logger.LogInformation("Station {Station}: {Count} products, sink: {Sink}", station.Id, now.Products.Count, now.Sink.Description);

        return now;
    }

    private Kept Track(string name, DateTimeOffset? copyConfirmed, string? hold, IReadOnlyList<string>? notTaken, IReadOnlyList<string> problems, string hash, DateTimeOffset? asOf = null)
    {
        if (copyConfirmed is not null)
        {
            logger.LogWarning("Printing from the offline copy of the {What}, last confirmed current at {Confirmed}. {Why}", name.ToLowerInvariant(), copyConfirmed, problems.FirstOrDefault());
        }

        return new Kept(name, copyConfirmed is not null, hold is not null, notTaken is not null, hash)
        {
            Confirmed = copyConfirmed ?? asOf ?? clock.GetUtcNow(),
        };
    }

    /// <summary>
    /// The station's item source behind its offline copy, kept beside the machine's
    /// settings in <c>items\&lt;station&gt;</c>, or in the <c>items</c> folder of
    /// <see cref="OfflineSpec.Folder"/>.
    /// </summary>
    private OfflineItemSource OfflineItems(LabelConfig config, StationProfile station)
    {
        ProductSourceSpec spec = station.Products;
        string folder = spec.Offline.Folder is { Length: > 0 } f
            ? Path.Combine(config.ResolveRuntimePath(f), "items")
            : Path.Combine(MachineFolder, "items", station.Id);
        return new OfflineItemSource(ProductSources.Items(config, spec), spec, new ItemsCopyStore(folder), clock);
    }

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

    /// <summary>The runs saved at the station running now (D40), beside the machine's settings.</summary>
    public SavedRunStore SavedRuns => new(Path.Combine(MachineFolder, "runs", $"{Station!.Id}.json"));

    /// <summary>The columns chosen for the list of the station running now, on this computer (D76), beside the machine's settings.</summary>
    public ChosenColumnsStore ChosenColumns => new(Path.Combine(MachineFolder, "columns-shown", $"{Station!.Id}.json"));

    /// <summary>The folder of orders left for the station running now (D42), or null when it takes none.</summary>
    public OrderFolder? Orders => Station is { Orders: { } orders } && Config is { } config
        ? new OrderFolder(orders, config.ResolveRuntimePath(orders.Folder), Path.Combine(MachineFolder, "orders-printed", $"{Station.Id}.json"))
        : null;

    /// <summary>Whether this machine's settings were lost, so nothing is loaded; and whether they can be begun again, as they cannot while another program holds the file.</summary>
    public (bool Lost, bool CanStartAgain) Settings => Local.Fault is { Lost: true } lost ? (true, lost.Damaged) : (false, false);

    /// <summary>What to say once of this machine's settings, as that they were put back from their copy, or null.</summary>
    public string? SettingsNote => _now.SettingsNote;

    /// <summary>Begin this machine's lost settings again, for its guided setup to ask them (D62). Loading again is its caller's next step.</summary>
    public void StartSettingsAgain()
    {
        LocalSettings.StartAgain(LocalSettingsPath);
        logger.LogWarning("This machine's settings were lost and are begun again in {Path}", LocalSettingsPath);
    }

    /// <summary>Save this machine's settings. The station has what it had until it loads again, which is its caller's next step (<see cref="LoadAsync"/>).</summary>
    public void SaveLocal(LocalSettings settings)
    {
        settings.Save(LocalSettingsPath);
        logger.LogInformation("Saved this machine's settings to {Path}", LocalSettingsPath);
    }
}

/// <summary>What a station found when it read its item source or facts source again.</summary>
public enum SourceCheck
{
    /// <summary>Not checked: the station has no such source, or loaded again meanwhile.</summary>
    NotChecked,

    /// <summary>Read, and the same as the station prints: confirmed current, so its age starts again.</summary>
    Confirmed,

    /// <summary>Read, and not what the station prints, or readable again after it printed from its copy: load again.</summary>
    Changed,

    /// <summary>Not readable, while the station printed what it had read, or a table it did not take: load again, from the copy, to say so.</summary>
    Unreachable,

    /// <summary>Still not readable; the station goes on printing from its copy while the site's limit allows.</summary>
    StillUnreachable,

    /// <summary>
    /// Read, but not whole, while the station printed what it had read, or its copy
    /// because the source could not be read: load again, from the copy, to say so.
    /// </summary>
    NotTaken,

    /// <summary>Still not whole; the station goes on printing from its copy while the site's limit allows.</summary>
    StillNotTaken,

    /// <summary>Failed other than by being unreachable; the station goes on printing what it read, which ages.</summary>
    Failed,
}
