using System.Text.Json.Nodes;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A shared site (D8) when things go wrong around it: a pointer written by something other
/// than Gumption, a cache that has not caught up, this computer's own disk in the way, two
/// installs at once, a site naming its own files by their full paths.
/// </summary>
public sealed class SharingFaultTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("snapshot")]
    [InlineData("sha256")]
    [InlineData("contentId")]
    [InlineData("by")]
    public async Task APointerMissingAFieldIsRefusedRatherThanStoppingTheStation(string missing)
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        PublishResult published = await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);
        JsonObject pointer = JsonNode.Parse(published.Pointer!.ToJson())!.AsObject();
        Assert.True(pointer.Remove(missing), $"the pointer has no \"{missing}\"");
        byte[] written = System.Text.Encoding.UTF8.GetBytes(pointer.ToJsonString());

        Assert.Throws<InvalidDataException>(() => SitePointer.FromJson(written));

        File.WriteAllBytes(Path.Combine(share, SitePointer.FileName), written);
        FollowResult result = await new SiteFollower(temp.File("station"), Sites.Folder(share)).RefreshAsync(Ct);
        Assert.Equal(FollowOutcome.Unreachable, result.Outcome);
        Assert.Contains("missing", result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnEarlierPublishStillNamedByACacheDoesNotTakeAStationBack()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string desk = Sites.CopyStarter(temp.File("desk"));
        PublishResult first = await Sites.Publish(share, desk, null);
        byte[] firstPointer = File.ReadAllBytes(Path.Combine(share, SitePointer.FileName));
        var station = new SiteFollower(temp.File("station"), Sites.Folder(share));
        await station.RefreshAsync(Ct);

        File.AppendAllText(Path.Combine(desk, "sample", "products.csv"), "\n");
        PublishResult second = await Sites.Publish(share, desk, first.Pointer!.Snapshot, at: DateTimeOffset.UtcNow.AddMinutes(1));
        Assert.Equal(FollowOutcome.Installed, (await station.RefreshAsync(Ct)).Outcome);

        // A cache in front of the site, or a sync client, serves the first pointer again.
        File.WriteAllBytes(Path.Combine(share, SitePointer.FileName), firstPointer);
        FollowResult stale = await station.RefreshAsync(Ct);
        Assert.Equal(FollowOutcome.Earlier, stale.Outcome);
        Assert.Equal(second.Pointer!.Snapshot, station.State.Installed!.Snapshot);
        Assert.NotNull(station.InstalledConfig);

        // A publish made on top of the one installed is taken, though its publisher's clock is behind.
        File.WriteAllBytes(Path.Combine(share, SitePointer.FileName), second.Pointer.ToJson());
        File.AppendAllText(Path.Combine(desk, "sample", "products.csv"), "\n");
        PublishResult third = await Sites.Publish(share, desk, second.Pointer.Snapshot, at: DateTimeOffset.UtcNow.AddMinutes(-30));
        Assert.Equal(PublishOutcome.Published, third.Outcome);
        Assert.Equal(FollowOutcome.Installed, (await station.RefreshAsync(Ct)).Outcome);
        Assert.Equal(third.Pointer!.Snapshot, station.State.Installed!.Snapshot);
    }

    [Fact]
    public async Task AnInstallThisComputerGotInTheWayOfIsTriedAgainNotRefused()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string desk = Sites.CopyStarter(temp.File("desk"));
        PublishResult first = await Sites.Publish(share, desk, null);
        var station = new SiteFollower(temp.File("station"), Sites.Folder(share));
        await station.RefreshAsync(Ct);
        File.AppendAllText(Path.Combine(desk, "sample", "products.csv"), "\n");
        PublishResult second = await Sites.Publish(share, desk, first.Pointer!.Snapshot, at: DateTimeOffset.UtcNow.AddMinutes(1));

        // Something on this computer, such as a virus scanner, holds a file where the copy goes.
        string final = Path.Combine(station.SharedFolder, "sites", second.Pointer!.Name);
        Directory.CreateDirectory(final);
        using (new FileStream(Path.Combine(final, "held.tmp"), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            FollowResult held = await station.RefreshAsync(Ct);
            Assert.Equal(FollowOutcome.Failed, held.Outcome);
            Assert.Contains("tries again", held.Problem, StringComparison.Ordinal);
            Assert.Null(station.State.Refused);
            Assert.Equal(first.Pointer.Snapshot, station.State.Installed!.Snapshot);
        }

        Assert.Equal(FollowOutcome.Installed, (await station.RefreshAsync(Ct)).Outcome);
        Assert.Equal(second.Pointer.Snapshot, station.State.Installed!.Snapshot);
    }

    [Fact]
    public async Task InstallingWhatIsInstalledAlreadyLeavesTheCopyInUseAlone()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        PublishResult published = await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);
        var station = new SiteFollower(temp.File("station"), Sites.Folder(share));
        Assert.Equal(FollowOutcome.Installed, (await station.RefreshAsync(Ct)).Outcome);

        // The station reads its copy while a second install of the same publish, begun
        // before the first finished, gets the lock.
        using (new FileStream(station.InstalledConfig!, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(FollowOutcome.Current, station.Install(published.Pointer!, published.Zip!).Outcome);
        }

        Assert.Null(station.State.Refused);
        Assert.NotNull(station.InstalledConfig);
    }

    [Fact]
    public async Task ARefusalIsKeptApartFromALaterProblem()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        PublishResult good = await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);
        var station = new SiteFollower(temp.File("station"), Sites.Folder(share));
        await station.RefreshAsync(Ct);

        // A snapshot changed on the share, refused.
        File.AppendAllText(Path.Combine(temp.File("desk"), "sample", "products.csv"), "\n");
        PublishResult second = await Sites.Publish(share, temp.File("desk"), good.Pointer!.Snapshot, at: DateTimeOffset.UtcNow.AddMinutes(1));
        string zip = Path.Combine(share, second.Pointer!.Snapshot.Replace('/', '\\'));
        byte[] bytes = File.ReadAllBytes(zip);
        bytes[^30] ^= 0xFF;
        File.WriteAllBytes(zip, bytes);
        FollowResult refused = await station.RefreshAsync(Ct);
        Assert.Equal(FollowOutcome.Refused, refused.Outcome);

        // Then the share cannot be reached: the problem now is that, and the refusal is kept.
        Directory.Move(share, share + "-gone");
        await station.RefreshAsync(Ct);
        Assert.NotEqual(station.State.Refusal, station.State.Problem);
        Assert.Equal(refused.Problem, station.State.Refusal);

        // Reached again, still naming the refused one: the refusal is the problem again.
        Directory.Move(share + "-gone", share);
        FollowResult again = await station.RefreshAsync(Ct);
        Assert.Equal(FollowOutcome.Refused, again.Outcome);
        Assert.Equal(refused.Problem, again.Problem);
        Assert.Equal(station.State.Refusal, station.State.Problem);
    }

    [Fact]
    public async Task ASiteThatNamesItsOwnFileByItsFullPathIsNotPublished()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string site = Sites.CopyStarter(temp.File("desk"));
        string full = Path.Combine(site, "sample", "products.csv").Replace('\\', '/');
        Sites.Edit(Path.Combine(site, "stations", "station.json"), "\"path\": \"sample/products.csv\"", $"\"path\": \"{full}\"");

        PublishResult result = await Sites.Publish(share, site, null);
        Assert.Equal(PublishOutcome.Refused, result.Outcome);
        Assert.Contains("by its full path", result.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(share, SitePointer.FileName)));
    }
}
