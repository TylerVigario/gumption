using Velopack;
using Velopack.Locators;
using Velopack.Sources;

namespace Gumption.Station.Services;

/// <summary>A newer Gumption found at an update source, and what installing it needs.</summary>
/// <param name="Version">Its version, as people read it.</param>
/// <param name="Found">What the installation that found it needs to download and install it.</param>
public sealed record ProgramRelease(string Version, object Found);

/// <summary>
/// Gumption's own installation (D11): whether this copy can update itself, and the steps
/// of doing it. <c>UpdatesViewModel</c> decides when; this only does.
/// </summary>
public interface IProgramInstall
{
    /// <summary>Whether Gumption's installer installed this copy, which is what lets it update itself.</summary>
    bool Installed { get; }

    /// <summary>The newest release at <paramref name="source"/>, if it is newer than this copy; otherwise null.</summary>
    Task<ProgramRelease?> FindNewerAsync(string source, CancellationToken cancel = default);

    /// <summary>Download <paramref name="release"/>, reporting the percentage done.</summary>
    Task DownloadAsync(ProgramRelease release, IProgress<int>? progress = null, CancellationToken cancel = default);

    /// <summary>
    /// Have the updater install a downloaded <paramref name="release"/> once Gumption has
    /// exited, then start it again with the same command line. Gumption exits next.
    /// </summary>
    void InstallOnExit(ProgramRelease release);
}

/// <summary>Gumption's installation as Velopack made it: its installer, and its Update.exe beside the program.</summary>
public sealed class VelopackInstall : IProgramInstall
{
    public bool Installed => VelopackLocator.IsCurrentSet && VelopackLocator.Current.CurrentlyInstalledVersion is not null;

    public async Task<ProgramRelease?> FindNewerAsync(string source, CancellationToken cancel = default)
    {
        var updates = new UpdateManager(SourceAt(source));
        UpdateInfo? found = await updates.CheckForUpdatesAsync().WaitAsync(cancel).ConfigureAwait(false);
        return found is null ? null : new ProgramRelease(found.TargetFullRelease.Version.ToString(), new Found(updates, found));
    }

    public Task DownloadAsync(ProgramRelease release, IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        var (updates, info) = (Found)release.Found;
        return updates.DownloadUpdatesAsync(info, p => progress?.Report(p), cancel);
    }

    public void InstallOnExit(ProgramRelease release)
    {
        var (updates, info) = (Found)release.Found;
        updates.WaitExitThenApplyUpdates(info.TargetFullRelease, silent: true, restart: true, Environment.GetCommandLineArgs()[1..]);
    }

    /// <summary>
    /// A GitHub repository's address reads its releases through GitHub's API, without a
    /// token, and leaves out those marked as prereleases. Any other web address or a
    /// folder is read as Gumption's packaging writes a release.
    /// </summary>
    internal static IUpdateSource SourceAt(string source) =>
        IsGitHubRepository(source)
            ? new GithubSource(source.TrimEnd('/'), accessToken: null, prerelease: false)
            : Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) && uri.IsFile
                ? new SimpleFileSource(new DirectoryInfo(source))
                : new SimpleWebSource(source);

    /// <summary>Whether <paramref name="source"/> is a GitHub repository's own address, <c>https://github.com/owner/name</c>.</summary>
    public static bool IsGitHubRepository(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out Uri? uri) &&
        uri.Scheme == Uri.UriSchemeHttps &&
        uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) &&
        uri.AbsolutePath.Trim('/').Split('/') is [{ Length: > 0 }, { Length: > 0 }];

    private sealed record Found(UpdateManager Updates, UpdateInfo Info);
}
