namespace Gumption.Sharing;

/// <summary>
/// A shared site in a folder: on this computer, on a Windows share (<c>\\server\share</c>)
/// or a mapped drive, or kept by a sync client such as OneDrive, Dropbox or Syncthing.
/// Windows signs in to a share itself, so Gumption holds no password for one.
/// </summary>
/// <remarks>
/// The pointer is replaced under a lock file, created only if absent, which a Windows
/// share honours, so two machines publishing at once cannot both succeed. The lock is
/// deleted when its handle closes, so one left by a machine that lost power is the only
/// kind that lingers, and it is broken after five minutes. A sync client gives no such
/// guarantee between computers: two publishes made offline at once both reach the
/// folder, and the sync client, not Gumption, decides which is kept.
/// </remarks>
internal sealed class FolderRemote(string root) : SiteRemote
{
    private static readonly TimeSpan StaleLock = TimeSpan.FromMinutes(5);

    public override string Display => root;

    public override bool CanWrite => true;

    public override bool AtomicReplace => true;

    public override Task<RemoteObject?> ReadAsync(string name, CancellationToken ct) => Task.Run(() =>
    {
        EnsureRoot();
        try
        {
            return new RemoteObject(File.ReadAllBytes(PathOf(name)), null);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }, ct);

    public override Task WriteAsync(string name, byte[] content, CancellationToken ct) => Task.Run(() =>
    {
        EnsureRoot();
        WriteReplacing(PathOf(name), content);
    }, ct);

    public override Task<bool> ReplaceAsync(string name, byte[] content, RemoteObject? expected, CancellationToken ct) => Task.Run(() =>
    {
        EnsureRoot();
        string path = PathOf(name);
        using FileStream held = Lock(path + ".lock");
        byte[]? current = File.Exists(path) ? File.ReadAllBytes(path) : null;
        if (!Same(current, expected))
        {
            return false;
        }

        WriteReplacing(path, content);
        return true;
    }, ct);

    /// <summary>Make the folder when the drive or share it is on answers; never a share that does not.</summary>
    public override Task PrepareAsync(CancellationToken ct) => Task.Run(() =>
    {
        if (Directory.Exists(root))
        {
            return;
        }

        string? top = Path.GetPathRoot(root);
        if (string.IsNullOrEmpty(top) || !Directory.Exists(top))
        {
            throw new SiteRemoteException($"{top ?? root} cannot be reached, or does not exist");
        }

        try
        {
            Directory.CreateDirectory(root);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SiteRemoteException($"{root} could not be made: {ex.Message}", ex);
        }
    }, ct);

    private void EnsureRoot()
    {
        if (!Directory.Exists(root))
        {
            throw new SiteRemoteException($"{root} cannot be reached, or does not exist");
        }
    }

    private string PathOf(string name) => Path.Combine(root, name.Replace('/', Path.DirectorySeparatorChar));

    // Written beside the target and moved over it, so a reader never sees half a file. A
    // reader holding the target open for a moment makes the move fail; it is tried again.
    private static void WriteReplacing(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = $"{path}.{Guid.NewGuid():N}.tmp";
        File.WriteAllBytes(temp, content);
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && attempt < 20)
            {
                Thread.Sleep(100);
            }
        }
    }

    private FileStream Lock(string path)
    {
        Exception? last = null;
        for (int attempt = 0; attempt < 40; attempt++)
        {
            try
            {
                var held = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
                held.Write(System.Text.Encoding.UTF8.GetBytes(Environment.MachineName));
                held.Flush();
                return held;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Held by another publisher, or being let go by one (Windows refuses a file
                // that is being deleted); either way, try again shortly. Whether it is there and
                // how old it is are read in one look: asked apart, a lock let go between the two
                // has the time of a missing file, 1601, and looks abandoned.
                last = ex;
                var lockFile = new FileInfo(path);
                if (lockFile.Exists && DateTime.UtcNow - lockFile.LastWriteTimeUtc > StaleLock && TryDelete(path))
                {
                    continue;
                }

                Thread.Sleep(Random.Shared.Next(50, 250));
            }
        }

        throw File.Exists(path)
            ? new SiteRemoteException($"another computer is publishing to {root} now; try again in a moment")
            : new SiteRemoteException($"{root} cannot be written to: {last?.Message}", last);
    }

    // False when it could not be deleted: another machine still holds it, or is letting it go
    // while something else, such as a virus scanner, has it open (Windows refuses to delete a
    // file already being deleted). The caller waits before trying again, as for any lock held.
    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
