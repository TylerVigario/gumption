using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Station.Services;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>
/// Gumption's updates (D11), offered on the station screen's About, which anyone may open;
/// installing asks for the settings PIN (<see cref="MayInstall"/>). The station looks for a
/// newer version when it starts and every <see cref="UpdatesSpec.CheckHours"/> while it
/// runs, if the site lets it, and keeps what it found for About to offer; the station
/// screen says one was found. Installing downloads it, waits for no print, and closes
/// Gumption for the updater, which opens it again as the new version.
/// </summary>
public sealed partial class UpdatesViewModel : ObservableObject
{
    /// <summary>How soon a look that failed is tried again, whatever the site's <see cref="UpdatesSpec.CheckHours"/>.</summary>
    internal static readonly TimeSpan RetryAfterFailure = TimeSpan.FromHours(1);

    private readonly IProgramInstall _install;
    private readonly LabelSession _session;
    private readonly ILogger<UpdatesViewModel> _logger;

    // Ticks often and asks the clock whether a look is due, so a computer that slept
    // through the hour looks when it wakes rather than a period later.
    private readonly System.Windows.Threading.DispatcherTimer _again = new() { Interval = TimeSpan.FromMinutes(1) };
    private ProgramRelease? _found;
    private bool _downloading;
    private DateTimeOffset? _looked;
    private bool _lookFailed;

    public UpdatesViewModel(IProgramInstall install, LabelSession session, ILogger<UpdatesViewModel> logger)
    {
        _install = install;
        _session = session;
        _logger = logger;
        Site = () => _session.Config;
        Busy = () => _session.Printing ? "Gumption is printing. Install once the print has finished." : null;
        Status = Describe();
        _again.Tick += async (_, _) => await LookIfDueAsync();
    }

    /// <summary>Asks the application to close, so the updater can install what was downloaded.</summary>
    public event EventHandler? RestartRequested;

    /// <summary>
    /// Asked before installing, once the station is not printing: whether whoever is at the
    /// screen may, as the station screen asks for the settings PIN. About is open to anyone,
    /// and an install closes Gumption at the counter. Null lets anyone, as in a test.
    /// </summary>
    public Func<bool>? MayInstall { get; set; }

    /// <summary>What Gumption knows about its updates, in a sentence.</summary>
    [ObservableProperty]
    public partial string Status { get; set; }

    /// <summary>How it is shown: a look that failed stops nothing, and an install that failed left the version there was.</summary>
    [ObservableProperty]
    public partial NoticeKind StatusKind { get; set; }

    /// <summary>The newer version found, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallText), nameof(HasNewer), nameof(Notice))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial string? Newer { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand), nameof(InstallCommand))]
    public partial bool Working { get; set; }

    public bool HasNewer => Newer is not null;

    public string InstallText => Newer is null ? "Install and restart" : $"Install {Newer} and restart";

    /// <summary>
    /// What the station screen's status bar says while a newer version waits. It is said
    /// there, not asked, because the person at the counter is seldom the one with the PIN.
    /// Short, to share the bar with the station's own news at 800 DIPs wide.
    /// </summary>
    public string Notice => Newer is null ? string.Empty : $"Gumption {Newer} is available";

    /// <summary>This copy of Gumption.</summary>
    public string Build => BuildInfo.Description;

    /// <summary>Where Gumption looks, and how often, as the site's configuration says.</summary>
    public string Where => Source() is { Length: > 0 } source
        ? $"Looks in {source} when Gumption starts, and every {Hours(Spec.CheckHours)} while it runs."
        : string.Empty;

    private static string Hours(double hours) =>
        hours == 1 ? "hour" : string.Format(CultureInfo.CurrentCulture, "{0:0.##} hours", hours);

    /// <summary>
    /// The site whose <c>updates</c> say whether and where to look: the station's, or on a
    /// computer that opens on the Design screen (D45), which loads no station, the one open there.
    /// </summary>
    public Func<LabelConfig?> Site { get; set; }

    /// <summary>
    /// Why Gumption cannot close to install now, in a sentence, or null when it can: a print
    /// under way, or on the Design screen, designs not yet saved.
    /// </summary>
    public Func<string?> Busy { get; set; }

    private UpdatesSpec Spec => Site()?.Updates ?? new UpdatesSpec();

    /// <summary>The site's source, or Gumption's own releases at its repository.</summary>
    public static string SourceOf(UpdatesSpec spec) => spec.Source ?? BuildInfo.SourceUrl;

    private string Source() => SourceOf(Spec);

    /// <summary>Why Gumption does not look, or null if it may.</summary>
    private string? WhyNot() =>
        !_install.Installed ? "This copy of Gumption was not installed by its installer, so it does not update itself."
        : !Spec.Check ? "This setup turns looking for updates off (updates.check)."
        : Source() is not { Length: > 0 } ? "This setup names nowhere to look for updates (updates.source)."
        : null;

    private string Describe() => WhyNot() ?? "Gumption looks for a newer version when it starts, and again while it runs.";

    private bool CanCheck() => !Working && WhyNot() is null;

    private bool CanInstall() => !Working && Newer is not null && _install.Installed;

    private string Now() => _session.Clock.GetLocalNow().ToString("t", CultureInfo.CurrentCulture);

    /// <summary>
    /// Look now, as the station starts, and then whenever a look is due while it runs. The
    /// site is read afresh each time, so a site changed since says whether and where.
    /// </summary>
    public async Task StartAsync()
    {
        _again.Start();
        await CheckAsync();
    }

    /// <summary>
    /// Look again if <see cref="UpdatesSpec.CheckHours"/> have passed since the last look,
    /// or an hour since one that failed. Not while installing, and not where the site does
    /// not let Gumption look.
    /// </summary>
    internal async Task LookIfDueAsync()
    {
        if (Working || WhyNot() is not null)
        {
            return;
        }

        TimeSpan wait = _lookFailed ? RetryAfterFailure : TimeSpan.FromHours(Spec.CheckHours);
        if (_looked is { } last && _session.Clock.GetUtcNow() - last < wait)
        {
            return;
        }

        await CheckAsync();
    }

    /// <summary>Look for a newer version, if the site lets Gumption look. Never throws: a station that cannot look keeps printing.</summary>
    [RelayCommand(CanExecute = nameof(CanCheck))]
    public async Task CheckAsync()
    {
        StatusKind = NoticeKind.None;
        if (WhyNot() is { } why)
        {
            Status = why;
            return;
        }

        string source = Source();
        Working = true;
        Status = "Looking for a newer version...";
        _looked = _session.Clock.GetUtcNow();
        try
        {
            ProgramRelease? found = await _install.FindNewerAsync(source);
            _found = found;
            Newer = found?.Version;
            _lookFailed = false;
            Status = found is null
                ? $"This is the newest version, as of {Now()}."
                : $"Gumption {found.Version} is ready to install. It was found at {Now()}.";
            _logger.LogInformation("Updates at {Source}: {Found}", source, found?.Version ?? "none newer");
        }
        catch (Exception ex)
        {
            // What was found before stays offered: a source down for an hour has not
            // taken the newer version back.
            _lookFailed = true;
            StatusKind = NoticeKind.Caution;
            Status = $"Could not look for updates at {Now()}: {ex.Message}";
            _logger.LogWarning(ex, "Could not look for updates at {Source}", source);
        }
        finally
        {
            Working = false;
        }
    }

    /// <summary>
    /// Download the newer version, then hand it to the updater and ask Gumption to close.
    /// Refused while the station is printing, before the download and after it.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanInstall))]
    public async Task InstallAsync()
    {
        if (_found is not { } release)
        {
            return;
        }

        StatusKind = NoticeKind.None;
        if (Busy() is { } busy)
        {
            Status = busy;
            return;
        }

        if (MayInstall is { } may && !may())
        {
            return;
        }

        Working = true;
        Status = $"Downloading Gumption {release.Version}...";
        _downloading = true;
        try
        {
            var progress = new Progress<int>(percent =>
            {
                if (_downloading)
                {
                    Status = $"Downloading Gumption {release.Version}: {percent}%";
                }
            });
            await _install.DownloadAsync(release, progress);
            _downloading = false;

            if (Busy() is { } since)
            {
                Status = $"Gumption {release.Version} is downloaded. {since}";
                return;
            }

            _install.InstallOnExit(release);
            Status = $"Gumption closes to install {release.Version}, and opens again.";
            _logger.LogInformation("Installing Gumption {Version}: closing for the updater", release.Version);
            RestartRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
            StatusKind = NoticeKind.Problem;
            Status = $"Gumption {release.Version} was not installed: {ex.Message}";
            _logger.LogError(ex, "Gumption {Version} was not installed", release.Version);
        }
        finally
        {
            _downloading = false;
            Working = false;
        }
    }
}
