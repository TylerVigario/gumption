using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Gumption.Configuration;
using Gumption.Station.Services;
using Microsoft.Extensions.Logging;

namespace Gumption.Station.ViewModels;

/// <summary>
/// Gumption's updates (D11), on the station's Settings screen, behind the PIN. The station
/// looks for a newer version when it starts, if the site lets it, and keeps what it found
/// for Settings to offer. Installing downloads it, waits for no print, and closes Gumption
/// for the updater, which opens it again as the new version.
/// </summary>
public sealed partial class UpdatesViewModel : ObservableObject
{
    private readonly IProgramInstall _install;
    private readonly LabelSession _session;
    private readonly ILogger<UpdatesViewModel> _logger;
    private ProgramRelease? _found;
    private bool _downloading;

    public UpdatesViewModel(IProgramInstall install, LabelSession session, ILogger<UpdatesViewModel> logger)
    {
        _install = install;
        _session = session;
        _logger = logger;
        Status = Describe();
    }

    /// <summary>Asks the application to close, so the updater can install what was downloaded.</summary>
    public event EventHandler? RestartRequested;

    /// <summary>What Gumption knows about its updates, in a sentence.</summary>
    [ObservableProperty]
    public partial string Status { get; set; }

    /// <summary>The newer version found, if any.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstallText), nameof(HasNewer))]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand))]
    public partial string? Newer { get; set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CheckCommand), nameof(InstallCommand))]
    public partial bool Working { get; set; }

    public bool HasNewer => Newer is not null;

    public string InstallText => Newer is null ? "Install and restart" : $"Install {Newer} and restart";

    /// <summary>This copy of Gumption.</summary>
    public string Build => BuildInfo.Description;

    /// <summary>Where Gumption looks, as the site's configuration says.</summary>
    public string Where => Source() is { Length: > 0 } source ? $"Looks in {source}" : string.Empty;

    private UpdatesSpec Spec => _session.Config?.Updates ?? new UpdatesSpec();

    /// <summary>The site's source, or Gumption's own releases at its repository.</summary>
    public static string SourceOf(UpdatesSpec spec) => spec.Source ?? BuildInfo.SourceUrl;

    private string Source() => SourceOf(Spec);

    /// <summary>Why Gumption does not look, or null if it may.</summary>
    private string? WhyNot() =>
        !_install.Installed ? "This copy of Gumption was not installed by its installer, so it does not update itself."
        : !Spec.Check ? "This site's configuration turns looking for updates off (updates.check)."
        : Source() is not { Length: > 0 } ? "This site's configuration names nowhere to look for updates (updates.source)."
        : null;

    private string Describe() => WhyNot() ?? "Gumption looks for a newer version each time it starts.";

    private bool CanCheck() => !Working && WhyNot() is null;

    private bool CanInstall() => !Working && Newer is not null && _install.Installed;

    private string Now() => _session.Clock.GetLocalNow().ToString("t", CultureInfo.CurrentCulture);

    /// <summary>Look for a newer version, if the site lets Gumption look. Never throws: a station that cannot look keeps printing.</summary>
    [RelayCommand(CanExecute = nameof(CanCheck))]
    public async Task CheckAsync()
    {
        if (WhyNot() is { } why)
        {
            Status = why;
            return;
        }

        string source = Source();
        Working = true;
        Status = "Looking for a newer version...";
        try
        {
            ProgramRelease? found = await _install.FindNewerAsync(source);
            _found = found;
            Newer = found?.Version;
            Status = found is null
                ? $"This is the newest version, as of {Now()}."
                : $"Gumption {found.Version} is ready to install. It was found at {Now()}.";
            _logger.LogInformation("Updates at {Source}: {Found}", source, found?.Version ?? "none newer");
        }
        catch (Exception ex)
        {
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

        if (_session.Printing)
        {
            Status = "Gumption is printing. Install once the print has finished.";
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

            if (_session.Printing)
            {
                Status = $"Gumption {release.Version} is downloaded. Gumption is printing; install once the print has finished.";
                return;
            }

            _install.InstallOnExit(release);
            Status = $"Gumption closes to install {release.Version}, and opens again.";
            _logger.LogInformation("Installing Gumption {Version}: closing for the updater", release.Version);
            RestartRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex)
        {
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
