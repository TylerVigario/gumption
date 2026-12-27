using Gumption.Configuration;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

/// <summary>The earlier versions of a shared site's designs, followed back through its publishes (D44).</summary>
public sealed class SiteHistoryTests
{
    private const string Shelf = "shelf-2x1";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>A shared site published <paramref name="times"/> times, a minute apart, one design changed each time.</summary>
    private static async Task<(string Share, SitePointer Last, SiteFollower Follower)> Published(TempFolder temp, int times)
    {
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string desk = Sites.CopyStarter(temp.File("desk"));
        string file = Path.Combine(desk, "designs", "templates", Shelf + ".json");
        SitePointer? last = null;
        for (int i = 1; i <= times; i++)
        {
            TemplateSpec design = DesignStore.ReadTemplate(File.ReadAllText(file))!;
            design.Name = $"Version {i}";
            File.WriteAllText(file, DesignStore.Serialize(design));
            last = (await Sites.Publish(share, desk, last?.Snapshot, by: $"desk {i}", at: DateTimeOffset.UtcNow.AddMinutes(i - times))).Pointer!;
        }

        var follower = new SiteFollower(Directory.CreateDirectory(temp.File("machine")).FullName, Sites.Folder(share));
        Assert.Equal(FollowOutcome.Installed, (await follower.RefreshAsync(Ct)).Outcome);
        return (share, last!, follower);
    }

    private static List<DesignVersion> Of(SiteHistory history) => [.. history.Versions.Where(v => v.Id == Shelf)];

    /// <summary>
    /// Ten publishes at a time, newest first. The oldest read so far may have been so for
    /// longer, and says so until what came before it is read.
    /// </summary>
    [Fact]
    public async Task PublishesAreFollowedBackAFewAtATime()
    {
        using var temp = new TempFolder();
        (string share, _, SiteFollower follower) = await Published(temp, SiteHistory.AtATime + 2);
        SiteHistory history = follower.History();

        await history.ReadMoreAsync(Ct);
        Assert.True(history.HasMore);
        Assert.Equal(Enumerable.Range(3, 10).Reverse().Select(i => $"Version {i}"), Of(history).Select(v => v.Name));
        Assert.Equal((true, false), (Of(history)[^1].OrEarlier, Of(history)[0].OrEarlier));

        // One that never changed is one version, dated by the oldest publish read.
        Assert.Equal("desk 3", history.Versions.Single(v => v.Id == "product-4x6").By);

        await history.ReadMoreAsync(Ct);
        Assert.False(history.HasMore);
        Assert.Equal(12, Of(history).Count);
        Assert.DoesNotContain(history.Versions, v => v.OrEarlier);
        Assert.Equal("desk 1", history.Versions.Single(v => v.Id == "product-4x6").By);

        // Read once, kept here: looked at again without the shared location.
        Directory.Move(share, share + "-away");
        SiteHistory again = follower.History();
        await again.ReadMoreAsync(Ct);
        await again.ReadMoreAsync(Ct);
        Assert.Null(again.Problem);
        Assert.Equal(history.Versions, again.Versions);
    }

    /// <summary>What was found before a publish that is gone, or damaged, is still shown, with why there is no more.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APublishGoneOrDamagedStopsThereAndSaysSo(bool damaged)
    {
        using var temp = new TempFolder();
        (string share, SitePointer last, SiteFollower follower) = await Published(temp, 3);
        string second = Path.Combine(share, last.BasedOn!);
        if (damaged)
        {
            File.WriteAllBytes(second, File.ReadAllBytes(second)[..^500]);
        }
        else
        {
            File.Delete(second);
        }

        SiteHistory history = follower.History();
        await history.ReadMoreAsync(Ct);
        Assert.NotNull(history.Problem);
        Assert.Equal(damaged, history.HasMore);
        Assert.Equal(("Version 3", true), (Of(history).Single().Name, Of(history).Single().OrEarlier));
    }

    /// <summary>A snapshot put under another's name is not that publish.</summary>
    [Fact]
    public async Task ASnapshotUnderAnothersNameIsRefused()
    {
        using var temp = new TempFolder();
        (string share, SitePointer last, SiteFollower follower) = await Published(temp, 2);
        File.Copy(Path.Combine(share, last.Snapshot), Path.Combine(share, last.BasedOn!), overwrite: true);
        SiteHistory history = follower.History();
        await history.ReadMoreAsync(Ct);
        Assert.Contains("another publish", history.Problem);
    }

    /// <summary>A save keeps what it replaces only when asked, once, and not when nothing changed.</summary>
    [Fact]
    public async Task ASaveKeepsWhatItReplaces()
    {
        using var temp = new TempFolder();
        string desk = Sites.CopyStarter(temp.File("desk"));
        LabelConfig config = ConfigLoader.Load(Path.Combine(desk, "gumption.jsonc")).Config!;
        TemplateSpec design = config.Templates.Single(t => t.Id == Shelf);
        string kept = Path.Combine(config.DesignFolderPath!, SavedDesigns.FolderName);

        DesignStore.Save(config, design);
        Assert.False(Directory.Exists(kept));
        DesignStore.Save(config, [], [design], [], keepEarlier: true);
        Assert.False(Directory.Exists(kept), "written as it was: nothing to keep");

        string was = design.Name;
        design.Name = "Changed";
        design.Id = "renamed";
        DesignStore.Save(config, [], [design], [], keepEarlier: true);
        var history = new SavedDesigns(config);
        await history.ReadMoreAsync(Ct);
        DesignVersion version = Assert.Single(history.Versions);
        Assert.Equal((Shelf, was), (version.Id, version.Name));
        Assert.True(ConfigLoader.Load(Path.Combine(desk, "gumption.jsonc")).Ok, "what is kept is not read as a design");
    }
}
