using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Gumption.Sharing;

/// <summary>
/// A shared site in an S3 bucket: Amazon S3, or a service that speaks its protocol, such
/// as Cloudflare R2, Backblaze B2, Wasabi or MinIO. <c>s3://bucket/folder</c>, with the
/// access key id as the user name and the secret key as the password.
/// </summary>
/// <remarks>
/// <para>
/// Requests are signed with AWS Signature Version 4, written here rather than taken from
/// the AWS SDK, which is far larger than the four requests Gumption makes.
/// <see cref="S3Signer"/> is checked against the examples AWS publishes.
/// </para>
/// <para>
/// The pointer is replaced with a conditional write: <c>If-Match</c> on the ETag it had
/// when read, or <c>If-None-Match: *</c> for the first publish, which Amazon S3 has honoured
/// since 2024. A service that ignores the condition overwrites instead, and two machines
/// publishing at once could both succeed there.
/// </para>
/// </remarks>
internal sealed partial class S3Remote : SiteRemote
{
    private readonly HttpClient _http;
    private readonly string _display;
    private readonly string _bucket;
    private readonly string _prefix;
    private readonly string _region;
    private readonly Uri? _endpoint;
    private readonly string _accessKey;
    private readonly string _secretKey;
    private string? _presented;

    public S3Remote(RemoteLocation where, RemoteSpec spec, string? secret)
    {
        _display = where.Display;
        _bucket = where.Uri!.Host;
        _prefix = Uri.UnescapeDataString(where.Uri.AbsolutePath).Trim('/');
        _prefix = _prefix.Length > 0 ? _prefix + "/" : string.Empty;
        _region = spec.Region is { Length: > 0 } r ? r : "us-east-1";
        _accessKey = spec.User is { Length: > 0 } user ? user : throw new SiteRemoteException($"{_display}: an S3 location needs the access key id as its user name");
        _secretKey = secret ?? throw new SiteRemoteException($"{_display}: an S3 location needs the secret key as its password");
        if (spec.Endpoint is { Length: > 0 } endpoint)
        {
            if (!Uri.TryCreate(endpoint, UriKind.Absolute, out Uri? e) || e.Scheme is not ("https" or "http"))
            {
                throw new SiteRemoteException($"the S3 endpoint \"{endpoint}\" is not an https:// address");
            }

            if (e.Scheme == "http" && !spec.AllowUnencrypted)
            {
                throw new SiteRemoteException("the S3 endpoint is http://, which is not encrypted; use https://, or allow unencrypted connections for this location");
            }

            _endpoint = e;
        }

        var handler = new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) };
        handler.SslOptions.RemoteCertificateValidationCallback = (_, certificate, _, errors) =>
            TrustedKeys.AcceptCertificate(certificate, errors, spec.TrustedKey, ref _presented);
        _http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
    }

    public override string Display => _display;

    public override bool CanWrite => true;

    public override bool AtomicReplace => true;

    public override async Task<RemoteObject?> ReadAsync(string name, CancellationToken ct)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Get, name, null, [], ct).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        await EnsureOkAsync(response, name, ct).ConfigureAwait(false);
        byte[] content = await response.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        return new RemoteObject(content, response.Headers.ETag?.ToString());
    }

    public override async Task WriteAsync(string name, byte[] content, CancellationToken ct)
    {
        using HttpResponseMessage response = await SendAsync(HttpMethod.Put, name, content, [], ct).ConfigureAwait(false);
        await EnsureOkAsync(response, name, ct).ConfigureAwait(false);
    }

    public override async Task<bool> ReplaceAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct)
    {
        KeyValuePair<string, string> condition = expected?.Tag is { } tag
            ? new("if-match", tag)
            : expected is null
                ? new("if-none-match", "*")
                : throw new SiteRemoteException($"{_display} gave no ETag for {name}, so it cannot be replaced safely");
        using HttpResponseMessage response = await SendAsync(HttpMethod.Put, name, content, [condition], ct).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict)
        {
            return false;
        }

        await EnsureOkAsync(response, name, ct).ConfigureAwait(false);
        return true;
    }

    public override void Dispose()
    {
        _http.Dispose();
        base.Dispose();
    }

    private Uri UriOf(string name)
    {
        string key = S3Signer.EncodePath(_prefix + name);
        if (_endpoint is null)
        {
            // Amazon's own: the bucket in the host name.
            return new Uri($"https://{_bucket}.s3.{_region}.amazonaws.com/{key}");
        }

        // Anyone else's: the bucket in the path, which every S3-compatible service accepts.
        string basePath = _endpoint.AbsolutePath.TrimEnd('/');
        return new Uri($"{_endpoint.Scheme}://{_endpoint.Authority}{basePath}/{Uri.EscapeDataString(_bucket)}/{key}");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string name, byte[]? body, IReadOnlyList<KeyValuePair<string, string>> extra, CancellationToken ct)
    {
        Uri uri = UriOf(name);
        DateTimeOffset now = DateTimeOffset.UtcNow;
        string amzDate = S3Signer.AmzDate(now);
        string payloadHash = S3Signer.Hex(SHA256.HashData(body ?? []));
        var headers = new List<KeyValuePair<string, string>>
        {
            new("host", uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}"),
            new("x-amz-content-sha256", payloadHash),
            new("x-amz-date", amzDate),
        };
        headers.AddRange(extra);

        using var request = new HttpRequestMessage(method, uri);
        foreach (KeyValuePair<string, string> h in headers.Where(h => h.Key != "host"))
        {
            request.Headers.TryAddWithoutValidation(h.Key, h.Value);
        }

        request.Headers.TryAddWithoutValidation("Authorization",
            S3Signer.Authorization(method.Method, uri.AbsolutePath, string.Empty, headers, payloadHash, _accessKey, _secretKey, _region, "s3", now));
        if (body is not null)
        {
            request.Content = new ByteArrayContent(body);
        }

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
    }

    private async Task EnsureOkAsync(HttpResponseMessage response, string name, CancellationToken ct)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        // S3 says what went wrong in an XML body: <Error><Code>...</Code><Message>...</Message>.
        string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        string? code = ErrorCode().Match(body) is { Success: true } m ? m.Groups[1].Value : null;
        string? message = ErrorMessage().Match(body) is { Success: true } mm ? mm.Groups[1].Value : null;
        string why = code is null ? $"{(int)response.StatusCode} {response.ReasonPhrase}" : $"{code}{(message is null ? string.Empty : ": " + message)}";
        throw new SiteRemoteException(response.StatusCode == HttpStatusCode.Forbidden
            ? $"{_display} refused this computer ({why}): check the access key, the secret key and the region"
            : $"{_display}/{name}: {why}");
    }

    [GeneratedRegex("<Code>([^<]*)</Code>")]
    private static partial Regex ErrorCode();

    [GeneratedRegex("<Message>([^<]*)</Message>")]
    private static partial Regex ErrorMessage();
}

/// <summary>AWS Signature Version 4, as S3 and the services like it require.</summary>
public static class S3Signer
{
    public static string AmzDate(DateTimeOffset when) =>
        when.UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);

    /// <summary>The Authorization header for a request.</summary>
    /// <param name="method">GET, PUT and so on.</param>
    /// <param name="canonicalUri">The path as sent, already URI-encoded.</param>
    /// <param name="canonicalQuery">The query in canonical form, or empty.</param>
    /// <param name="headers">Every header to sign, host and x-amz-date among them.</param>
    /// <param name="payloadHash">The SHA-256 of the body, in lower-case hex.</param>
    /// <param name="accessKey">The access key id.</param>
    /// <param name="secretKey">The secret key.</param>
    /// <param name="region">The region, such as us-east-1.</param>
    /// <param name="service">s3, for S3.</param>
    /// <param name="when">The time in x-amz-date.</param>
    public static string Authorization(
        string method,
        string canonicalUri,
        string canonicalQuery,
        IEnumerable<KeyValuePair<string, string>> headers,
        string payloadHash,
        string accessKey,
        string secretKey,
        string region,
        string service,
        DateTimeOffset when)
    {
        string amzDate = AmzDate(when);
        string date = amzDate[..8];
        var sorted = headers
            .Select(h => (Name: h.Key.ToLowerInvariant(), Value: string.Join(' ', h.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))))
            .OrderBy(h => h.Name, StringComparer.Ordinal)
            .ToList();
        string canonicalHeaders = string.Concat(sorted.Select(h => $"{h.Name}:{h.Value}\n"));
        string signedHeaders = string.Join(';', sorted.Select(h => h.Name));
        string canonicalRequest = $"{method}\n{canonicalUri}\n{canonicalQuery}\n{canonicalHeaders}\n{signedHeaders}\n{payloadHash}";
        string scope = $"{date}/{region}/{service}/aws4_request";
        string stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{scope}\n{Hex(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)))}";

        byte[] key = Hmac(Encoding.UTF8.GetBytes("AWS4" + secretKey), date);
        key = Hmac(key, region);
        key = Hmac(key, service);
        key = Hmac(key, "aws4_request");
        string signature = Hex(Hmac(key, stringToSign));
        return $"AWS4-HMAC-SHA256 Credential={accessKey}/{scope}, SignedHeaders={signedHeaders}, Signature={signature}";
    }

    /// <summary>A key's path, each part URI-encoded as S3 expects, the slashes kept.</summary>
    public static string EncodePath(string key) => string.Join('/', key.Split('/').Select(Uri.EscapeDataString));

    public static string Hex(byte[] bytes) => Convert.ToHexStringLower(bytes);

    private static byte[] Hmac(byte[] key, string data) => HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(data));
}
