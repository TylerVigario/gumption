using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;

namespace Gumption.Sharing;

/// <summary>
/// A shared site at a web address: read-only over <c>https://</c>, from any web server,
/// CDN or storage service that serves files; read and published over WebDAV
/// (<c>davs://</c>), as Nextcloud, IIS, Apache and many NAS boxes offer.
/// </summary>
/// <remarks>
/// <para>
/// With a user name, it signs in with HTTP Basic; with only a password, it sends it as a
/// bearer token. The pointer is asked for with <c>Cache-Control: no-cache</c>, which a CDN
/// may still ignore: a CDN in front of a shared site should cache <c>current.json</c>
/// briefly, and may cache snapshots for ever, since their names change with their content.
/// </para>
/// <para>
/// Over WebDAV the pointer is replaced with <c>If-Match</c> on the ETag the server gave
/// when it was read (<c>If-None-Match: *</c> for the first publish), so a server that keeps
/// ETags refuses a second publisher. One that gives none, or a weak one, which no server may
/// match, is checked and then written, two steps rather than one.
/// </para>
/// <para>
/// Many servers make an ETag from the file's time in whole seconds and its size, so two
/// pointers written in one second can share one. The pointer is therefore read again once
/// <see cref="Settle"/> has passed since it was first read: found unchanged, nothing written
/// from then on can have its ETag (D51).
/// </para>
/// </remarks>
internal sealed class HttpRemote : SiteRemote
{
    private readonly HttpClient _http;
    private readonly Uri _base;
    private readonly bool _dav;
    private readonly string _display;
    private string? _presented;
    private bool _twoSteps; // the last replace was checked and then written

    public HttpRemote(RemoteLocation where, RemoteSpec spec, string? secret, bool dav)
    {
        _base = where.Uri!;
        _dav = dav;
        _display = where.Display;
        var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
            TrustedKeys.AcceptCertificate(certificate, errors, spec.TrustedKey, ref _presented);
        _http = WebTransfer.Client(handler);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Gumption");
        if (secret is not null)
        {
            _http.DefaultRequestHeaders.Authorization = spec.User is { Length: > 0 } user
                ? new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes($"{user}:{secret}")))
                : new AuthenticationHeaderValue("Bearer", secret);
        }
    }

    public override string Display => _display;

    public override bool CanWrite => _dav;

    public override bool AtomicReplace => _dav && !_twoSteps;

    /// <summary>
    /// How long after the pointer was read its ETag is taken to be its alone. Two seconds: the
    /// coarsest time a file system in use keeps, FAT's, and twice what most ETags are made from.
    /// </summary>
    internal TimeSpan Settle { get; set; } = TimeSpan.FromSeconds(2);

    /// <summary>How long a transfer may go without moving before it is given up; shorter in the tests.</summary>
    internal TimeSpan Idle { get; set; } = WebTransfer.DefaultIdle;

    /// <summary>The most an answer may hold before it is given up; smaller in the tests.</summary>
    internal long Most { get; set; } = WebTransfer.DefaultMost;

    public override async Task<RemoteObject?> ReadAsync(string name, CancellationToken ct)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_base, name));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        WebAnswer answer = await SendAsync(request, null, null, ct).ConfigureAwait(false);
        if (answer.Status is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return null;
        }

        EnsureOk(answer, new Uri(_base, name));
        return new RemoteObject(answer.Body, answer.ETag);
    }

    public override async Task WriteAsync(string name, byte[] content, CancellationToken ct)
    {
        RequireDav();
        WebAnswer answer = await PutAsync(name, content, null, ct).ConfigureAwait(false);
        EnsureOk(answer, new Uri(_base, name));
    }

    public override async Task<bool> ReplaceAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct)
    {
        RequireDav();
        _twoSteps = false;
        if (expected is not null)
        {
            // Again until it is over: a timer may end a wait a millisecond or two early.
            for (TimeSpan left; (left = Settle - Stopwatch.GetElapsedTime(expected.ReadAt)) > TimeSpan.Zero;)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(Math.Ceiling(left.TotalMilliseconds)), ct).ConfigureAwait(false);
            }

            // Its tag may have been weak while it was new, as Apache's is for a second.
            RemoteObject? current = await ReadAsync(name, ct).ConfigureAwait(false);
            if (!Same(current?.Content, expected))
            {
                return false;
            }

            expected = current;
            _twoSteps = Strong(current!.Tag) is null;
        }

        WebAnswer answer = await PutAsync(name, content, expected, ct).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.PreconditionFailed)
        {
            return false;
        }

        EnsureOk(answer, new Uri(_base, name));
        return true;
    }

    public override async Task PrepareAsync(CancellationToken ct)
    {
        if (_dav)
        {
            await MakeFolderAsync(_base, ct).ConfigureAwait(false);
        }
    }

    public override void Dispose()
    {
        _http.Dispose();
        base.Dispose();
    }

    private async Task<WebAnswer> PutAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct)
    {
        string type = name.EndsWith(".json", StringComparison.Ordinal) ? "application/json" : "application/zip";
        WebAnswer answer = await SendAsync(Put(name, expected), content, type, ct).ConfigureAwait(false);
        if (answer.Status is HttpStatusCode.Conflict or HttpStatusCode.NotFound && name.Contains('/', StringComparison.Ordinal))
        {
            // The folder it goes in is not there yet.
            await MakeFolderAsync(new Uri(new Uri(_base, name), "."), ct).ConfigureAwait(false);
            answer = await SendAsync(Put(name, expected), content, type, ct).ConfigureAwait(false);
        }

        return answer;
    }

    private HttpRequestMessage Put(string name, RemoteObject? expected)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, new Uri(_base, name));
        if (expected is null)
        {
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        }
        else if (Strong(expected.Tag) is { } etag)
        {
            request.Headers.IfMatch.Add(etag);
        }

        return request;
    }

    /// <summary>The tag, if a write can be made conditional on it: a server may match no weak one to <c>If-Match</c> (RFC 9110, 13.1.1).</summary>
    private static EntityTagHeaderValue? Strong(string? tag) =>
        EntityTagHeaderValue.TryParse(tag, out EntityTagHeaderValue? etag) && !etag.IsWeak ? etag : null;

    /// <summary>
    /// MKCOL the folder, and those above it only when the server says one is missing (409),
    /// so a folder that is there is never asked for: a server may refuse MKCOL on folders of
    /// its own, such as a Nextcloud user's root or a site's. A 405 means it is there already.
    /// </summary>
    private async Task MakeFolderAsync(Uri folder, CancellationToken ct)
    {
        WebAnswer answer = await SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), folder), null, null, ct).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.Conflict && folder.AbsolutePath != "/")
        {
            await MakeFolderAsync(new Uri(folder, ".."), ct).ConfigureAwait(false);
            answer = await SendAsync(new HttpRequestMessage(new HttpMethod("MKCOL"), folder), null, null, ct).ConfigureAwait(false);
        }

        if (answer.Status != HttpStatusCode.MethodNotAllowed)
        {
            EnsureOk(answer, folder);
        }
    }

    private Task<WebAnswer> SendAsync(HttpRequestMessage request, byte[]? body, string? contentType, CancellationToken ct) =>
        WebTransfer.SendAsync(_http, request, body, contentType, Idle, Most, _display, () => _presented, ct);

    private void EnsureOk(WebAnswer answer, Uri where)
    {
        if (answer.Ok)
        {
            return;
        }

        int code = (int)answer.Status;
        throw new SiteRemoteException(answer.Status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            ? $"{_display} refused this computer ({code}): check the user name and password"
            : $"{where}: the server answered {code} {answer.Reason}");
    }

    private void RequireDav()
    {
        if (!_dav)
        {
            throw new SiteRemoteException($"{_display} can be read but not published to; set where to publish on the Sharing screen");
        }
    }
}
