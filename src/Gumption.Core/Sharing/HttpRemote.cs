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
/// ETags refuses a second publisher. One that gives none is checked and then written, two
/// steps rather than one.
/// </para>
/// </remarks>
internal sealed class HttpRemote : SiteRemote
{
    private readonly HttpClient _http;
    private readonly Uri _base;
    private readonly bool _dav;
    private readonly string _display;
    private string? _presented;

    public HttpRemote(RemoteLocation where, RemoteSpec spec, string? secret, bool dav)
    {
        _base = where.Uri!;
        _dav = dav;
        _display = where.Display;
        var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
            TrustedKeys.AcceptCertificate(certificate, errors, spec.TrustedKey, ref _presented);
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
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

    public override bool AtomicReplace => _dav;

    public override async Task<RemoteObject?> ReadAsync(string name, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(_base, name));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };
        using HttpResponseMessage response = await SendAsync(request, ct).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
        {
            return null;
        }

        EnsureOk(response, name);
        byte[] content = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        return new RemoteObject(content, response.Headers.ETag?.ToString());
    }

    public override async Task WriteAsync(string name, byte[] content, CancellationToken ct)
    {
        RequireDav();
        using HttpResponseMessage response = await PutAsync(name, content, null, ct).ConfigureAwait(false);
        EnsureOk(response, name);
    }

    public override async Task<bool> ReplaceAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct)
    {
        RequireDav();
        if (expected is { Tag: null })
        {
            // No ETag to make the write conditional on: check, then write.
            RemoteObject? current = await ReadAsync(name, ct).ConfigureAwait(false);
            if (!Same(current?.Content, expected))
            {
                return false;
            }
        }

        using HttpResponseMessage response = await PutAsync(name, content, expected, ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.PreconditionFailed)
        {
            return false;
        }

        EnsureOk(response, name);
        return true;
    }

    public override async Task PrepareAsync(CancellationToken ct)
    {
        if (!_dav)
        {
            return;
        }

        // WebDAV makes a folder only inside one that exists: each from the top down.
        string path = "/";
        foreach (string part in _base.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            path += part + "/";
            await MakeFolderAsync(new Uri(_base, path), path, ct).ConfigureAwait(false);
        }
    }

    public override void Dispose()
    {
        _http.Dispose();
        base.Dispose();
    }

    private async Task<HttpResponseMessage> PutAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct)
    {
        HttpResponseMessage response = await SendAsync(Put(name, content, expected), ct).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.NotFound && name.Contains('/', StringComparison.Ordinal))
        {
            // The folder it goes in is not there yet.
            response.Dispose();
            await MakeFoldersAsync(name, ct).ConfigureAwait(false);
            response = await SendAsync(Put(name, content, expected), ct).ConfigureAwait(false);
        }

        return response;
    }

    private HttpRequestMessage Put(string name, byte[] content, RemoteObject? expected)
    {
        var request = new HttpRequestMessage(HttpMethod.Put, new Uri(_base, name)) { Content = new ByteArrayContent(content) };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue(name.EndsWith(".json", StringComparison.Ordinal) ? "application/json" : "application/zip");
        if (expected is null)
        {
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Any);
        }
        else if (expected.Tag is { } tag && EntityTagHeaderValue.TryParse(tag, out EntityTagHeaderValue? etag))
        {
            request.Headers.IfMatch.Add(etag);
        }

        return request;
    }

    private async Task MakeFoldersAsync(string name, CancellationToken ct)
    {
        string[] parts = name.Split('/');
        string path = string.Empty;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            path += parts[i] + "/";
            await MakeFolderAsync(new Uri(_base, path), path, ct).ConfigureAwait(false);
        }
    }

    /// <summary>MKCOL; 405 means the folder is there already.</summary>
    private async Task MakeFolderAsync(Uri folder, string name, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(new HttpMethod("MKCOL"), folder);
        using HttpResponseMessage response = await SendAsync(request, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode && response.StatusCode != HttpStatusCode.MethodNotAllowed)
        {
            EnsureOk(response, name);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        try
        {
            return await _http.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (HttpRequestException) when (_presented is { } presented)
        {
            throw new UntrustedKeyException(_display, presented);
        }
        catch (HttpRequestException ex)
        {
            throw new SiteRemoteException($"{_display} could not be reached: {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new SiteRemoteException($"{_display} did not answer in time", ex);
        }
        finally
        {
            request.Dispose();
        }
    }

    private void EnsureOk(HttpResponseMessage response, string name)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        int code = (int)response.StatusCode;
        throw new SiteRemoteException(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
            ? $"{_display} refused this computer ({code}): check the user name and password"
            : $"{new Uri(_base, name)}: the server answered {code} {response.ReasonPhrase}");
    }

    private void RequireDav()
    {
        if (!_dav)
        {
            throw new SiteRemoteException($"{_display} can be read but not published to; set where to publish on the Shared site screen");
        }
    }
}
