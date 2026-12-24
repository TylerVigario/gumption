using Renci.SshNet;
using Renci.SshNet.Common;

namespace Gumption.Sharing;

/// <summary>
/// A shared site on an SFTP server: <c>sftp://host/path</c>, signed in with a password or
/// a private key file. The server's host key must be one this machine was told to trust;
/// until it is, the connection is refused and the key it presented is shown, to be checked
/// and trusted on the Sharing screen.
/// </summary>
/// <remarks>
/// The pointer is replaced under a lock file created only if absent, which SFTP asks the
/// server to do in one step, so two machines publishing at once cannot both succeed. A lock
/// left by a machine that lost the connection is broken after five minutes.
/// </remarks>
internal sealed class SftpRemote : SiteRemote
{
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
        string lockPath = SiteLock.Take(new LockFile(_client, path + ".lock"), _display);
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

    /// <summary>
    /// The lock, created by the server only if it is absent: SSH.NET's <c>CreateNew</c>
    /// sends CREAT and EXCL together (0x28, read in SSH.NET 2026.0.1). Held as its path, and
    /// deleted by it when the publish is done.
    /// </summary>
    private sealed class LockFile(SftpClient client, string path) : ILockFile<string>
    {
        public string Name => path[(path.LastIndexOf('/') + 1)..];

        public string? TryCreate(out Exception? refused)
        {
            refused = null;
            try
            {
                using var created = client.Open(path, FileMode.CreateNew, FileAccess.Write);
                return path;
            }
            catch (SshException ex) when (ex is not SshConnectionException)
            {
                // Held by another publisher, or refused for another reason, which Look tells.
                refused = ex;
                return null;
            }
        }

        // One request, LSTAT: asked apart, Exists and then GetLastWriteTimeUtc, a lock let go
        // between the two threw from the second, and the publish failed.
        public LockLook Look()
        {
            try
            {
                return new LockLook(true, client.GetAttributes(path).LastWriteTimeUtc);
            }
            catch (SftpPathNotFoundException)
            {
                return LockLook.Gone;
            }
        }

        public bool TryDelete()
        {
            try
            {
                client.DeleteFile(path);
                return true;
            }
            catch (SftpPathNotFoundException)
            {
                // Broken by another publisher first.
                return false;
            }
            catch (SftpPermissionDeniedException)
            {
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
