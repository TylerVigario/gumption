using System.Diagnostics;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Gumption.Configuration;

namespace Gumption.Sharing;

/// <summary>What was read from a shared location: the bytes, and the server's tag for that version (an ETag), if it gives one.</summary>
public sealed record RemoteObject(byte[] Content, string? Tag)
{
    /// <summary>When it was read, by <see cref="Stopwatch"/>: a tag made from a time in whole seconds is sure only once that second is past.</summary>
    internal long ReadAt { get; } = Stopwatch.GetTimestamp();
}

/// <summary>
/// A shared location could not be used: it could not be reached, refused this machine,
/// or answered with something unusable. The message says which, for the person at the
/// station.
/// </summary>
public class SiteRemoteException(string message, Exception? inner = null) : IOException(message, inner);

/// <summary>A server presented a key or certificate this machine has not been told to trust.</summary>
public sealed class UntrustedKeyException(string location, string presented)
    : SiteRemoteException($"{location} presented the key {presented}, which this computer has not been told to trust. Check it with whoever runs the server, then trust it on the Sharing screen.")
{
    public string Presented => presented;
}

/// <summary>
/// One shared location, by whatever means it is reached: a folder, a web server, WebDAV,
/// S3, SFTP or FTP. Names are relative to the location and use <c>/</c>: <c>current.json</c>,
/// <c>snapshots/&lt;name&gt;.zip</c>.
/// </summary>
public abstract class SiteRemote : IDisposable
{
    /// <summary>The location as shown, with nothing secret in it.</summary>
    public abstract string Display { get; }

    /// <summary>Whether a site can be published here, as opposed to only read.</summary>
    public abstract bool CanWrite { get; }

    /// <summary>
    /// Whether <see cref="ReplaceAsync"/> checks and writes in one step at the server. Where
    /// it cannot (FTP), two machines publishing in the same moment could both succeed, and
    /// the later replace the earlier.
    /// </summary>
    public abstract bool AtomicReplace { get; }

    /// <summary>The object, or null when there is none by that name. Throws <see cref="SiteRemoteException"/> when the location cannot be read.</summary>
    public abstract Task<RemoteObject?> ReadAsync(string name, CancellationToken ct);

    /// <summary>Write the object, replacing any by that name.</summary>
    public abstract Task WriteAsync(string name, byte[] content, CancellationToken ct);

    /// <summary>
    /// Replace the object with <paramref name="content"/> if it is still what was read as
    /// <paramref name="expected"/> (null: if there is still none). False, changing nothing,
    /// if someone else has replaced it since.
    /// </summary>
    public abstract Task<bool> ReplaceAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct);

    /// <summary>
    /// Before a publish, make the site's folder if it is not there yet, below a share or
    /// server that answers. Reading never makes it, so a station following a mistyped
    /// location says the folder is missing rather than that nothing is published.
    /// </summary>
    public virtual Task PrepareAsync(CancellationToken ct) => Task.CompletedTask;

    public virtual void Dispose() => GC.SuppressFinalize(this);

    /// <summary>Whether what is there now is what was expected: the same bytes, or both absent.</summary>
    protected static bool Same(byte[]? current, RemoteObject? expected) =>
        expected is null ? current is null : current is not null && current.AsSpan().SequenceEqual(expected.Content);
}

/// <summary>Opens a <see cref="SiteRemote"/> for a <see cref="RemoteSpec"/>.</summary>
public static class SiteRemotes
{
    /// <summary>Open the location, with the password this machine's settings keep for it.</summary>
    public static SiteRemote Open(RemoteSpec spec)
    {
        string? secret;
        try
        {
            secret = SecretStore.Unprotect(spec.Secret, SecretUse.SharedSite);
        }
        catch (InvalidDataException ex)
        {
            throw new SiteRemoteException(ex.Message, ex);
        }

        return Open(spec, secret);
    }

    /// <summary>Open the location with a password given here, as when trying one before it is saved.</summary>
    public static SiteRemote Open(RemoteSpec spec, string? secret)
    {
        RemoteLocation where = RemoteLocation.Parse(spec);
        if (where.Problem is { } problem)
        {
            throw new SiteRemoteException(problem);
        }

        return where.Kind switch
        {
            RemoteKind.Folder => new FolderRemote(where.Folder!),
            RemoteKind.Https => new HttpRemote(where, spec, secret, dav: false),
            RemoteKind.WebDav => new HttpRemote(where, spec, secret, dav: true),
            RemoteKind.S3 => new S3Remote(where, spec, secret),
            RemoteKind.Sftp => new SftpRemote(where, spec, secret),
            RemoteKind.Ftp => new FtpRemote(where, spec, secret),
            _ => throw new SiteRemoteException($"\"{where.Display}\" is not {RemoteLocation.Forms}"),
        };
    }

    /// <summary>Failures that mean the location could not be used, as opposed to a fault in the program.</summary>
    public static bool IsUnreachable(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or HttpRequestException or TimeoutException or OperationCanceledException
            or InvalidDataException or System.Net.Sockets.SocketException;
}

/// <summary>Keys and certificates a machine trusts beyond what the system does, as <see cref="RemoteSpec.TrustedKey"/> holds them.</summary>
public static class TrustedKeys
{
    /// <summary><c>SHA256:</c> and the SHA-256 of the key or certificate in base 64, unpadded, as OpenSSH shows a host key.</summary>
    public static string Fingerprint(ReadOnlySpan<byte> key) =>
        "SHA256:" + Convert.ToBase64String(SHA256.HashData(key)).TrimEnd('=');

    public static bool Matches(string? trusted, string presented) =>
        trusted is { Length: > 0 } && string.Equals(trusted.Trim(), presented, StringComparison.Ordinal);

    /// <summary>
    /// Whether to accept a TLS certificate: one the system trusts, or the one this machine was
    /// told to. Sets <paramref name="presented"/> to a refused certificate's fingerprint.
    /// </summary>
    public static bool AcceptCertificate(X509Certificate? certificate, SslPolicyErrors errors, string? trusted, ref string? presented)
    {
        if (errors == SslPolicyErrors.None)
        {
            return true;
        }

        if (certificate is null)
        {
            return false;
        }

        string fingerprint = Fingerprint(certificate.GetRawCertData());
        if (Matches(trusted, fingerprint))
        {
            return true;
        }

        presented = fingerprint;
        return false;
    }
}
