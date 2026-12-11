using Velopack;

namespace Gumption.Station;

/// <summary>
/// On trial: updates the installed Gumption from a folder or an address Velopack's packaging
/// wrote releases to, reporting each step on the console. It changes only an installed copy:
/// one run from a build folder says so and does nothing.
/// </summary>
internal static class ProgramUpdate
{
    public static int Apply(string source)
    {
        var updates = new UpdateManager(source);
        if (!updates.IsInstalled)
        {
            Console.WriteLine("This Gumption was not installed by its installer, so it does not update itself.");
            return 3;
        }

        Console.WriteLine($"Installed: {updates.CurrentVersion}. Looking in {source}.");
        UpdateInfo? found = updates.CheckForUpdates();
        if (found is null)
        {
            Console.WriteLine("No newer version there.");
            return 0;
        }

        Console.WriteLine($"Found {found.TargetFullRelease.Version}; downloading.");
        updates.DownloadUpdates(found);
        Console.WriteLine($"Downloaded; {found.TargetFullRelease.Version} replaces {updates.CurrentVersion} once this exits.");
        updates.WaitExitThenApplyUpdates(found.TargetFullRelease, silent: true, restart: false);
        return 0;
    }
}
