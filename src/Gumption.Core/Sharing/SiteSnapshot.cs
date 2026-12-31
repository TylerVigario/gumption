using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Gumption.Configuration;

namespace Gumption.Sharing;

/// <summary>One file in a snapshot: its path in the site, with <c>/</c>, and its SHA-256.</summary>
public sealed record SnapshotFile(string Path, string Sha256, long Size);

/// <summary>What a snapshot holds, kept inside it as <see cref="SiteSnapshot.ManifestName"/>.</summary>
/// <param name="Format">Always <see cref="SiteSnapshot.ManifestFormat"/>.</param>
/// <param name="ContentId">The SHA-256 of the file list: the same files, the same id, whoever packed them.</param>
/// <param name="Published">When it was published.</param>
/// <param name="By">Who published it: the station and computer, or the desk.</param>
/// <param name="BasedOn">The snapshot it was edited from, or null for the first.</param>
/// <param name="Files">Every file in it.</param>
public sealed record SnapshotManifest(string Format, string ContentId, DateTimeOffset Published, string By, string? BasedOn, IReadOnlyList<SnapshotFile> Files);

/// <summary>
/// <c>current.json</c> at a shared location: which snapshot is the site now. The only
/// file there that is ever replaced; every snapshot is written once and never changed.
/// </summary>
/// <param name="Format">Always <see cref="CurrentFormat"/>.</param>
/// <param name="Snapshot">The snapshot's name at the location: <c>snapshots/&lt;name&gt;.zip</c>.</param>
/// <param name="Sha256">The SHA-256 of the snapshot file, checked before it is used.</param>
/// <param name="Size">Its size in bytes.</param>
/// <param name="ContentId">Its <see cref="SnapshotManifest.ContentId"/>.</param>
/// <param name="Published">When it was published.</param>
/// <param name="By">Who published it.</param>
/// <param name="BasedOn">The snapshot it replaced as current, or null.</param>
public sealed partial record SitePointer(string Format, string Snapshot, string Sha256, long Size, string ContentId, DateTimeOffset Published, string By, string? BasedOn)
{
    public const string FileName = "current.json";
    public const string CurrentFormat = "gumption.site/1";

    /// <summary>The snapshot's name without its folder or extension, as stations and the print log show it.</summary>
    [JsonIgnore]
    public string Name => System.IO.Path.GetFileNameWithoutExtension(Snapshot);

    public byte[] ToJson() => JsonSerializer.SerializeToUtf8Bytes(this, SiteSnapshot.Json);

    /// <summary>Read a pointer, refusing one that is not in this format or names a snapshot outside <c>snapshots/</c>.</summary>
    public static SitePointer FromJson(byte[] json)
    {
        SitePointer? pointer;
        try
        {
            pointer = JsonSerializer.Deserialize<SitePointer>(json, SiteSnapshot.Json);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"{FileName} cannot be read: {ex.Message}", ex);
        }

        if (pointer is null || !string.Equals(pointer.Format, CurrentFormat, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{FileName} is in format \"{pointer?.Format}\"; this version of Gumption reads \"{CurrentFormat}\"");
        }

        // Text.Json leaves a missing field null whatever its type says: one written by hand
        // or by another tool may lack any of them.
        if (pointer.Snapshot is null || pointer.Sha256 is null || pointer.ContentId is null || pointer.By is null)
        {
            throw new InvalidDataException($"{FileName} is missing one of snapshot, sha256, contentId and by");
        }

        if (!IsSnapshot(pointer.Snapshot) || !Sha256Hex().IsMatch(pointer.Sha256) || pointer.Size <= 0)
        {
            throw new InvalidDataException($"{FileName} names a snapshot Gumption would not have written: \"{pointer.Snapshot}\"");
        }

        return pointer;
    }

    /// <summary>Whether <paramref name="name"/> is one Gumption gives a snapshot, and so names nothing outside <c>snapshots/</c>.</summary>
    internal static bool IsSnapshot(string name) => SnapshotName().IsMatch(name);

    [GeneratedRegex("^snapshots/[A-Za-z0-9][A-Za-z0-9._-]{0,100}\\.zip$")]
    private static partial Regex SnapshotName();

    [GeneratedRegex("^[0-9a-f]{64}$")]
    private static partial Regex Sha256Hex();
}

/// <summary>
/// A site as one file: a zip of its configuration, designs, product lists and pictures,
/// with a manifest of every file's SHA-256. What a shared location holds, and what a
/// station following it unpacks and prints from (D8).
/// </summary>
/// <remarks>
/// <para>
/// A site is the folder of its <c>gumption.jsonc</c> (D7). Left out: what belongs to the
/// machine rather than the site (<c>settings.json</c>, and the <c>settings-kept</c>,
/// <c>facts</c>, <c>shared</c> and <c>logs</c> folders beside it in ProgramData), what a station writes (each station's
/// picture folder, print log and offline copies, where the configuration puts them inside
/// the site), hidden folders such as <c>.git</c>, and half-written <c>.tmp</c> files.
/// </para>
/// <para>
/// Unpacking trusts nothing in the file: every path must stay inside the folder it is
/// unpacked to, every file must match the manifest's size and hash, the manifest must
/// list exactly what is there, and the whole may not exceed <see cref="MaxSize"/>.
/// </para>
/// </remarks>
public static class SiteSnapshot
{
    public const string ManifestName = "gumption-snapshot.json";
    public const string ManifestFormat = "gumption.site-snapshot/1";

    /// <summary>The most a site may hold, unpacked: far more than designs and pictures need.</summary>
    public const long MaxSize = 256L * 1024 * 1024;

    /// <summary>
    /// Names at a site's top level that belong to the machine, not the site: what Gumption
    /// writes beside its settings, which is the site's own folder when the site is the
    /// machine's. Gumption's log names the computer, its accounts and its folders, and is
    /// no business of another station's.
    /// </summary>
    public static readonly IReadOnlySet<string> MachineNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "settings.json", LocalSettings.KeptFolder, "facts", "shared", "logs" };

    internal static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
    };

    // Zip cannot record a time before 1980; a fixed one keeps the same files the same bytes.
    private static readonly DateTimeOffset EntryTime = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>The files that make up the site in <paramref name="folder"/>, in order.</summary>
    /// <param name="folder">The site's folder, holding its gumption.jsonc.</param>
    /// <param name="config">The site's configuration, to leave out what its stations write; null to leave out only the usual.</param>
    public static IReadOnlyList<SnapshotFile> Scan(string folder, LabelConfig? config)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        HashSet<string> written = config is null ? [] : WrittenByStations(config);
        var files = new List<SnapshotFile>();
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
            string[] parts = relative.Split('/');
            if (relative.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                || parts.Any(p => p.StartsWith('.'))
                || MachineNames.Contains(parts[0])
                || string.Equals(relative, ManifestName, StringComparison.OrdinalIgnoreCase)
                || written.Any(w => SiteFolder.IsInside(file, w)))
            {
                continue;
            }

            byte[] bytes = File.ReadAllBytes(file);
            files.Add(new SnapshotFile(relative, Hash(bytes), bytes.LongLength));
        }

        return [.. files.OrderBy(f => f.Path, StringComparer.Ordinal)];
    }

    /// <summary>What the configuration's stations write, and the orders left for them, as full paths: folders, or files themselves.</summary>
    private static HashSet<string> WrittenByStations(LabelConfig config)
    {
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string root = Path.TrimEndingDirectorySeparator(config.BaseDirectory);
        foreach (StationProfile station in config.Stations)
        {
            // Kept beside the machine's settings, by the station's id. Named whole, and not as
            // MachineNames are, since a site may keep its product list in an "items" of its own.
            paths.Add(Path.Combine(root, "items", station.Id));
            paths.Add(Path.Combine(root, "runs", $"{station.Id}.json"));
            paths.Add(Path.Combine(root, "orders-printed", $"{station.Id}.json"));
            paths.Add(Path.Combine(root, "columns-shown", $"{station.Id}.json"));
            paths.Add(config.ResolveRuntimePath(station.Printer.OutputFolder ?? "output"));
            if (station.Products.Offline.Folder is { Length: > 0 } offline)
            {
                paths.Add(config.ResolveRuntimePath(offline));
            }

            if (station.Orders is { Folder.Length: > 0 } orders)
            {
                paths.Add(config.ResolveRuntimePath(orders.Folder));
            }

            if (station.PrintLog is { } log)
            {
                string full = config.ResolveRuntimePath(log);
                paths.Add(full);
                if (Path.GetDirectoryName(full) is { } logFolder && !string.Equals(Path.TrimEndingDirectorySeparator(logFolder), root, StringComparison.OrdinalIgnoreCase))
                {
                    paths.Add(logFolder);
                }
            }
        }

        // Never the whole site, whatever a station is set to write to.
        paths.RemoveWhere(p => SiteFolder.IsInside(root, p));
        return paths;
    }

    /// <summary>The SHA-256 of the file list, which names the content whoever packs it.</summary>
    public static string ContentId(IEnumerable<SnapshotFile> files)
    {
        var text = new StringBuilder();
        foreach (SnapshotFile f in files.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            text.Append(f.Path).Append('\n').Append(f.Sha256).Append('\n');
        }

        return Hash(Encoding.UTF8.GetBytes(text.ToString()));
    }

    public static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>The name a snapshot is stored under: when it was published, and its content.</summary>
    public static string NameFor(SnapshotManifest manifest) =>
        $"snapshots/site-{manifest.Published.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}-{manifest.ContentId[..12]}.zip";

    /// <summary>Pack the files <see cref="Scan"/> found into a snapshot.</summary>
    /// <exception cref="IOException">A file changed after it was scanned.</exception>
    public static (byte[] Zip, SnapshotManifest Manifest) Pack(string folder, IReadOnlyList<SnapshotFile> files, string by, string? basedOn, DateTimeOffset published)
    {
        long total = files.Sum(f => f.Size);
        if (total > MaxSize)
        {
            throw new IOException($"the setup holds {total / (1024 * 1024)} MB, more than the {MaxSize / (1024 * 1024)} MB a snapshot may; take out what the labels do not use");
        }

        var manifest = new SnapshotManifest(ManifestFormat, ContentId(files), published.ToUniversalTime(), by, basedOn, files);
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (SnapshotFile file in files)
            {
                byte[] bytes = File.ReadAllBytes(Path.Combine(folder, file.Path.Replace('/', Path.DirectorySeparatorChar)));
                if (!string.Equals(Hash(bytes), file.Sha256, StringComparison.Ordinal))
                {
                    throw new IOException($"{file.Path} changed while the setup was being published; publish again");
                }

                Add(zip, file.Path, bytes);
            }

            Add(zip, ManifestName, JsonSerializer.SerializeToUtf8Bytes(manifest, Json));
        }

        return (stream.ToArray(), manifest);
    }

    private static void Add(ZipArchive zip, string name, byte[] bytes)
    {
        ZipArchiveEntry entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = EntryTime;
        using Stream s = entry.Open();
        s.Write(bytes);
    }

    /// <summary>
    /// Unpack a snapshot into <paramref name="target"/>, which must not exist, checking
    /// everything as it goes. Throws <see cref="InvalidDataException"/>, saying what was
    /// wrong, and leaves nothing behind, if any check fails.
    /// </summary>
    public static SnapshotManifest Unpack(byte[] zip, string target)
    {
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(target));
        if (Directory.Exists(root))
        {
            throw new IOException($"{root} already exists");
        }

        try
        {
            return UnpackInto(zip, root);
        }
        catch
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }

            throw;
        }
    }

    private static SnapshotManifest UnpackInto(byte[] zip, string root)
    {
        using ZipArchive archive = Open(zip);
        SnapshotManifest manifest = CheckedManifest(archive);
        Directory.CreateDirectory(root);
        foreach (SnapshotFile file in manifest.Files)
        {
            byte[] bytes = CheckedFile(archive, file);
            string path = Path.GetFullPath(Path.Combine(root, file.Path.Replace('/', Path.DirectorySeparatorChar)));
            if (!path.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"the snapshot lists \"{file.Path}\", outside the setup");
            }

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            SafeFile.WriteThrough(path, bytes); // before anything says this copy is the one to use
        }

        return manifest;
    }

    /// <summary>
    /// The files in a snapshot whose paths are <paramref name="wanted"/>, checked as
    /// <see cref="Unpack"/> checks them, with nothing written to the disk.
    /// </summary>
    internal static (SnapshotManifest Manifest, IReadOnlyList<byte[]> Files) Read(byte[] zip, Func<string, bool> wanted)
    {
        using ZipArchive archive = Open(zip);
        SnapshotManifest manifest = CheckedManifest(archive);
        return (manifest, [.. manifest.Files.Where(f => wanted(f.Path)).Select(f => CheckedFile(archive, f))]);
    }

    private static ZipArchive Open(byte[] zip)
    {
        try
        {
            return new ZipArchive(new MemoryStream(zip, writable: false), ZipArchiveMode.Read);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException($"the snapshot is not a zip file: {ex.Message}", ex);
        }
    }

    /// <summary>The snapshot's manifest, once it is known to list exactly what the zip holds, all of it safe to unpack.</summary>
    private static SnapshotManifest CheckedManifest(ZipArchive archive)
    {
        ZipArchiveEntry manifestEntry = archive.GetEntry(ManifestName) ?? throw new InvalidDataException($"the snapshot has no {ManifestName}");
        SnapshotManifest manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<SnapshotManifest>(ReadEntry(manifestEntry, 16 * 1024 * 1024), Json)
                ?? throw new InvalidDataException($"the snapshot's {ManifestName} is empty");
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException($"the snapshot's {ManifestName} cannot be read: {ex.Message}", ex);
        }

        if (!string.Equals(manifest.Format, ManifestFormat, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"the snapshot is in format \"{manifest.Format}\"; this version of Gumption reads \"{ManifestFormat}\"");
        }

        if (manifest.Files is null || manifest.Files.Any(f => f is null || f.Path is null || f.Sha256 is null))
        {
            throw new InvalidDataException($"the snapshot's {ManifestName} has a file list that is missing, or a file without its path or hash");
        }

        var listed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (SnapshotFile file in manifest.Files)
        {
            // Each no larger than the whole may be, so their sum cannot overflow.
            if (!IsSafe(file.Path) || !listed.Add(file.Path) || file.Size < 0 || file.Size > MaxSize)
            {
                throw new InvalidDataException($"the snapshot lists \"{file.Path}\", which cannot be unpacked safely");
            }
        }

        if (manifest.Files.Sum(f => f.Size) > MaxSize)
        {
            throw new InvalidDataException($"the snapshot unpacks to more than {MaxSize / (1024 * 1024)} MB");
        }

        if (!string.Equals(ContentId(manifest.Files), manifest.ContentId, StringComparison.Ordinal))
        {
            throw new InvalidDataException("the snapshot's file list does not match its content id");
        }

        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            if (!string.Equals(entry.FullName, ManifestName, StringComparison.Ordinal) && !listed.Contains(entry.FullName))
            {
                throw new InvalidDataException($"the snapshot holds \"{entry.FullName}\", which its manifest does not list");
            }
        }

        return manifest;
    }

    private static byte[] CheckedFile(ZipArchive archive, SnapshotFile file)
    {
        ZipArchiveEntry entry = archive.GetEntry(file.Path) ?? throw new InvalidDataException($"the snapshot lists {file.Path} but does not hold it");
        byte[] bytes = ReadEntry(entry, file.Size);
        return bytes.LongLength == file.Size && string.Equals(Hash(bytes), file.Sha256, StringComparison.Ordinal)
            ? bytes
            : throw new InvalidDataException($"{file.Path} in the snapshot does not match its manifest");
    }

    /// <summary>A path relative to the site, with <c>/</c>, that stays inside it and names one file there.</summary>
    internal static bool IsSafe(string path) =>
        path.Length is > 0 and < 400
        && !path.Contains('\\', StringComparison.Ordinal)
        && !path.Contains(':', StringComparison.Ordinal)
        && path.Split('/').All(IsSafeName)
        && !string.Equals(path, ManifestName, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// A file or folder name Windows keeps as written. It drops a trailing dot or space, so
    /// <c>a.json.</c> would be written over <c>a.json</c>; and it opens <c>CON</c>,
    /// <c>NUL</c>, <c>COM1</c> and the like as devices in any folder, with any extension.
    /// </summary>
    private static bool IsSafeName(string name) =>
        name.Length > 0
        && name is not ("." or "..")
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !name.EndsWith('.')
        && !name.EndsWith(' ')
        && !IsDeviceName(name);

    private static bool IsDeviceName(string name)
    {
        string stem = name.Split('.')[0].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$"
            || (stem.Length == 4 && stem[..3] is "COM" or "LPT" && "123456789\u00B9\u00B2\u00B3".Contains(stem[3], StringComparison.Ordinal));
    }

    /// <summary>An entry's bytes, reading no more than one past what it should hold, so a lying entry cannot fill the disk.</summary>
    private static byte[] ReadEntry(ZipArchiveEntry entry, long limit)
    {
        using Stream s = entry.Open();
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[81920];
        int read;
        while ((read = s.Read(chunk, 0, chunk.Length)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > limit)
            {
                throw new InvalidDataException($"{entry.FullName} in the snapshot is larger than its manifest says");
            }
        }

        return buffer.ToArray();
    }
}
