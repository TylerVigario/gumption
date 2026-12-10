using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The Design screen on a computer that follows a shared site: Save publishes, and a conflict asks.</summary>
public sealed class DesignScreenTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task KeepTheirsOpensTheirs()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(station.Machine, Sites.Folder(site.Share)).RefreshAsync(Ct)).Outcome);

        string work = await ChangedAfterSomeoneElsePublished(station, site);
        DesignerViewModel design = station.Design();
        design.Start(null);
        string? asked = null;
        design.Choose = (question, _, _) =>
        {
            asked = question;
            return false; // Keep theirs
        };

        await design.SaveCommand.ExecuteAsync(null);
        Assert.Contains("someone else published", asked, StringComparison.Ordinal);
        Assert.StartsWith("Kept theirs", design.Status, StringComparison.Ordinal);
        Assert.DoesNotContain("changed here", File.ReadAllText(work), StringComparison.Ordinal);
    }

    [Fact]
    public async Task KeepTheirsKeepsTheChangesWhenTheirsCannotBeOpenedHere()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);

        // This computer reads the site through a copy that has not caught up, as a CDN in
        // front of it can be, and publishes to the share behind it.
        string cache = temp.File("cache");
        Copy(site.Share, cache);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(cache), publish: Sites.Folder(site.Share));
        Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(station.Machine, Sites.Folder(cache)).RefreshAsync(Ct)).Outcome);

        string work = await ChangedAfterSomeoneElsePublished(station, site);
        DesignerViewModel design = station.Design();
        design.Start(null);
        design.Choose = (_, _, _) => false; // Keep theirs

        await design.SaveCommand.ExecuteAsync(null);
        Assert.Contains("Theirs could not be opened here", design.Status, StringComparison.Ordinal);
        Assert.Contains("changed here", File.ReadAllText(work), StringComparison.Ordinal);
    }

    /// <summary>
    /// Open the Design screen on <paramref name="station"/>, let someone else publish, then
    /// change this computer's working copy, as an edit not yet saved would. The working
    /// copy's configuration file.
    /// </summary>
    private static async Task<string> ChangedAfterSomeoneElsePublished(TestStation station, PublishedSite site)
    {
        station.Design().Start(null); // makes the working copy from the copy installed
        await site.PublishChange("someone else", site.First.Pointer!.Snapshot);
        string work = new SiteWork(Path.Combine(station.Machine, "shared")).ConfigPath;
        Assert.True(File.Exists(work), "the Design screen made no working copy");
        File.AppendAllText(work, "\n// changed here\n");
        return work;
    }

    private static void Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }
}
