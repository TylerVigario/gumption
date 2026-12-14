using Renci.SshNet;
using Renci.SshNet.Common;

namespace Gumption.Sharing;

/// <summary>
/// A shared site on an SFTP server: <c>sftp://host/path</c>, signed in with a password or
/// a private key file. The server's host key must be one this machine was told to trust;
/// until it is, the connection is refused and the key it presented is shown, to be checked
/// and trusted on the Shared setup screen.
/// </summary>
/// <remarks>
/// The pointer is replaced under a lock file created only if absent, which SFTP asks the
/// server to do in one step, so two machines publishing at once cannot both succeed. A lock
/// left by a machine that lost the connection is broken after five minutes.
/// </remarks>
internal sealed class SftpRemote : SiteRemote
{
    private static readonly TimeSpan StaleLock = TimeSpan.FromMinutes(5);

    private readonly SftpClient _client;
    private readonly string _display;
    private readonly string _root;
    private string? _presented;

    public SftpRemote(RemoteLocation where, RemoteSpec spec, string? secret)
    {
        _display = where.Display;
        Uri uri = where.Uri!;
        string user = spec.User is { Length: > 0 } u ? u : throw new SiteRemoteException($"{_display}: SFTP needs a user name");
        string path = Uri.UnescapeDataString(uri.AbsolutePath);

        // sftp://host/~/folder is relative to the user's home folder, as sftp://host/ is.
        _root = path is "" or "/" ? "." : path.StartsWith("/~/", StringComparison.Ordinal) ? path[3..].TrimEnd('/') : path.TrimEnd('/');

        AuthenticationMethod auth;
        try
        {
            auth = spec.KeyFile is { Length: > 0 } keyFile
                ? new PrivateKeyAuthenticationMethod(user, secret is null ? new PrivateKeyFile(keyFile) : new PrivateKeyFile(keyFile, secret))
                : new PasswordAuthenticationMethod(user, secret ?? throw new SiteRemoteException($"{_display}: SFTP needs a password or a key file"));
        }
        catch (Exception ex) when (ex is IOException or SshException or UnauthorizedAccessException)
        {
            throw new SiteRemoteException($"the key file {spec.KeyFile} cannot be used: {ex.Message}", ex);
        }

        var info = new ConnectionInfo(uri.Host, uri.Port > 0 ? uri.Port : 22, user, auth) { Timeout = TimeSpan.FromSeconds(20) };
        _client = new SftpClient(info) { OperationTimeout = TimeSpan.FromSeconds(60) };
        _client.HostKeyReceived += (_, e) =>
        {
            string presented = TrustedKeys.Fingerprint(e.HostKey);
            e.CanTrust = TrustedKeys.Matches(spec.TrustedKey, presented);
            _presented = e.CanTrust ? null : presented;
        };
    }

    public override string Display => _display;

    public override bool CanWrite => true;

    public override bool AtomicReplace => true;

    public override Task<RemoteObject?> ReadAsync(string name, CancellationToken ct) => Run<RemoteObject?>(() =>
    {
        string path = PathOf(name);
        if (_client.Exists(path))
        {
            return new RemoteObject(_client.ReadAllBytes(path), null);
        }

        return _client.Exists(_root) ? null : throw new SiteRemoteException($"{_display}: the folder {_root} is not on the server");
    });

    public override Task WriteAsync(string name, byte[] content, CancellationToken ct) => Run(() =>
    {
        WriteReplacing(PathOf(name), content);
        return true;
    });

    public override Task<bool> ReplaceAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct) => Run(() =>
    {
        string path = PathOf(name);
        string lockPath = path + ".lock";
        TakeLock(lockPath);
        try
        {
            byte[]? current = _client.Exists(path) ? _client.ReadAllBytes(path) : null;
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
        // Each folder on the way down, from the top: SFTP makes one at a time.
        string path = _root.StartsWith('/') ? string.Empty : ".";
        foreach (string part in _root.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            path = path.Length == 0 ? "/" + part : $"{path}/{part}";
            if (part != "." && !_client.Exists(path))
            {
                _client.CreateDirectory(path);
            }
        }

        return true;
    });

    public override void Dispose()
    {
        _client.Dispose();
        base.Dispose();
    }

    private string PathOf(string name) => $"{_root}/{name}";

    private void WriteReplacing(string path, byte[] content)
    {
        string folder = path[..path.LastIndexOf('/')];
        if (!_client.Exists(folder))
        {
            _client.CreateDirectory(folder);
        }

        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        _client.WriteAllBytes(temp, content);
        try
        {
            // OpenSSH's rename, which replaces in one step.
            _client.RenameFile(temp, path, isPosix: true);
        }
        catch (Exception ex) when (ex is SshException or NotSupportedException)
        {
            // A server without it: plain SFTP renames only onto nothing.
            if (_client.Exists(path))
            {
                _client.DeleteFile(path);
            }

            _client.RenameFile(temp, path);
        }
    }

    private void TakeLock(string lockPath)
    {
        SshException? last = null;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            try
            {
                using var held = _client.Open(lockPath, FileMode.CreateNew, FileAccess.Write);
                return;
            }
            catch (SshException ex)
            {
                // Held by another publisher, or let go between the attempt and now.
                last = ex;
                if (_client.Exists(lockPath) && DateTime.UtcNow - _client.GetLastWriteTimeUtc(lockPath) > StaleLock)
                {
                    _client.DeleteFile(lockPath);
                    continue;
                }

                Thread.Sleep(Random.Shared.Next(50, 250));
            }
        }

        throw _client.Exists(lockPath)
            ? new SiteRemoteException($"another computer is publishing to {_display} now; try again in a moment")
            : new SiteRemoteException($"{_display} cannot be written to: {last?.Message}", last);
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
        catch (SshConnectionException) when (_presented is { } presented)
        {
            throw new UntrustedKeyException(_display, presented);
        }
        catch (SshAuthenticationException ex)
        {
            throw new SiteRemoteException($"{_display} refused the user name, password or key: {ex.Message}", ex);
        }
        catch (Exception ex) when (ex is SshException or System.Net.Sockets.SocketException or TimeoutException or ProxyException)
        {
            throw new SiteRemoteException($"{_display}: {ex.Message}", ex);
        }
    });
}
