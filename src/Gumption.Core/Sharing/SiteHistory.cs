using System.Text;
using System.Text.Json;
using Gumption.Configuration;

namespace Gumption.Sharing;

/// <summary>
/// The earlier versions of a shared site's designs (D44), read from what was published:
/// every snapshot is kept at the shared location (D8), and names the one it replaced, so
/// they are followed back from the one installed here.
/// </summary>
/// <remarks>
/// A snapshot is the whole site, product lists and pictures too, and never changes once
/// written. So each is fetched once, and its designs alone are kept beside the installed
/// copies, in <c>shared\history\</c>: looking again reads those, network or not.
/// </remarks>
/// <param name="folder">Where the designs read are kept on this machine.</param>
/// <param name="open">Opens the shared location.</param>
/// <param name="newest">The snapshot to begin at.</param>
/// <param name="location">The location, as shown.</param>
public sealed class SiteHistory(string folder, Func<SiteRemote> open, string? newest, string location) : IDesignHistory
{
    /// <summary>How many publishes are read at a time: each may be a download of the whole site.</summary>
    public const int AtATime = 10;

    /// <summary>What one publish held of the designs.</summary>
    /// <param name="Snapshot">Its name at the location.</param>
    /// <param name="Published">When.</param>
    /// <param name="By">Who published it.</param>
    /// <param name="BasedOn">The snapshot it replaced, or null for the first.</param>
    /// <param name="Files">Its designs' files, as they were written.</param>
    private sealed record Publish(string Snapshot, DateTimeOffset Published, string By, string? BasedOn, IReadOnlyList<string> Files);

    private readonly List<(Publish Publish, Dictionary<string, TemplateSpec> Designs)> _read = [];
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private string? _next = newest;

    public IReadOnlyList<DesignVersion> Versions { get; private set; } = [];

    public bool HasMore => _next is not null;

    public string? Problem { get; private set; }

    public Task ReadMoreAsync(CancellationToken ct) => Task.Run(() => ReadAsync(ct), ct);

    private async Task ReadAsync(CancellationToken ct)
    {
        Problem = null;
        SiteRemote? remote = null;
        try
        {
            for (int i = 0; i < AtATime && _next is { } name; i++)
            {
                ct.ThrowIfCancellationRequested();
                Publish? publish = Kept(name);
                if (publish is null)
                {
                    remote ??= open();
                    if (await remote.ReadAsync(name, ct).ConfigureAwait(false) is not { } zip)
                    {
                        Problem = $"{location} no longer holds what was published before {(_read.Count > 0 ? When(_read[^1].Publish) : "this")}, so nothing earlier can be read";
                        _next = null;
                        break;
                    }

                    publish = From(name, zip.Content);
                    Keep(publish);
                }

                _seen.Add(name);
                _read.Add((publish, Designs(publish)));
                _next = publish.BasedOn is { } before && SitePointer.IsSnapshot(before) && !_seen.Contains(before) ? before : null;
            }
        }
        catch (Exception ex) when (SiteRemotes.IsUnreachable(ex) && !ct.IsCancellationRequested)
        {
            Problem = ex.Message;
        }
        finally
        {
            remote?.Dispose();
        }

        Versions = AllVersions();
    }

    private static string When(Publish publish) => publish.Published.ToLocalTime().ToString("MMM d, yyyy", System.Globalization.CultureInfo.CurrentCulture);

    private static Publish From(string name, byte[] zip)
    {
        (SnapshotManifest manifest, IReadOnlyList<byte[]> files) = SiteSnapshot.Read(zip, IsDesign);
        if (!string.Equals(SiteSnapshot.NameFor(manifest), name, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"{name} holds another publish than its name says");
        }

        return new Publish(name, manifest.Published, manifest.By, manifest.BasedOn, [.. files.Select(Text)]);
    }

    /// <summary>A design's file, wherever the site's design folder is: <c>.../templates/&lt;id&gt;.json</c>.</summary>
    private static bool IsDesign(string path) =>
        path.Split('/') is [.., DesignStore.TemplatesFolder, var file]
        && (file.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || file.EndsWith(".jsonc", StringComparison.OrdinalIgnoreCase));

    private static string Text(byte[] file)
    {
        using var reader = new StreamReader(new MemoryStream(file), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    private static Dictionary<string, TemplateSpec> Designs(Publish publish)
    {
        var designs = new Dictionary<string, TemplateSpec>(StringComparer.OrdinalIgnoreCase);
        foreach (TemplateSpec design in publish.Files.Select(DesignStore.ReadTemplate).OfType<TemplateSpec>())
        {
            designs.TryAdd(design.Id, design);
        }

        return designs;
    }

    /// <summary>
    /// Each design's versions. One that several publishes in a row held is one version, dated
    /// by the first of them: when it began to be so, not when it was last published again.
    /// </summary>
    private List<DesignVersion> AllVersions()
    {
        var versions = new List<DesignVersion>();
        foreach (string id in _read.SelectMany(r => r.Designs.Keys).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            DesignVersion? begun = null;
            foreach ((Publish publish, Dictionary<string, TemplateSpec> designs) in _read)
            {
                DesignVersion? here = designs.TryGetValue(id, out TemplateSpec? design)
                    ? new DesignVersion(design.Id, design.Name, publish.Published, false, publish.By, DesignStore.Serialize(design))
                    : null;
                if (begun is not null && begun.Text != here?.Text)
                {
                    versions.Add(begun);
                }

                begun = here;
            }

            if (begun is not null)
            {
                // The last one read held it: an earlier publish not read yet may have too.
                versions.Add(begun with { OrEarlier = HasMore || Problem is not null });
            }
        }

        return versions;
    }

    private string PathOf(string snapshot) => Path.Combine(folder, Path.GetFileNameWithoutExtension(snapshot) + ".json");

    private Publish? Kept(string snapshot)
    {
        try
        {
            return File.Exists(PathOf(snapshot))
                && JsonSerializer.Deserialize<Publish>(File.ReadAllBytes(PathOf(snapshot)), SiteSnapshot.Json) is { Files: not null, By: not null } kept
                && kept.Snapshot == snapshot ? kept : null;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            // Damaged, or held open: fetched again.
            return null;
        }
    }

    private void Keep(Publish publish)
    {
        try
        {
            Directory.CreateDirectory(folder);
            string temp = $"{PathOf(publish.Snapshot)}.{Guid.NewGuid():N}.tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(publish, SiteSnapshot.Json));
            File.Move(temp, PathOf(publish.Snapshot), overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Only quicker next time: what was read is still shown.
        }
    }
}
