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
        _http = WebTransfer.Client(handler);
    }

    public override string Display => _display;

    public override bool CanWrite => true;

    public override bool AtomicReplace => true;

    /// <summary>How long a transfer may go without moving before it is given up; shorter in the tests.</summary>
    internal TimeSpan Idle { get; set; } = WebTransfer.DefaultIdle;

    /// <summary>The most an answer may hold before it is given up; smaller in the tests.</summary>
    internal long Most { get; set; } = WebTransfer.DefaultMost;

    /// <summary>The clock each request is signed with: this computer's, or one a test sets.</summary>
    internal TimeProvider Clock { get; set; } = TimeProvider.System;

    public override async Task<RemoteObject?> ReadAsync(string name, CancellationToken ct)
    {
        WebAnswer answer = await SendAsync(HttpMethod.Get, name, null, [], ct).ConfigureAwait(false);
        if (answer.Status == HttpStatusCode.NotFound)
        {
            return null;
        }

        EnsureOk(answer, name, reading: true);
        return new RemoteObject(answer.Body, answer.ETag);
    }

    public override async Task WriteAsync(string name, byte[] content, CancellationToken ct)
    {
        WebAnswer answer = await SendAsync(HttpMethod.Put, name, content, [], ct).ConfigureAwait(false);
        EnsureOk(answer, name, reading: false);
    }

    public override async Task<bool> ReplaceAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct)
    {
        KeyValuePair<string, string> condition = expected?.Tag is { } tag
            ? new("if-match", tag)
            : expected is null
                ? new("if-none-match", "*")
                : throw new SiteRemoteException($"{_display} gave no ETag for {name}, so it cannot be replaced safely");
        WebAnswer answer = await SendAsync(HttpMethod.Put, name, content, [condition], ct).ConfigureAwait(false);
        if (answer.Status is HttpStatusCode.PreconditionFailed or HttpStatusCode.Conflict)
        {
            return false;
        }

        EnsureOk(answer, name, reading: false);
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

    private Task<WebAnswer> SendAsync(HttpMethod method, string name, byte[]? body, IReadOnlyList<KeyValuePair<string, string>> extra, CancellationToken ct)
    {
        Uri uri = UriOf(name);
        DateTimeOffset now = Clock.GetUtcNow();
        string amzDate = S3Signer.AmzDate(now);
        string payloadHash = S3Signer.Hex(SHA256.HashData(body ?? []));
        var headers = new List<KeyValuePair<string, string>>
        {
            new("host", uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}"),
            new("x-amz-content-sha256", payloadHash),
            new("x-amz-date", amzDate),
        };
        headers.AddRange(extra);

        var request = new HttpRequestMessage(method, uri);
        foreach (KeyValuePair<string, string> h in headers.Where(h => h.Key != "host"))
        {
            request.Headers.TryAddWithoutValidation(h.Key, h.Value);
        }

        request.Headers.TryAddWithoutValidation("Authorization",
            S3Signer.Authorization(method.Method, uri.AbsolutePath, string.Empty, headers, payloadHash, _accessKey, _secretKey, _region, "s3", now));
        return WebTransfer.SendAsync(_http, request, body, null, Idle, Most, _display, () => _presented, ct);
    }

    private void EnsureOk(WebAnswer answer, string name, bool reading)
    {
        if (answer.Ok)
        {
            return;
        }

        // S3 says what went wrong in an XML body: <Error><Code>...</Code><Message>...</Message>,
        // escaped as XML is: MinIO and its forks write "server&#39;s".
        string body = Encoding.UTF8.GetString(answer.Body);
        string? code = ErrorCode().Match(body) is { Success: true } m ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;
        string? message = ErrorMessage().Match(body) is { Success: true } mm ? WebUtility.HtmlDecode(mm.Groups[1].Value).TrimEnd().TrimEnd('.') : null;
        string why = code is null ? $"{(int)answer.Status} {answer.Reason}" : $"{code}{(message is null ? string.Empty : ": " + message)}";
        if (code == "RequestTimeTooSkewed")
        {
            throw new SiteRemoteException(ClockIsWrong(answer.Date, why));
        }

        if (answer.Status != HttpStatusCode.Forbidden)
        {
            throw new SiteRemoteException($"{_display}/{name}: {why}");
        }

        // Amazon S3 answers AccessDenied, not NoSuchKey, for a file that is not there when
        // the keys may not list the bucket: as for current.json before the first publish.
        // From here the two cannot be told apart, so the message names both.
        throw new SiteRemoteException(reading && code == "AccessDenied"
            ? $"{_display} refused to read {name} ({why}). Either these keys may not read the bucket, or {name} is not there yet and they may not list the bucket, which S3 answers the same way: give them s3:ListBucket on the bucket as well as s3:GetObject (and s3:PutObject to publish), and check the keys and the region"
            : $"{_display} refused this computer ({why}): check the access key, the secret key and the region");
    }

    /// <summary>
    /// What to say when the service refused a request for its time. A request is signed with
    /// the time it was sent, and S3 refuses one more than 15 minutes from its own clock, so
    /// that a request overheard cannot be sent again later. The keys are not at fault, and
    /// the message says so, with how far off this computer's clock is when the service's
    /// answer said its own time.
    /// </summary>
    private string ClockIsWrong(DateTimeOffset? server, string why)
    {
        string off = "more than 15 minutes from";
        if (server is { } at)
        {
            TimeSpan by = Clock.GetUtcNow() - at;
            off = $"{Span(by.Duration())} {(by < TimeSpan.Zero ? "behind" : "ahead of")}";
        }

        return $"{_display} refused this computer because its clock is {off} the server's ({why}). " +
            "S3 refuses a request whose time is more than 15 minutes out. The keys are not at fault: set this computer's date, time and time zone right " +
            "(Windows: Settings, Time & language, Date & time, Sync now), then check again";
    }

    private static string Span(TimeSpan by) => by.TotalMinutes switch
    {
        < 120 => Plural((int)Math.Round(by.TotalMinutes), "minute"),
        < 48 * 60 => Plural((int)Math.Round(by.TotalHours), "hour"),
        _ => Plural((int)Math.Round(by.TotalDays), "day"),
    };

    private static string Plural(int n, string unit) => string.Create(CultureInfo.InvariantCulture, $"{n} {unit}{(n == 1 ? string.Empty : "s")}");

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
