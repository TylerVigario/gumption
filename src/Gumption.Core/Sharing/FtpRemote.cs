using System.Security.Authentication;
using FluentFTP;
using FluentFTP.Exceptions;

namespace Gumption.Sharing;

/// <summary>
/// A shared site on an FTP server. <c>ftp://</c> asks the server to encrypt (explicit TLS)
/// and is refused by one that will not, unless this location allows unencrypted
/// connections; <c>ftps://</c> is encrypted from the start (implicit TLS, port 990).
/// </summary>
/// <remarks>
/// <para>
/// Unencrypted FTP sends the password as it is typed, readable by anything on the network
/// between the station and the server, which is why it is not allowed by default.
/// </para>
/// <para>
/// FTP cannot create a file only if it is absent, so the pointer is replaced under a lock
/// file that is checked and then written: two steps, not one. Two machines publishing in
/// the same moment could both succeed, and the later replace the earlier. A lock is broken
/// as left behind only if the server says how old it is (MDTM).
/// </para>
/// </remarks>
internal sealed class FtpRemote : SiteRemote
{
    private readonly FtpClient _client;
    private readonly string _display;
    private readonly string _root;
    private readonly bool _plainAllowed;
    private string? _presented;

    public FtpRemote(RemoteLocation where, RemoteSpec spec, string? secret)
    {
        _display = where.Display;
        Uri uri = where.Uri!;
        bool implicitTls = uri.Scheme.Equals("ftps", StringComparison.OrdinalIgnoreCase);
        _plainAllowed = spec.AllowUnencrypted && !implicitTls;
        string path = Uri.UnescapeDataString(uri.AbsolutePath).TrimEnd('/');
        _root = path.Length == 0 ? "/" : path;
        int port = uri.Port > 0 ? uri.Port : implicitTls ? 990 : 21;

        _client = new FtpClient(uri.Host, spec.User is { Length: > 0 } u ? u : "anonymous", secret ?? string.Empty, port);
        _client.Config.EncryptionMode = implicitTls ? FtpEncryptionMode.Implicit : _plainAllowed ? FtpEncryptionMode.Auto : FtpEncryptionMode.Explicit;
        _client.Config.DataConnectionEncryption = true;
        _client.Config.ConnectTimeout = 20_000;
        _client.Config.ReadTimeout = 60_000;
        _client.Config.DataConnectionConnectTimeout = 20_000;
        _client.Config.DataConnectionReadTimeout = 60_000;
        _client.ValidateCertificate += (_, e) =>
            e.Accept = TrustedKeys.AcceptCertificate(e.Certificate, e.PolicyErrors, spec.TrustedKey, ref _presented);
    }

    public override string Display => _display;

    public override bool CanWrite => true;

    public override bool AtomicReplace => false;

    public override Task<RemoteObject?> ReadAsync(string name, CancellationToken ct) => Run<RemoteObject?>(() =>
    {
        string path = PathOf(name);
        if (!_client.FileExists(path))
        {
            return _client.DirectoryExists(_root) ? null : throw new SiteRemoteException($"{_display}: the folder {_root} is not on the server");
        }

        return _client.DownloadBytes(out byte[] content, path)
            ? new RemoteObject(content, null)
            : throw new SiteRemoteException($"{_display}: {name} could not be downloaded");
    });

    public override Task WriteAsync(string name, byte[] content, CancellationToken ct) => Run(() =>
    {
        WriteReplacing(PathOf(name), content);
        return true;
    });

    public override Task<bool> ReplaceAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct) => Run(() =>
    {
        string path = PathOf(name);
        string lockPath = SiteLock.Take(new LockFile(_client, path + ".lock"), _display);
        try
        {
            byte[]? current = _client.FileExists(path) && _client.DownloadBytes(out byte[] bytes, path) ? bytes : null;
            if (!Same(current, expected))
            {
                return false;
            }

            WriteReplacing(path, content);
            return true;
        }
        finally
        {
            _client.DeleteFile(lockPath);
        }
    });

    public override Task PrepareAsync(CancellationToken ct) => Run(() =>
    {
        if (!_client.DirectoryExists(_root) && !_client.CreateDirectory(_root, force: true))
        {
            throw new SiteRemoteException($"{_display}: the folder {_root} could not be made on the server");
        }

        return true;
    });

    public override void Dispose()
    {
        _client.Dispose();
        base.Dispose();
    }

    private string PathOf(string name) => _root == "/" ? "/" + name : $"{_root}/{name}";

    private void WriteReplacing(string path, byte[] content)
    {
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        if (_client.UploadBytes(content, temp, FtpRemoteExists.Overwrite, createRemoteDir: true) != FtpStatus.Success)
        {
            throw new SiteRemoteException($"{_display}: {path} could not be uploaded");
        }

        if (!_client.MoveFile(temp, path, FtpRemoteExists.Overwrite))
        {
            throw new SiteRemoteException($"{_display}: {path} could not be put in place");
        }
    }

    /// <summary>
    /// The lock: checked for, then written, since FTP has no way to create a file only if it
    /// is absent. Held as its path, and deleted by it when the publish is done. What FluentFTP
    /// does here was read in FluentFTP 55.1.0.
    /// </summary>
    private sealed class LockFile(FtpClient client, string path) : ILockFile<string>
    {
        public string Name => path[(path.LastIndexOf('/') + 1)..];

        public string? TryCreate(out Exception? refused)
        {
            refused = null;
            if (client.FileExists(path))
            {
                return null;
            }

            if (client.UploadBytes(System.Text.Encoding.UTF8.GetBytes(Environment.MachineName), path, FtpRemoteExists.Overwrite, createRemoteDir: true) != FtpStatus.Success)
            {
                refused = new SiteRemoteException($"{path} could not be uploaded");
                return null;
            }

            return path;
        }

        // GetModifiedTime gives DateTime.MinValue for any reply but success: for a lock let go
        // a moment ago, and for every lock on a server without MDTM. Taken as a time, either
        // looked abandoned and was deleted. So MinValue is a lock gone, if FileExists agrees,
        // or one whose age the server does not say. Its time is the server's as MDTM gives it,
        // which RFC 3659 makes UTC; FluentFTP converts nothing unless told the server's zone,
        // and read as local time, it made a lock just taken an hour old east of UTC.
        public LockLook Look()
        {
            DateTime written = client.GetModifiedTime(path);
            if (written != DateTime.MinValue)
            {
                return new LockLook(true, DateTime.SpecifyKind(written, DateTimeKind.Utc));
            }

            return client.FileExists(path) ? new LockLook(true, null) : LockLook.Gone;
        }

        public bool TryDelete()
        {
            try
            {
                client.DeleteFile(path);
                return true;
            }
            catch (FtpCommandException)
            {
                // Gone already, broken by another publisher first, or refused.
                return false;
            }
        }
    }

    private Task<T> Run<T>(Func<T> work) => Task.Run(() =>
    {
        try
        {
            if (!_client.IsConnected)
            {
                _client.Connect();
            }

            return work();
        }
        catch (Exception) when (_presented is { } presented)
        {
            throw new UntrustedKeyException(_display, presented);
        }
        catch (FtpAuthenticationException ex)
        {
            throw new SiteRemoteException($"{_display} refused the user name or password: {ex.Message}", ex);
        }
        catch (FtpSecurityNotAvailableException ex)
        {
            throw new SiteRemoteException($"{_display} does not offer encryption, so the password would cross the network readable; ask for FTPS, or allow unencrypted connections for this location", ex);
        }
        catch (Exception ex) when (ex is FtpException or IOException or System.Net.Sockets.SocketException or TimeoutException or AuthenticationException)
        {
            throw ex as SiteRemoteException ?? new SiteRemoteException($"{_display}: {ex.Message}", ex);
        }
    });
}
