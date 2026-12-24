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
        using FileStream held = SiteLock.Take(new LockFile(path + ".lock"), root);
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

    /// <summary>
    /// The lock, held open with nothing shared and deleted when its handle closes. Refused
    /// while another publisher holds it, and while one is letting it go: Windows refuses a
    /// file that is being deleted.
    /// </summary>
    private sealed class LockFile(string path) : ILockFile<FileStream>
    {
        public string Name => Path.GetFileName(path);

        public FileStream? TryCreate(out Exception? refused)
        {
            refused = null;
            try
            {
                var held = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
                held.Write(System.Text.Encoding.UTF8.GetBytes(Environment.MachineName));
                held.Flush();
                return held;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                refused = ex;
                return null;
            }
        }

        // One look: asked apart, a lock let go between the two has the time of a missing
        // file, 1601, and looks abandoned.
        public LockLook Look()
        {
            var file = new FileInfo(path);
            return file.Exists ? new LockLook(true, file.LastWriteTimeUtc) : LockLook.Gone;
        }

        // False when another machine still holds it, or is letting it go while something
        // else, such as a virus scanner, has it open: Windows refuses to delete a file
        // already being deleted.
        public bool TryDelete()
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
}
