using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// A stand-in server on this computer, speaking just enough WebDAV or S3 for the transports'
/// requests: GET, PUT with If-Match and If-None-Match, ETags, and for WebDAV, MKCOL and a
/// 409 for a PUT into a folder that is not there. Not a real server; the real ones are
/// <see cref="RealServerTests"/>.
/// </summary>
internal sealed class StandInServer : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Dictionary<string, byte[]> _files = new(StringComparer.Ordinal);
    private readonly HashSet<string> _folders = new(StringComparer.Ordinal) { "/" };
    private readonly object _gate = new();
    private readonly CancellationTokenSource _closing = new();
    private readonly bool _s3;

    public StandInServer(bool s3, params string[] folders)
    {
        _s3 = s3;
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        Port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        _listener.Prefixes.Add($"http://localhost:{Port}/");
        _listener.Start();
        _folders.UnionWith(folders);
        _ = Task.Run(Serve);
    }

    public int Port { get; }

    /// <summary>Whether it gives ETags, as most servers do and some WebDAV servers do not.</summary>
    public bool ETags { get; set; } = true;

    public List<string> Authorizations { get; } = [];

    /// <summary>Folders that answer MKCOL with 403 though they are there, as a Nextcloud user's own folders do.</summary>
    public HashSet<string> Locked { get; } = new(StringComparer.Ordinal);

    /// <summary>For S3: answer 403 AccessDenied for a file that is not there, as Amazon S3 does to keys that may not list the bucket.</summary>
    public bool DenyMissing { get; set; }

    /// <summary>Send a file this many bytes at a time, with <see cref="TricklePause"/> between: a slow line. 0 sends it at once.</summary>
    public int TrickleBytes { get; set; }

    public TimeSpan TricklePause { get; set; }

    /// <summary>Send a file without saying its length first, as an answer streamed without end does.</summary>
    public bool Unsized { get; set; }

    /// <summary>Put a file on the server, as if published.</summary>
    public void Put(string path, byte[] content)
    {
        lock (_gate)
        {
            _files[path] = content;
        }
    }

    public void Dispose()
    {
        _closing.Cancel();
        _listener.Close();
    }

    private async Task Serve()
    {
        while (_listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await _listener.GetContextAsync();
            }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                return;
            }

            try
            {
                Handle(context.Request, context.Response);
                context.Response.Close();
            }
            catch (Exception ex) when (ex is HttpListenerException or IOException or ObjectDisposedException or InvalidOperationException)
            {
                // The client gave up partway, as a test of giving up makes it.
                context.Response.Abort();
            }
        }
    }

    private void Handle(HttpListenerRequest request, HttpListenerResponse response)
    {
        string path = Uri.UnescapeDataString(request.Url!.AbsolutePath);
        using var body = new MemoryStream();
        request.InputStream.CopyTo(body);
        byte[] content = body.ToArray();

        lock (_gate)
        {
            Authorizations.Add(request.Headers["Authorization"] ?? string.Empty);

            // As S3 does: a request signed more than 15 minutes from the server's clock is refused.
            if (_s3 && DateTimeOffset.TryParseExact(request.Headers["x-amz-date"], "yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.AssumeUniversal, out DateTimeOffset signed)
                && (signed - DateTimeOffset.UtcNow).Duration() > TimeSpan.FromMinutes(15))
            {
                response.StatusCode = 403;
                response.OutputStream.Write("<Error><Code>RequestTimeTooSkewed</Code><Message>The difference between the request time and the server&#39;s time is too large.</Message></Error>"u8);
                return;
            }

            if (_s3 && request.Headers["x-amz-content-sha256"] != Convert.ToHexStringLower(SHA256.HashData(content)))
            {
                response.StatusCode = 400; // what a real service says to a payload hash that does not match
                return;
            }

            switch (request.HttpMethod)
            {
                case "GET":
                    if (_files.TryGetValue(path, out byte[]? file))
                    {
                        if (ETags)
                        {
                            response.AddHeader("ETag", Tag(file));
                        }

                        if (Unsized)
                        {
                            response.SendChunked = true;
                        }
                        else
                        {
                            response.ContentLength64 = file.Length;
                        }

                        for (int at = 0; at < file.Length; at += TrickleBytes > 0 ? TrickleBytes : file.Length)
                        {
                            if (at > 0 && _closing.Token.WaitHandle.WaitOne(TricklePause))
                            {
                                return;
                            }

                            response.OutputStream.Write(file, at, Math.Min(TrickleBytes > 0 ? TrickleBytes : file.Length, file.Length - at));
                            response.OutputStream.Flush();
                        }
                    }
                    else if (_s3 && DenyMissing)
                    {
                        response.StatusCode = 403;
                        response.OutputStream.Write("<Error><Code>AccessDenied</Code><Message>Access Denied</Message></Error>"u8);
                    }
                    else
                    {
                        response.StatusCode = 404;
                    }

                    return;

                case "PUT":
                    if (!_s3 && !_folders.Contains(path[..(path.LastIndexOf('/') + 1)]))
                    {
                        response.StatusCode = 409;
                        return;
                    }

                    bool exists = _files.TryGetValue(path, out byte[]? current);
                    if ((request.Headers["If-None-Match"] == "*" && exists)
                        || (request.Headers["If-Match"] is { } match && (!exists || match != Tag(current!))))
                    {
                        response.StatusCode = 412;
                        return;
                    }

                    _files[path] = content;
                    response.StatusCode = 201;
                    return;

                case "MKCOL":
                    // As a real server: a folder is made only inside one that exists.
                    string folder = path.TrimEnd('/') + "/";
                    if (Locked.Contains(folder))
                    {
                        response.StatusCode = 403;
                        return;
                    }

                    string parent = folder[..(folder.TrimEnd('/').LastIndexOf('/') + 1)];
                    response.StatusCode = _folders.Contains(folder) ? 405 : !_folders.Contains(parent) ? 409 : _folders.Add(folder) ? 201 : 405;
                    return;

                default:
                    response.StatusCode = 405;
                    return;
            }
        }
    }

    private static string Tag(byte[] content) => "\"" + Convert.ToHexStringLower(SHA256.HashData(content))[..16] + "\"";
}

public sealed class RemoteTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>Publish, follow, publish again, and be refused a publish from an older copy.</summary>
    internal static async Task PublishFollowAndConflict(RemoteSpec spec, string? secret, string machine, string desk)
    {
        Sites.CopyStarter(desk);
        PublishResult first;
        using (SiteRemote target = SiteRemotes.Open(spec, secret))
        {
            first = await SitePublisher.PublishAsync(target, desk, null, null, replaceTheirs: true, "desk", DateTimeOffset.UtcNow, Ct);
            Assert.True(first.Outcome == PublishOutcome.Published, first.Message);
        }

        var station = new SiteFollower(machine, spec, s => SiteRemotes.Open(s, secret));
        FollowResult followed = await station.RefreshAsync(Ct);
        Assert.True(followed.Outcome is FollowOutcome.Installed or FollowOutcome.Current, followed.Problem);
        Assert.Equal(first.Pointer!.Snapshot, station.State.Installed!.Snapshot);

        File.AppendAllText(Path.Combine(desk, "sample", "products.csv"), "\n");
        using (SiteRemote target = SiteRemotes.Open(spec, secret))
        {
            RemoteObject? before = await target.ReadAsync(SitePointer.FileName, Ct);
            PublishResult second = await SitePublisher.PublishAsync(target, desk, null, first.Pointer.Snapshot, false, "desk", DateTimeOffset.UtcNow.AddSeconds(1), Ct);
            Assert.True(second.Outcome == PublishOutcome.Published, second.Message);

            // The server's own check, not the publisher's: a replace of what has since changed is refused.
            Assert.False(await target.ReplaceAsync(SitePointer.FileName, first.Pointer.ToJson(), before, Ct), "a stale replace was accepted");
            Assert.False(await target.ReplaceAsync(SitePointer.FileName, first.Pointer.ToJson(), null, Ct), "a first-publish replace over an existing pointer was accepted");

            PublishResult stale = await SitePublisher.PublishAsync(target, desk, null, first.Pointer.Snapshot, false, "other desk", DateTimeOffset.UtcNow.AddSeconds(2), Ct);
            Assert.Equal(PublishOutcome.Conflict, stale.Outcome);
            Assert.Equal(second.Pointer!.Snapshot, stale.Theirs!.Snapshot);

            FollowResult updated = await station.RefreshAsync(Ct);
            Assert.True(updated.Outcome == FollowOutcome.Installed, updated.Problem);
            Assert.Equal(second.Pointer.Snapshot, updated.Pointer!.Snapshot);
        }
    }

    [Fact]
    public async Task WebDav()
    {
        // No folder for the site yet: the first publish makes it, from the top down.
        using var temp = Fixture.Temp();
        using var server = new StandInServer(s3: false);
        var spec = new RemoteSpec { Location = $"dav://localhost:{server.Port}/labels/site", User = "labels", AllowUnencrypted = true };

        await PublishFollowAndConflict(spec, "secret", temp.File("station"), temp.File("desk"));

        Assert.All(server.Authorizations, a => Assert.Equal("Basic " + Convert.ToBase64String("labels:secret"u8.ToArray()), a));
    }

    [Fact]
    public async Task WebDavWithoutETagsStillStopsAStalePublish()
    {
        using var temp = Fixture.Temp();
        using var server = new StandInServer(s3: false, "/site/") { ETags = false };
        var spec = new RemoteSpec { Location = $"dav://localhost:{server.Port}/site", AllowUnencrypted = true };

        await PublishFollowAndConflict(spec, null, temp.File("station"), temp.File("desk"));
    }

    [Fact]
    public async Task S3()
    {
        using var temp = Fixture.Temp();
        using var server = new StandInServer(s3: true);
        var spec = new RemoteSpec
        {
            Location = "s3://labels/gumption",
            User = "AKIDEXAMPLE",
            Region = "auto",
            Endpoint = $"http://localhost:{server.Port}",
            AllowUnencrypted = true,
        };

        await PublishFollowAndConflict(spec, "secret", temp.File("station"), temp.File("desk"));

        Assert.All(server.Authorizations, a => Assert.StartsWith("AWS4-HMAC-SHA256 Credential=AKIDEXAMPLE/", a, StringComparison.Ordinal));
        Assert.All(server.Authorizations, a => Assert.Contains("/auto/s3/aws4_request", a, StringComparison.Ordinal));
    }

    [Fact]
    public async Task AWebAddressIsReadButNotPublishedTo()
    {
        using var temp = Fixture.Temp();
        using var server = new StandInServer(s3: false, "/site/");
        await PublishFollowAndConflict(new RemoteSpec { Location = $"dav://localhost:{server.Port}/site", AllowUnencrypted = true }, null, temp.File("first"), temp.File("desk"));

        var web = new RemoteSpec { Location = $"http://localhost:{server.Port}/site/", AllowUnencrypted = true };
        var station = new SiteFollower(temp.File("station"), web, s => SiteRemotes.Open(s, "token"));
        Assert.Equal(FollowOutcome.Installed, (await station.RefreshAsync(Ct)).Outcome);
        Assert.Equal("Bearer token", server.Authorizations[^1]);

        using SiteRemote target = SiteRemotes.Open(web, null);
        Assert.False(target.CanWrite);
        PublishResult refused = await SitePublisher.PublishAsync(target, temp.File("desk"), null, null, false, "desk", DateTimeOffset.UtcNow, Ct);
        Assert.Equal(PublishOutcome.Refused, refused.Outcome);
        Assert.Contains("can be read but not published to", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AServerThatCannotBeReachedSaysSo()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        using SiteRemote remote = SiteRemotes.Open(new RemoteSpec { Location = $"http://localhost:{port}/site/", AllowUnencrypted = true }, null);
        SiteRemoteException ex = await Assert.ThrowsAsync<SiteRemoteException>(() => remote.ReadAsync("current.json", Ct));
        Assert.Contains("could not be reached", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WebDavNeverAsksForAFolderThatIsThere()
    {
        // As Nextcloud: the folders above the site are the server's own, and refuse MKCOL.
        using var temp = Fixture.Temp();
        using var server = new StandInServer(s3: false, "/remote/", "/remote/files/");
        server.Locked.UnionWith(["/", "/remote/", "/remote/files/"]);
        var spec = new RemoteSpec { Location = $"dav://localhost:{server.Port}/remote/files/labels/site", AllowUnencrypted = true };

        await PublishFollowAndConflict(spec, null, temp.File("station"), temp.File("desk"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAnswerLargerThanAnySiteIsNotRead(bool unsized)
    {
        // Nothing a shared site holds is larger than a snapshot at its limit. Read whole, an
        // answer without end, from a server gone wrong or from someone on a line that is not
        // encrypted, filled the station's memory. One whose length is said is refused before
        // it is read, and one whose length is not is stopped at the limit.
        using var server = new StandInServer(s3: false, "/site/") { Unsized = unsized, TrickleBytes = 8 * 1024 };
        byte[] answer = RandomNumberGenerator.GetBytes(64 * 1024);
        server.Put("/site/current.json", answer);
        using var remote = (HttpRemote)SiteRemotes.Open(new RemoteSpec { Location = $"http://localhost:{server.Port}/site/", AllowUnencrypted = true }, null);

        remote.Most = 16 * 1024;
        SiteRemoteException ex = await Assert.ThrowsAsync<SiteRemoteException>(() => remote.ReadAsync("current.json", Ct));
        Assert.Contains("more than the 16384 bytes any shared setup can be", ex.Message, StringComparison.Ordinal);

        remote.Most = answer.Length;
        Assert.Equal(answer, (await remote.ReadAsync("current.json", Ct))!.Content);
        Assert.True(WebTransfer.DefaultMost > SiteSnapshot.MaxSize);
    }

    [Fact]
    public async Task ATransferIsGivenUpWhenItStopsNotWhenItIsSlow()
    {
        using var server = new StandInServer(s3: false, "/site/");
        byte[] snapshot = RandomNumberGenerator.GetBytes(64 * 1024);
        server.Put("/site/slow.zip", snapshot);
        using var remote = (HttpRemote)SiteRemotes.Open(new RemoteSpec { Location = $"http://localhost:{server.Port}/site/", AllowUnencrypted = true }, null);
        remote.Idle = TimeSpan.FromSeconds(1);

        // Eight pieces a quarter of a second apart: twice the idle time in all, never idle.
        server.TrickleBytes = 8 * 1024;
        server.TricklePause = TimeSpan.FromMilliseconds(250);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        RemoteObject? slow = await remote.ReadAsync("slow.zip", Ct);
        Assert.Equal(snapshot, slow!.Content);
        Assert.True(watch.Elapsed > remote.Idle, $"the transfer took {watch.Elapsed}, no longer than the idle time, so proves nothing");

        // A pause longer than the idle time: given up, and said so.
        server.TricklePause = TimeSpan.FromSeconds(5);
        SiteRemoteException ex = await Assert.ThrowsAsync<SiteRemoteException>(() => remote.ReadAsync("slow.zip", Ct));
        Assert.Contains("stopped answering", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task S3RefusingAFileThatIsNotThereSaysWhatToGrant()
    {
        using var server = new StandInServer(s3: true) { DenyMissing = true };
        var spec = new RemoteSpec { Location = "s3://labels/gumption", User = "AKIDEXAMPLE", Region = "auto", Endpoint = $"http://localhost:{server.Port}", AllowUnencrypted = true };
        using SiteRemote remote = SiteRemotes.Open(spec, "secret");

        SiteRemoteException ex = await Assert.ThrowsAsync<SiteRemoteException>(() => remote.ReadAsync(SitePointer.FileName, Ct));
        Assert.Contains("s3:ListBucket", ex.Message, StringComparison.Ordinal);
        Assert.Contains("AccessDenied", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task S3RefusingThisComputersClockSaysSoAndByHowMuch()
    {
        using var server = new StandInServer(s3: true);
        server.Put("/labels/gumption/" + SitePointer.FileName, "{}"u8.ToArray());
        var spec = new RemoteSpec { Location = "s3://labels/gumption", User = "AKIDEXAMPLE", Region = "auto", Endpoint = $"http://localhost:{server.Port}", AllowUnencrypted = true };
        using var remote = (S3Remote)SiteRemotes.Open(spec, "secret");

        // A computer whose clock runs 41 minutes slow, which nothing else on it notices.
        remote.Clock = new TestClock(DateTimeOffset.UtcNow - TimeSpan.FromMinutes(41));
        SiteRemoteException ex = await Assert.ThrowsAsync<SiteRemoteException>(() => remote.ReadAsync(SitePointer.FileName, Ct));
        Assert.Contains("refused this computer because its clock is 41 minutes behind the server's (RequestTimeTooSkewed: The difference between the request time and the server's time is too large)", ex.Message, StringComparison.Ordinal);
        Assert.Contains("set this computer's date, time and time zone right", ex.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("check the access key", ex.Message, StringComparison.Ordinal);

        // Its clock set right, the same keys read.
        remote.Clock = TimeProvider.System;
        Assert.NotNull(await remote.ReadAsync(SitePointer.FileName, Ct));
    }
}

/// <summary>
/// The same publish, follow and conflict against real servers, when there are some to
/// test against: set <c>GUMPTION_TEST_REMOTES</c> to a JSON file listing them, each a
/// <see cref="RemoteSpec"/> with its password in the clear as <c>password</c>:
/// <code>
/// [ { "location": "sftp://127.0.0.1:2222/site", "user": "test", "password": "...", "trustedKey": "SHA256:..." },
///   { "location": "s3://bucket/site", "user": "ACCESS-KEY", "password": "...", "endpoint": "http://127.0.0.1:9000", "allowUnencrypted": true } ]
/// </code>
/// A location with a <c>trustedKey</c> is also tried without it, and must be refused
/// with that key named. Skipped with no file, so the suite needs no network. Each
/// location's folder should be one kept for testing: the test publishes to it, and makes
/// it if it is not there.
/// </summary>
public sealed class RealServerTests
{
    private sealed record Server(string Location, string? User, string? Password, string? KeyFile, string? TrustedKey, string? Region, string? Endpoint, bool AllowUnencrypted);

    [Fact]
    public async Task EveryServerListedWorks()
    {
        string? list = Environment.GetEnvironmentVariable("GUMPTION_TEST_REMOTES");
        if (string.IsNullOrEmpty(list))
        {
            Assert.Skip("GUMPTION_TEST_REMOTES is not set: no real servers to test against");
        }

        Server[] servers = JsonSerializer.Deserialize<Server[]>(File.ReadAllText(list), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
        var failures = new List<string>();
        foreach (Server s in servers)
        {
            using var temp = Fixture.Temp();
            var spec = new RemoteSpec
            {
                Location = s.Location,
                User = s.User,
                KeyFile = s.KeyFile,
                TrustedKey = s.TrustedKey,
                Region = s.Region,
                Endpoint = s.Endpoint,
                AllowUnencrypted = s.AllowUnencrypted,
            };

            try
            {
                if (s.TrustedKey is { Length: > 0 } trusted)
                {
                    // Not trusted, the server is refused, and the key it showed is the one listed.
                    using SiteRemote untrusted = SiteRemotes.Open(new RemoteSpec { Location = s.Location, User = s.User, KeyFile = s.KeyFile }, s.Password);
                    var refused = await Assert.ThrowsAsync<UntrustedKeyException>(() => untrusted.ReadAsync(SitePointer.FileName, TestContext.Current.CancellationToken));
                    Assert.Equal(trusted, refused.Presented);
                }

                await RemoteTests.PublishFollowAndConflict(spec, s.Password, temp.File("station"), temp.File("desk"));
                TestContext.Current.SendDiagnosticMessage($"{s.Location}: publish, follow and conflict all worked");

                if (s.Location.StartsWith("s3://", StringComparison.OrdinalIgnoreCase))
                {
                    // A computer whose clock runs 41 minutes slow is told so, by the service's
                    // own clock, not sent to check its keys.
                    using var slow = (S3Remote)SiteRemotes.Open(spec, s.Password);
                    slow.Clock = new TestClock(DateTimeOffset.UtcNow - TimeSpan.FromMinutes(41));
                    var skewed = await Assert.ThrowsAsync<SiteRemoteException>(() => slow.ReadAsync(SitePointer.FileName, TestContext.Current.CancellationToken));
                    Assert.Matches(@"its clock is 4[012] minutes behind the server's \(RequestTimeTooSkewed", skewed.Message);
                    Assert.DoesNotContain("&#", skewed.Message, StringComparison.Ordinal);
                    TestContext.Current.SendDiagnosticMessage($"{s.Location}: {skewed.Message}");
                }
            }
            catch (Exception ex)
            {
                failures.Add($"{s.Location}: {ex.Message}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
