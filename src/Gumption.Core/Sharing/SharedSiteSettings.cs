using System.Text.Json.Serialization;
using Gumption.Configuration;

namespace Gumption.Sharing;

/// <summary>
/// This machine following a shared site (D8): where it reads the site, and where it
/// publishes, if somewhere else. Kept in this machine's settings, because each machine
/// may reach the location by its own path and holds its own password.
/// </summary>
public sealed class SharedSiteSettings
{
    /// <summary>Where this machine reads the site.</summary>
    public RemoteSpec Read { get; set; } = new();

    /// <summary>
    /// Where this machine publishes, when that is not where it reads: a site read through a
    /// web address or a CDN is published to the folder, server or bucket behind it. Null to
    /// publish where it reads.
    /// </summary>
    public RemoteSpec? Publish { get; set; }

    [JsonIgnore]
    public RemoteSpec PublishTarget => Publish ?? Read;
}

/// <summary>A place a site is read from or published to, and how to sign in to it.</summary>
public sealed class RemoteSpec
{
    /// <summary>
    /// A folder (<c>C:\...</c>, <c>\\server\share\...</c>, a mapped drive, or a folder a sync
    /// client keeps), or an address: <c>https://</c> to read from a web server or CDN,
    /// <c>davs://</c> for WebDAV, <c>s3://bucket/prefix</c> for S3 and services like it,
    /// <c>sftp://</c>, or <c>ftp://</c> and <c>ftps://</c>. No password in it.
    /// </summary>
    public string Location { get; set; } = string.Empty;

    /// <summary>The user name, or for S3 the access key id. Null when the location needs none.</summary>
    public string? User { get; set; }

    /// <summary>
    /// The password, token or S3 secret key, protected by <see cref="SecretStore"/> so this
    /// file does not show it. Never the text itself.
    /// </summary>
    public string? Secret { get; set; }

    /// <summary>For SFTP: a private key file to sign in with, its passphrase in <see cref="Secret"/>.</summary>
    public string? KeyFile { get; set; }

    /// <summary>
    /// The server's key this machine trusts, as <c>SHA256:</c> and the key's hash in base 64:
    /// an SFTP server's host key, or the certificate of an FTPS or HTTPS server that the
    /// system does not trust, such as one that signed its own. An SFTP server is refused
    /// until its key is set here.
    /// </summary>
    public string? TrustedKey { get; set; }

    /// <summary>For S3: the region. Default <c>us-east-1</c>; <c>auto</c> for Cloudflare R2.</summary>
    public string? Region { get; set; }

    /// <summary>
    /// For S3: the service's address, for anything but Amazon's own, such as
    /// <c>https://&lt;account&gt;.r2.cloudflarestorage.com</c> or a MinIO server. Null for Amazon S3.
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>
    /// Allow <c>http://</c>, <c>dav://</c>, and FTP without encryption. Off by default: the
    /// password and the site would cross the network readable by anyone on it.
    /// </summary>
    public bool AllowUnencrypted { get; set; }
}

/// <summary>The kinds of place a site can be shared through.</summary>
public enum RemoteKind
{
    Folder,
    Https,
    WebDav,
    S3,
    Sftp,
    Ftp,
}

/// <summary>A <see cref="RemoteSpec.Location"/>, read: what kind of place it is, or why it cannot be used.</summary>
/// <param name="Kind">The kind of place.</param>
/// <param name="Display">The location as shown, with nothing secret in it.</param>
/// <param name="Folder">For a folder: its full path.</param>
/// <param name="Uri">For an address: the address to connect to (for WebDAV, its <c>https://</c> form).</param>
/// <param name="Problem">Why the location cannot be used, or null.</param>
public sealed record RemoteLocation(RemoteKind Kind, string Display, string? Folder, Uri? Uri, string? Problem)
{
    /// <summary>Whether a site can be published here, as opposed to only read.</summary>
    public bool CanWrite => Kind != RemoteKind.Https;

    public const string Forms =
        "a folder such as \\\\server\\share\\gumption, or an address beginning https://, davs://, s3://, sftp://, ftp:// or ftps://";

    public static RemoteLocation Parse(RemoteSpec spec)
    {
        string text = spec.Location.Trim();
        if (text.Length == 0)
        {
            return Fail(text, "no location is set");
        }

        bool drive = text.Length >= 3 && char.IsAsciiLetter(text[0]) && text[1] == ':' && text[2] is '\\' or '/';
        if (drive || text.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return new RemoteLocation(RemoteKind.Folder, text, Path.GetFullPath(text), null, null);
        }

        if (!Uri.TryCreate(text, UriKind.Absolute, out Uri? uri))
        {
            return Fail(text, $"\"{text}\" is not {Forms}");
        }

        if (uri.IsFile)
        {
            return new RemoteLocation(RemoteKind.Folder, uri.LocalPath, uri.LocalPath, null, null);
        }

        if (uri.UserInfo.Length > 0)
        {
            // Named without them: what is refused is still shown, kept in the station's
            // state and logged, and a password must not be.
            string named = uri.GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);
            return Fail(named, "put the user name and password in their own fields, not in the location");
        }

        string display = uri.GetLeftPart(UriPartial.Path);
        bool plain = spec.AllowUnencrypted;
        string unencrypted = $"{uri.Scheme}:// is not encrypted, so the password and the setup would cross the network readable; use the encrypted form, or allow unencrypted connections for this location";
        return uri.Scheme.ToLowerInvariant() switch
        {
            "https" => new RemoteLocation(RemoteKind.Https, display, null, WithSlash(uri), null),
            "http" when plain => new RemoteLocation(RemoteKind.Https, display, null, WithSlash(uri), null),
            "davs" => new RemoteLocation(RemoteKind.WebDav, display, null, WithSlash(Rescheme(uri, "https")), null),
            "dav" when plain => new RemoteLocation(RemoteKind.WebDav, display, null, WithSlash(Rescheme(uri, "http")), null),
            "s3" when uri.Host.Length == 0 => Fail(display, "an s3:// location names its bucket: s3://bucket/folder"),
            "s3" => new RemoteLocation(RemoteKind.S3, display, null, uri, null),
            "sftp" => new RemoteLocation(RemoteKind.Sftp, display, null, uri, null),
            "ftp" or "ftps" => new RemoteLocation(RemoteKind.Ftp, display, null, uri, null),
            "http" or "dav" => Fail(display, unencrypted),
            _ => Fail(display, $"\"{uri.Scheme}://\" is not a kind of location Gumption can use; use {Forms}"),
        };
    }

    private static RemoteLocation Fail(string display, string problem) => new(RemoteKind.Folder, display, null, null, problem);

    private static Uri WithSlash(Uri uri) =>
        uri.AbsolutePath.EndsWith('/') ? uri : new UriBuilder(uri) { Path = uri.AbsolutePath + "/" }.Uri;

    private static Uri Rescheme(Uri uri, string scheme)
    {
        var builder = new UriBuilder(uri) { Scheme = scheme };
        if (uri.IsDefaultPort || uri.Port < 0)
        {
            builder.Port = -1;
        }

        return builder.Uri;
    }
}
