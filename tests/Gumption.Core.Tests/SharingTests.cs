using System.Collections.Concurrent;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Gumption.Configuration;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

public sealed class LocationTests
{
    [Theory]
    [InlineData(@"\\server\share\gumption", RemoteKind.Folder)]
    [InlineData(@"G:\Shared\Gumption", RemoteKind.Folder)]
    [InlineData("https://cdn.example.com/gumption/", RemoteKind.Https)]
    [InlineData("davs://nas.example.com/remote.php/dav/files/labels/gumption", RemoteKind.WebDav)]
    [InlineData("s3://labels-bucket/gumption", RemoteKind.S3)]
    [InlineData("sftp://files.example.com/srv/gumption", RemoteKind.Sftp)]
    [InlineData("ftp://files.example.com/gumption", RemoteKind.Ftp)]
    [InlineData("ftps://files.example.com/gumption", RemoteKind.Ftp)]
    public void EveryKindOfLocationIsRecognised(string location, RemoteKind kind)
    {
        RemoteLocation where = RemoteLocation.Parse(new RemoteSpec { Location = location });
        Assert.Null(where.Problem);
        Assert.Equal(kind, where.Kind);
        Assert.Equal(kind != RemoteKind.Https, where.CanWrite);
    }

    [Fact]
    public void WebDavIsReachedOverHttps()
    {
        RemoteLocation where = RemoteLocation.Parse(new RemoteSpec { Location = "davs://nas.example.com/dav/gumption" });
        Assert.Equal("https://nas.example.com/dav/gumption/", where.Uri!.ToString());
    }

    [Theory]
    [InlineData("http://example.com/gumption")]
    [InlineData("dav://nas.example.com/gumption")]
    public void UnencryptedAddressesAreRefusedUnlessAllowed(string location)
    {
        Assert.Contains("not encrypted", RemoteLocation.Parse(new RemoteSpec { Location = location }).Problem, StringComparison.Ordinal);
        Assert.Null(RemoteLocation.Parse(new RemoteSpec { Location = location, AllowUnencrypted = true }).Problem);
    }

    [Theory]
    [InlineData("", "no location")]
    [InlineData("gumption", "is not")]
    [InlineData("ftp://user:secret@files.example.com/gumption", "own fields")]
    [InlineData("gopher://example.com/gumption", "not a kind of location")]
    [InlineData("s3:///gumption", "names its bucket")]
    public void ALocationGumptionCannotUseSaysWhy(string location, string why)
    {
        Assert.Contains(why, RemoteLocation.Parse(new RemoteSpec { Location = location }).Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void ALocationRefusedForHoldingAPasswordIsNamedWithoutIt()
    {
        RemoteLocation refused = RemoteLocation.Parse(new RemoteSpec { Location = "ftp://user:secret@files.example.com/gumption" });
        Assert.NotNull(refused.Problem);
        Assert.Equal("ftp://files.example.com/gumption", refused.Display);
    }

    /// <summary>
    /// A password is kept encrypted for this computer, and a plain one is refused. Each use
    /// has its own: one put in the other's place cannot be read, and the message names
    /// where each is entered.
    /// </summary>
    [Fact]
    public void APasswordIsKeptEncryptedAndAPlainOneIsRefused()
    {
        string stored = SecretStore.Protect("correct horse", SecretUse.SharedSite);
        Assert.DoesNotContain("correct horse", stored, StringComparison.Ordinal);
        Assert.Equal("correct horse", SecretStore.Unprotect(stored, SecretUse.SharedSite));
        Assert.EndsWith("enter it again on the Sharing screen", Assert.Throws<InvalidDataException>(() => SecretStore.Unprotect("correct horse", SecretUse.SharedSite)).Message, StringComparison.Ordinal);
        Assert.Null(SecretStore.Unprotect(null, SecretUse.SharedSite));

        string database = SecretStore.Protect("correct horse", SecretUse.Database);
        Assert.Equal("correct horse", SecretStore.Unprotect(database, SecretUse.Database));
        Assert.EndsWith("enter it again in this computer's guided setup, or on Stations in its menu", Assert.Throws<InvalidDataException>(() => SecretStore.Unprotect(stored, SecretUse.Database)).Message, StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(() => SecretStore.Unprotect(database, SecretUse.SharedSite));
    }
}

public sealed class SnapshotTests
{
    [Fact]
    public void ASnapshotHoldsTheSiteAndNothingOfTheMachineOrWhatStationsWrite()
    {
        using var temp = Fixture.Temp();
        string site = Sites.CopyStarter(temp.File("site"));
        foreach (string written in new[] { "settings.json", @"facts\north\current.json", @"shared\state.json", @"output\label.png", @"logs\prints.csv", @".git\HEAD", @"designs\stocks\half.json.tmp" })
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(site, written))!);
            File.WriteAllText(Path.Combine(site, written), "x");
        }

        LabelConfig config = ConfigLoader.Load(Path.Combine(site, "gumption.jsonc")).Config!;
        StationProfile station = config.Stations[0];
        station.Orders = new OrderSpec { Folder = "orders" };
        string[] stations = [$"items/{station.Id}/current.json", $"runs/{station.Id}.json", $"orders-printed/{station.Id}.json", $"columns-shown/{station.Id}.json", "orders/monday.csv", "orders/done/sunday.csv"];
        foreach (string written in stations.Append("items/products.csv")) // The last is a site's own.
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(site, written))!);
            File.WriteAllText(Path.Combine(site, written), "x");
        }

        string[] paths = [.. SiteSnapshot.Scan(site, config).Select(f => f.Path)];

        Assert.Empty(paths.Intersect(stations));
        Assert.Contains("items/products.csv", paths);
        Assert.Contains("gumption.jsonc", paths);
        Assert.Contains("sample/products.csv", paths);
        Assert.Contains(paths, p => p.StartsWith("designs/templates/", StringComparison.Ordinal));
        Assert.DoesNotContain(paths, p => p.StartsWith("settings", StringComparison.Ordinal) || p.StartsWith("facts/", StringComparison.Ordinal)
            || p.StartsWith("shared/", StringComparison.Ordinal) || p.StartsWith("output/", StringComparison.Ordinal)
            || p.StartsWith("logs/", StringComparison.Ordinal) || p.StartsWith(".git", StringComparison.Ordinal) || p.EndsWith(".tmp", StringComparison.Ordinal));
    }

    [Fact]
    public void ASnapshotUnpacksToExactlyTheSameFiles()
    {
        using var temp = Fixture.Temp();
        string site = Sites.CopyStarter(temp.File("site"));
        IReadOnlyList<SnapshotFile> files = SiteSnapshot.Scan(site, null);
        DateTimeOffset at = new(2026, 12, 9, 15, 30, 0, TimeSpan.Zero);
        (byte[] zip, SnapshotManifest manifest) = SiteSnapshot.Pack(site, files, "desk", null, at);

        SnapshotManifest read = SiteSnapshot.Unpack(zip, temp.File("unpacked"));

        Assert.Equal(manifest.ContentId, read.ContentId);
        Assert.Equal(manifest.ContentId, SiteSnapshot.ContentId(SiteSnapshot.Scan(temp.File("unpacked"), null)));
        Assert.Equal(zip, SiteSnapshot.Pack(site, files, "desk", null, at).Zip); // the same files, the same bytes
        Assert.Matches(@"^snapshots/site-20261209T153000Z-[0-9a-f]{12}\.zip$", SiteSnapshot.NameFor(manifest));
    }

    [Theory]
    [InlineData("designs/templates/a.json", true)]
    [InlineData("sample/products.csv", true)]
    [InlineData("designs/console.json", true)]
    [InlineData("designs/com10.json", true)]
    [InlineData("designs/a.json.", false)]
    [InlineData("designs/a.json ", false)]
    [InlineData("designs./a.json", false)]
    [InlineData("designs/CON", false)]
    [InlineData("designs/con.json", false)]
    [InlineData("nul.txt", false)]
    [InlineData("designs/aux .json", false)]
    [InlineData("COM1", false)]
    [InlineData("lpt9.csv", false)]
    [InlineData("designs/COM\u00B9.json", false)]
    [InlineData("CONIN$", false)]
    [InlineData("../outside.txt", false)]
    [InlineData("designs\\a.json", false)]
    [InlineData("C:/a.json", false)]
    [InlineData("designs//a.json", false)]
    [InlineData(SiteSnapshot.ManifestName, false)]
    public void ASnapshotNamesOnlyFilesWindowsKeepsAsWritten(string path, bool safe) =>
        Assert.Equal(safe, SiteSnapshot.IsSafe(path));

    [Theory]
    [InlineData("tampered")]
    [InlineData("extra")]
    [InlineData("escape")]
    [InlineData("relisted")]
    [InlineData("unlisted")]
    [InlineData("oversized")]
    [InlineData("trailing-dot")]
    [InlineData("device")]
    public void UnpackingTrustsNothingInTheFile(string attack)
    {
        using var temp = Fixture.Temp();
        string site = Sites.CopyStarter(temp.File("site"));
        (byte[] zip, _) = SiteSnapshot.Pack(site, SiteSnapshot.Scan(site, null), "desk", null, DateTimeOffset.UtcNow);

        using (var stream = new MemoryStream())
        {
            stream.Write(zip);
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Update, leaveOpen: true))
            {
                switch (attack)
                {
                    case "tampered":
                        archive.GetEntry("gumption.jsonc")!.Delete();
                        Write(archive, "gumption.jsonc", "{ }");
                        break;
                    case "extra":
                        Write(archive, "designs/templates/smuggled.json", "{ }");
                        break;
                    case "escape":
                        Write(archive, "../../outside.txt", "x");
                        break;
                    case "relisted":
                        // A manifest rewritten to list a file outside the site, with a matching content id.
                        var files = new List<SnapshotFile> { new("../outside.txt", SiteSnapshot.Hash([0x78]), 1) };
                        var manifest = new SnapshotManifest(SiteSnapshot.ManifestFormat, SiteSnapshot.ContentId(files), DateTimeOffset.UtcNow, "x", null, files);
                        archive.GetEntry(SiteSnapshot.ManifestName)!.Delete();
                        Write(archive, SiteSnapshot.ManifestName, System.Text.Json.JsonSerializer.Serialize(manifest, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
                        break;
                    case "unlisted":
                        // A manifest with no file list at all.
                        archive.GetEntry(SiteSnapshot.ManifestName)!.Delete();
                        Write(archive, SiteSnapshot.ManifestName, $"{{ \"format\": \"{SiteSnapshot.ManifestFormat}\", \"contentId\": \"x\" }}");
                        break;
                    case "trailing-dot":
                        // Written as "gumption.jsonc", over the one the manifest lists.
                        Relist(archive, "gumption.jsonc.", "{ }");
                        break;
                    case "device":
                        Relist(archive, "designs/nul.json", "{ }");
                        break;
                    case "oversized":
                        // Sizes whose sum would overflow, rather than be found too large.
                        var huge = new List<SnapshotFile> { new("a.txt", SiteSnapshot.Hash([0x78]), long.MaxValue), new("b.txt", SiteSnapshot.Hash([0x78]), long.MaxValue) };
                        var oversized = new SnapshotManifest(SiteSnapshot.ManifestFormat, SiteSnapshot.ContentId(huge), DateTimeOffset.UtcNow, "x", null, huge);
                        archive.GetEntry(SiteSnapshot.ManifestName)!.Delete();
                        Write(archive, SiteSnapshot.ManifestName, System.Text.Json.JsonSerializer.Serialize(oversized, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)));
                        break;
                }
            }

            zip = stream.ToArray();
        }

        string target = temp.File("unpacked");
        Assert.Throws<InvalidDataException>(() => SiteSnapshot.Unpack(zip, target));
        Assert.False(Directory.Exists(target), "a refused snapshot left files behind");
        Assert.False(File.Exists(Path.Combine(temp.Path, "outside.txt")));
    }

    /// <summary>A file added to the snapshot and to its manifest, with a manifest that is otherwise true.</summary>
    private static void Relist(ZipArchive archive, string name, string text)
    {
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes(text);
        var options = new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web);
        ZipArchiveEntry entry = archive.GetEntry(SiteSnapshot.ManifestName)!;
        SnapshotManifest manifest;
        using (Stream s = entry.Open())
        {
            manifest = System.Text.Json.JsonSerializer.Deserialize<SnapshotManifest>(s, options)!;
        }

        List<SnapshotFile> files = [.. manifest.Files, new(name, SiteSnapshot.Hash(bytes), bytes.Length)];
        entry.Delete();
        Write(archive, SiteSnapshot.ManifestName, System.Text.Json.JsonSerializer.Serialize(manifest with { Files = files, ContentId = SiteSnapshot.ContentId(files) }, options));
        Write(archive, name, text);
    }

    private static void Write(ZipArchive archive, string name, string text)
    {
        using Stream s = archive.CreateEntry(name).Open();
        s.Write(Encoding.UTF8.GetBytes(text));
    }

    [Theory]
    [InlineData("snapshots/../../settings.zip")]
    [InlineData("../current.zip")]
    [InlineData("snapshots/site.json")]
    [InlineData("C:/snapshots/site.zip")]
    public void APointerCanNameOnlyASnapshot(string name)
    {
        var pointer = new SitePointer(SitePointer.CurrentFormat, name, new string('a', 64), 10, "id", DateTimeOffset.UtcNow, "x", null);
        Assert.Throws<InvalidDataException>(() => SitePointer.FromJson(pointer.ToJson()));
    }
}

public sealed class SharedSiteTests
{
    [Fact]
    public async Task APublishedSiteReachesAStationWhichPrintsFromItsOwnCopy()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string desk = Sites.CopyStarter(temp.File("desk"));

        PublishResult published = await Sites.Publish(share, desk, basedOn: null, by: "desk at the office");
        Assert.Equal(PublishOutcome.Published, published.Outcome);
        Assert.True(File.Exists(Path.Combine(share, "current.json")));
        Assert.True(File.Exists(Path.Combine(share, published.Pointer!.Snapshot.Replace('/', '\\'))));

        var station = new SiteFollower(temp.File("station"), Sites.Folder(share));
        FollowResult first = await station.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(FollowOutcome.Installed, first.Outcome);
        Assert.Equal("desk at the office", first.Pointer!.By);

        LoadResult loaded = ConfigLoader.Load(station.InstalledConfig!, station.MachineFolder);
        Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));

        // What a station writes goes beside its settings, never into the copy.
        Assert.StartsWith(station.MachineFolder, loaded.Config!.ResolveRuntimePath("logs/prints.csv"), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"\shared\", loaded.Config.ResolveRuntimePath("logs/prints.csv"), StringComparison.OrdinalIgnoreCase);

        Assert.Equal(FollowOutcome.Current, (await station.RefreshAsync(TestContext.Current.CancellationToken)).Outcome);
    }

    [Fact]
    public async Task AnEditPublishedFromOneStationReachesTheOther()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);

        var north = new SiteFollower(temp.File("north"), Sites.Folder(share));
        var south = new SiteFollower(temp.File("south"), Sites.Folder(share));
        await north.RefreshAsync(TestContext.Current.CancellationToken);
        await south.RefreshAsync(TestContext.Current.CancellationToken);

        var work = new SiteWork(north.SharedFolder);
        WorkStatus status = work.Prepare(north.State.Installed!, north.InstalledFolder!);
        Assert.False(status.HasChanges);
        string template = Directory.EnumerateFiles(Path.Combine(work.Folder, "designs", "templates")).First();
        File.AppendAllText(template, " ");

        using (SiteRemote target = SiteRemotes.Open(Sites.Folder(share), null))
        {
            using var publication = new SitePublication(target, north, work, status, SiteScope.Designs);
            PublishPlan plan = await publication.PlanAsync(TestContext.Current.CancellationToken);
            Assert.Equal([new SiteChange($"designs/templates/{Path.GetFileName(template)}", SiteChangeKind.Changed, Both: false)], plan.Sends);
            PublishResult result = await publication.SendAsync("north", "the design", DateTimeOffset.UtcNow.AddMinutes(1), TestContext.Current.CancellationToken);
            Assert.Equal(PublishOutcome.Published, result.Outcome);
            Assert.Equal(FollowOutcome.Installed, north.Install(result.Pointer!, result.Zip!).Outcome);
            publication.Record(result.Pointer!);
        }

        FollowResult reached = await south.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(FollowOutcome.Installed, reached.Outcome);
        Assert.Equal("north", reached.Pointer!.By);
        Assert.EndsWith(" ", File.ReadAllText(Path.Combine(south.InstalledFolder!, "designs", "templates", Path.GetFileName(template))), StringComparison.Ordinal);
        Assert.False(work.Prepare(north.State.Installed!, north.InstalledFolder!).HasChanges);
    }

    [Fact]
    public async Task ASecondPublisherWorkingFromAnOlderCopyIsStoppedAndAskedNotOverruled()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        PublishResult first = await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);
        string basedOn = first.Pointer!.Snapshot;

        string mine = Sites.CopyStarter(temp.File("mine"));
        string theirs = Sites.CopyStarter(temp.File("theirs"));
        File.AppendAllText(Path.Combine(theirs, "sample", "products.csv"), "\n");
        Assert.Equal(PublishOutcome.Published, (await Sites.Publish(share, theirs, basedOn, by: "south", at: DateTimeOffset.UtcNow.AddMinutes(1))).Outcome);

        PublishResult stopped = await Sites.Publish(share, mine, basedOn, by: "north", at: DateTimeOffset.UtcNow.AddMinutes(2));
        Assert.Equal(PublishOutcome.Conflict, stopped.Outcome);
        Assert.Equal("south", stopped.Theirs!.By);
        Assert.Contains("south published", stopped.Message, StringComparison.Ordinal);

        PublishResult replaced = await Sites.Publish(share, mine, basedOn, by: "north", replaceTheirs: true, at: DateTimeOffset.UtcNow.AddMinutes(3));
        Assert.Equal(PublishOutcome.Published, replaced.Outcome);
        Assert.Equal(stopped.Theirs.Snapshot, replaced.Pointer!.BasedOn);
    }

    [Fact]
    public async Task TwoPublishesAtTheSameMomentCannotBothWin()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        using SiteRemote a = SiteRemotes.Open(Sites.Folder(share), null);
        using SiteRemote b = SiteRemotes.Open(Sites.Folder(share), null);

        bool[] won = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(i => (i % 2 == 0 ? a : b).ReplaceAsync("current.json", Encoding.UTF8.GetBytes($"publisher {i}"), null, TestContext.Current.CancellationToken)));

        Assert.Single(won, w => w);
    }

    /// <summary>
    /// An abandoned lock being let go while something else, such as a virus scanner, has it
    /// open: Windows refuses to delete it, and refuses a new lock in its place, until the other
    /// lets go. The publish waits for that rather than failing.
    /// </summary>
    [Fact]
    public async Task APublishWaitsForAnAbandonedLockBeingLetGo()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string path = Path.Combine(share, "current.json.lock");
        var left = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.DeleteOnClose);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-1));
        var scanner = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        left.Dispose();
        using SiteRemote remote = SiteRemotes.Open(Sites.Folder(share), null);

        Task<bool> publish = remote.ReplaceAsync("current.json", Encoding.UTF8.GetBytes("published"), null, TestContext.Current.CancellationToken);

        // Let go from a thread of its own: on a busy computer this test may be woken seconds
        // late, by when the publish has given up.
        bool waited = false;
        var letGo = new Thread(() =>
        {
            Thread.Sleep(500);
            waited = !publish.IsCompleted;
            scanner.Dispose();
        });
        letGo.Start();

        Assert.True(await publish);
        letGo.Join();
        Assert.True(waited, "the publish waits while the lock is being let go");
        Assert.Equal("published", File.ReadAllText(Path.Combine(share, "current.json")));
        Assert.False(File.Exists(path));
    }

    /// <summary>
    /// A station remembers what it refused, so as not to fetch it at every check. What refused
    /// it may be put right since, by a font installed or Gumption updated: it is tried once
    /// more after a start.
    /// </summary>
    [Fact]
    public async Task WhatWasRefusedIsTriedAgainOnceWhenGumptionStarts()
    {
        CancellationToken ct = TestContext.Current.CancellationToken;
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName, desk = Sites.CopyStarter(temp.File("desk")), machine = temp.File("station");
        PublishResult first = await Sites.Publish(share, desk, null);
        Assert.Equal(FollowOutcome.Installed, (await Started().RefreshAsync(ct)).Outcome);
        File.AppendAllText(Path.Combine(desk, "gumption.jsonc"), "\n// changed\n");
        PublishResult second = await Sites.Publish(share, desk, first.Pointer!.Snapshot);

        // As a run that refused it leaves the machine, with nothing wrong with it now.
        string state = Path.Combine(machine, "shared", "state.json");
        Dictionary<string, object?> kept = JsonSerializer.Deserialize<Dictionary<string, object?>>(File.ReadAllBytes(state))!;
        kept["refused"] = second.Pointer!.Snapshot;
        kept["refusal"] = kept["problem"] = "not installed: the setup has 1 error on this computer";
        File.WriteAllBytes(state, JsonSerializer.SerializeToUtf8Bytes(kept));

        SiteFollower station = Started();
        Assert.Equal(FollowOutcome.Installed, (await station.RefreshAsync(ct)).Outcome);
        Assert.Null(station.State.Refused);
        Assert.Null(station.State.Problem);

        // One this run refuses is fetched once for each start, and no more.
        string snapshot = Path.Combine(share, second.Pointer.Snapshot);
        SitePointer damaged = second.Pointer with { Sha256 = new string('0', 64), Published = second.Pointer.Published.AddMinutes(1), BasedOn = second.Pointer.Snapshot };
        File.WriteAllBytes(Path.Combine(share, SitePointer.FileName), damaged.ToJson());
        Assert.Equal(FollowOutcome.Refused, (await station.RefreshAsync(ct)).Outcome);
        File.Delete(snapshot);
        Assert.Equal(FollowOutcome.Refused, (await station.RefreshAsync(ct)).Outcome);
        Assert.Equal(FollowOutcome.Unreachable, (await Started().RefreshAsync(ct)).Outcome); // looked for again

        SiteFollower Started() => new(machine, Sites.Folder(share), refusedThisRun: new ConcurrentDictionary<string, string>());
    }

    [Fact]
    public async Task ABrokenSiteIsRefusedAndTheStationKeepsPrintingTheLastGoodOne()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        PublishResult good = await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);
        var station = new SiteFollower(temp.File("station"), Sites.Folder(share));
        await station.RefreshAsync(TestContext.Current.CancellationToken);

        // Published around the publisher's own check, as a hand-edited share would be.
        string broken = Sites.CopyStarter(temp.File("broken"));
        Sites.Edit(Path.Combine(broken, "gumption.jsonc"), "\"designFolder\": \"designs\",", "\"designFolder\": \"designs\", \"defaultStation\": \"nowhere\",");
        (byte[] zip, SnapshotManifest manifest) = SiteSnapshot.Pack(broken, SiteSnapshot.Scan(broken, null), "someone", good.Pointer!.Snapshot, DateTimeOffset.UtcNow.AddMinutes(1));
        var pointer = new SitePointer(SitePointer.CurrentFormat, SiteSnapshot.NameFor(manifest), SiteSnapshot.Hash(zip), zip.Length, manifest.ContentId, manifest.Published, "someone", good.Pointer.Snapshot);
        File.WriteAllBytes(Path.Combine(share, pointer.Snapshot.Replace('/', '\\')), zip);
        File.WriteAllBytes(Path.Combine(share, "current.json"), pointer.ToJson());

        FollowResult refused = await station.RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(FollowOutcome.Refused, refused.Outcome);
        Assert.Contains("defaultStation", refused.Problem, StringComparison.Ordinal);
        Assert.Equal(good.Pointer.Snapshot, station.State.Installed!.Snapshot);
        Assert.True(ConfigLoader.Load(station.InstalledConfig!).Ok);
        Assert.Equal(FollowOutcome.Refused, (await station.RefreshAsync(TestContext.Current.CancellationToken)).Outcome);
    }

    [Fact]
    public async Task ASnapshotChangedOnTheShareIsRefused()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        PublishResult good = await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);
        string file = Path.Combine(share, good.Pointer!.Snapshot.Replace('/', '\\'));
        byte[] bytes = File.ReadAllBytes(file);
        bytes[^30] ^= 0xFF;
        File.WriteAllBytes(file, bytes);

        FollowResult result = await new SiteFollower(temp.File("station"), Sites.Folder(share)).RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(FollowOutcome.Refused, result.Outcome);
        Assert.Contains("hash", result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AStationThatCannotReachTheShareKeepsItsCopyAndSaysWhy()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);
        var station = new SiteFollower(temp.File("station"), Sites.Folder(share));
        await station.RefreshAsync(TestContext.Current.CancellationToken);
        DateTimeOffset? confirmed = station.State.Confirmed;

        Directory.Move(share, share + "-gone");
        FollowResult result = await station.RefreshAsync(TestContext.Current.CancellationToken);

        Assert.Equal(FollowOutcome.Unreachable, result.Outcome);
        Assert.Contains("cannot be reached", result.Problem, StringComparison.Ordinal);
        Assert.NotNull(station.InstalledConfig);
        Assert.Equal(confirmed, station.State.Confirmed);
        Assert.Equal(result.Problem, station.State.Problem);
    }

    [Fact]
    public async Task APublishMakesTheSitesFolderButAStationFollowingAMissingOneSaysSo()
    {
        using var temp = Fixture.Temp();
        string share = Path.Combine(temp.File("share"), "labels", "site");
        CancellationToken ct = TestContext.Current.CancellationToken;

        FollowResult missing = await new SiteFollower(temp.File("early"), Sites.Folder(share)).RefreshAsync(ct);
        Assert.Equal(FollowOutcome.Unreachable, missing.Outcome);
        Assert.False(Directory.Exists(share));

        string desk = Sites.CopyStarter(temp.File("desk"));
        using (SiteRemote target = SiteRemotes.Open(Sites.Folder(share)))
        {
            PublishResult result = await SitePublisher.PublishAsync(target, desk, null, null, false, "desk", DateTimeOffset.UtcNow, ct);
            Assert.True(result.Outcome == PublishOutcome.Published, result.Message);
        }

        Assert.Equal(FollowOutcome.Installed, (await new SiteFollower(temp.File("station"), Sites.Folder(share)).RefreshAsync(ct)).Outcome);
    }

    [Fact]
    public async Task APublishNeverMakesADriveOrShareThatIsNotThere()
    {
        using var temp = Fixture.Temp();
        string desk = Sites.CopyStarter(temp.File("desk"));
        string nowhere = @"\\gumption-no-such-host.invalid\share\site";
        using SiteRemote target = SiteRemotes.Open(Sites.Folder(nowhere));

        var ex = await Assert.ThrowsAnyAsync<IOException>(() =>
            SitePublisher.PublishAsync(target, desk, null, null, false, "desk", DateTimeOffset.UtcNow, TestContext.Current.CancellationToken));
        Assert.Contains("cannot be reached", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task NothingPublishedYetIsSaidPlainly()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        FollowResult result = await new SiteFollower(temp.File("station"), Sites.Folder(share)).RefreshAsync(TestContext.Current.CancellationToken);
        Assert.Equal(FollowOutcome.NothingPublished, result.Outcome);
        Assert.Contains("nothing has been published", result.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AWorkingCopyKeepsUnpublishedChangesAndTakesTheRestOfWhatOthersPublish()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        PublishResult first = await Sites.Publish(share, Sites.CopyStarter(temp.File("desk")), null);
        var station = new SiteFollower(temp.File("station"), Sites.Folder(share));
        await station.RefreshAsync(TestContext.Current.CancellationToken);
        var work = new SiteWork(station.SharedFolder);
        work.Prepare(station.State.Installed!, station.InstalledFolder!);
        File.AppendAllText(work.ConfigPath, "\n// changed here\n");

        string other = Sites.CopyStarter(temp.File("other"));
        File.AppendAllText(Path.Combine(other, "sample", "products.csv"), "\n");
        await Sites.Publish(share, other, first.Pointer!.Snapshot, at: DateTimeOffset.UtcNow.AddMinutes(1));
        await station.RefreshAsync(TestContext.Current.CancellationToken);

        WorkStatus status = work.Prepare(station.State.Installed!, station.InstalledFolder!);
        Assert.Equal([new SiteChange("gumption.jsonc", SiteChangeKind.Changed, Both: false)], status.Changes);
        Assert.Equal(station.State.Installed!.Snapshot, status.BasedOn);
        Assert.Contains("changed here", File.ReadAllText(work.ConfigPath), StringComparison.Ordinal);
        Assert.Equal(File.ReadAllText(Path.Combine(other, "sample", "products.csv")), File.ReadAllText(Path.Combine(work.Folder, "sample", "products.csv")));

        work.Reset(station.State.Installed!, station.InstalledFolder!);
        Assert.DoesNotContain("changed here", File.ReadAllText(work.ConfigPath), StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASiteThatNamesAFileOutsideItsFolderIsNotPublished()
    {
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string site = Sites.CopyStarter(temp.File("desk"));
        File.Copy(Path.Combine(site, "sample", "products.csv"), temp.File("products.csv"));
        Sites.Edit(Path.Combine(site, "stations", "station.json"), "\"path\": \"sample/products.csv\"", "\"path\": \"../products.csv\"");

        PublishResult result = await Sites.Publish(share, site, null);
        Assert.Equal(PublishOutcome.Refused, result.Outcome);
        Assert.Contains("../products.csv", result.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(share, "current.json")));
    }

    [Fact]
    public async Task ASiteWhoseItemValuesAreOutsideItsFolderIsNotPublished()
    {
        // Published, every station following it held each product that needed a value
        // from a file it did not have.
        using var temp = Fixture.Temp();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string site = Sites.CopyStarter(temp.File("desk"));
        File.WriteAllText(temp.File("values.csv"), "itemNumber,fixedWeight\n100001,12\n");
        Sites.Edit(Path.Combine(site, "stations", "station.json"), "\"path\": \"sample/products.csv\"", "\"path\": \"sample/products.csv\", \"itemValues\": \"../values.csv\"");

        PublishResult result = await Sites.Publish(share, site, null);
        Assert.Equal(PublishOutcome.Refused, result.Outcome);
        Assert.Contains("../values.csv", result.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(share, "current.json")));
    }

    [Theory]
    [InlineData("time,station,code,name,template,quantity,ok,message", "2026-12-08T10:00:00,north,1,A,t,1,true,ok")]
    [InlineData("time,station,code,name,template,quantity,ok,message,site", "2026-12-08T10:00:00,north,1,A,t,1,true,ok,site-1")]
    [InlineData("time,station,code,name,template,quantity,ok,message,site,packed", "2026-12-08T10:00:00,north,1,A,t,1,true,ok,site-1,2026-12-08")]
    [InlineData("time,station,code,name,template,quantity,ok,message,site,packed,entered", "2026-12-08T10:00:00,north,1,A,t,1,true,ok,site-1,2026-12-08,Lot code: A")]
    [InlineData("time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby", "2026-12-08T10:00:00,north,1,A,t,1,true,ok,site-1,2026-12-08,Lot code: A,2026-12-20")]
    [InlineData("time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price", "2026-12-08T10:00:00,north,1,A,t,1,true,ok,site-1,2026-12-08,Lot code: A,2026-12-20,7.99")]
    public void APrintLogBegunBeforeAColumnGainsIt(string header, string row)
    {
        using var temp = Fixture.Temp();
        string path = temp.File("prints.csv");
        File.WriteAllText(path, $"{header}\n{row}\n", new UTF8Encoding(true));
        LabelConfig config = Fixture.Load();
        StationProfile station = config.Stations[0];
        var label = new Rendering.LabelRenderer(config).Render(station, config.FindTemplate(station.Template)!, Fixture.Products(station.Id)[0], new DateTime(2026, 12, 7), rasterize: false);

        new Printing.PrintLog(path, "site-20261209T153000Z-abcdef123456").Append(station, label, 1, new Printing.PrintOutcome(true, "printed"));

        string[] lines = File.ReadAllLines(path);
        Assert.Equal("time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price,size,recipe", lines[0]);
        Assert.Equal(row, lines[1]);
        Assert.EndsWith(",site-20261209T153000Z-abcdef123456,2026-12-07,,,7.99,7 oz,", lines[^1], StringComparison.Ordinal);
        Assert.Equal(3, lines.Length);
    }
}

/// <summary>
/// AWS Signature Version 4, against the examples AWS publishes: the signature suite's
/// get-vanilla, and the S3 guide's GET and PUT examples.
/// </summary>
public sealed class S3SignerTests
{
    private const string EmptyHash = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    [Fact]
    public void GetVanilla()
    {
        string auth = S3Signer.Authorization("GET", "/", string.Empty,
            [new("host", "example.amazonaws.com"), new("x-amz-date", "20150830T123600Z")],
            EmptyHash, "AKIDEXAMPLE", "wJalrXUtnFEMI/K7MDENG+bPxRfiCYEXAMPLEKEY", "us-east-1", "service",
            new DateTimeOffset(2015, 8, 30, 12, 36, 0, TimeSpan.Zero));

        Assert.Equal("AWS4-HMAC-SHA256 Credential=AKIDEXAMPLE/20150830/us-east-1/service/aws4_request, SignedHeaders=host;x-amz-date, Signature=5fa00fa31553b73ebf1942676e86291e8372ff2a2260956d9b8aae1d763fbf31", auth);
    }

    [Fact]
    public void S3GetObject()
    {
        string auth = S3Signer.Authorization("GET", "/test.txt", string.Empty,
            [new("host", "examplebucket.s3.amazonaws.com"), new("range", "bytes=0-9"), new("x-amz-content-sha256", EmptyHash), new("x-amz-date", "20130524T000000Z")],
            EmptyHash, "AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "us-east-1", "s3",
            new DateTimeOffset(2013, 5, 24, 0, 0, 0, TimeSpan.Zero));

        Assert.EndsWith("SignedHeaders=host;range;x-amz-content-sha256;x-amz-date, Signature=f0e8bdb87c964420e857bd35b5d6ed310bd44f0170aba48dd91039c6036bdb41", auth, StringComparison.Ordinal);
    }

    [Fact]
    public void S3PutObject()
    {
        string payload = S3Signer.Hex(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes("Welcome to Amazon S3.")));
        string auth = S3Signer.Authorization("PUT", "/" + S3Signer.EncodePath("test$file.text"), string.Empty,
            [
                new("date", "Fri, 24 May 2013 00:00:00 GMT"),
                new("host", "examplebucket.s3.amazonaws.com"),
                new("x-amz-content-sha256", payload),
                new("x-amz-date", "20130524T000000Z"),
                new("x-amz-storage-class", "REDUCED_REDUNDANCY"),
            ],
            payload, "AKIAIOSFODNN7EXAMPLE", "wJalrXUtnFEMI/K7MDENG/bPxRfiCYEXAMPLEKEY", "us-east-1", "s3",
            new DateTimeOffset(2013, 5, 24, 0, 0, 0, TimeSpan.Zero));

        Assert.EndsWith("Signature=98ad721746da40c64f1a55b78f14c238d841ea1380cd77a1b5971af0ece108bd", auth, StringComparison.Ordinal);
    }
}
