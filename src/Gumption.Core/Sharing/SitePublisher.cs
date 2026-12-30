using Gumption.Configuration;

namespace Gumption.Sharing;

public enum PublishOutcome
{
    /// <summary>The site is now the one every station following the location gets.</summary>
    Published,

    /// <summary>Someone else published since this copy was made; nothing was changed.</summary>
    Conflict,

    /// <summary>The site was not published, for the reason given.</summary>
    Refused,
}

/// <param name="Outcome">What happened.</param>
/// <param name="Pointer">The pointer now current, when published.</param>
/// <param name="Zip">The snapshot published, so this machine can install it without fetching it back.</param>
/// <param name="Theirs">On a conflict, what someone else published.</param>
/// <param name="Message">What to tell the person publishing.</param>
public sealed record PublishResult(PublishOutcome Outcome, SitePointer? Pointer, byte[]? Zip, SitePointer? Theirs, string Message);

/// <summary>
/// Publishing a site to a shared location (D8): a new snapshot, written once, and then
/// the pointer replaced, only if it still names the snapshot this site was edited from.
/// </summary>
public static class SitePublisher
{
    /// <param name="target">Where to publish.</param>
    /// <param name="folder">The site's folder, holding its gumption.jsonc.</param>
    /// <param name="runtimeDirectory">Where what a station writes goes, to check the site as a following station loads it; null for beside the configuration.</param>
    /// <param name="basedOn">The snapshot this site was edited from, or null if it was not made from one.</param>
    /// <param name="replaceTheirs">Publish even if someone else has published since: asked for after a conflict, never assumed.</param>
    /// <param name="by">Who is publishing, as stations will show it.</param>
    /// <param name="now">The time.</param>
    /// <param name="ct">Cancellation.</param>
    public static Task<PublishResult> PublishAsync(
        SiteRemote target,
        string folder,
        string? runtimeDirectory,
        string? basedOn,
        bool replaceTheirs,
        string by,
        DateTimeOffset now,
        CancellationToken ct = default) =>
        PublishAsync(target, folder, runtimeDirectory, basedOn, replaceTheirs, by, now, editedIn: null, what: null, ct);

    /// <param name="editedIn">Where the site was edited, when <paramref name="folder"/> was put together from it: a path into it is not one a station has either.</param>
    /// <param name="what">What was published, for the message, when it is less than the whole.</param>
    internal static async Task<PublishResult> PublishAsync(
        SiteRemote target,
        string folder,
        string? runtimeDirectory,
        string? basedOn,
        bool replaceTheirs,
        string by,
        DateTimeOffset now,
        string? editedIn,
        string? what,
        CancellationToken ct)
    {
        if (!target.CanWrite)
        {
            return Refused($"{target.Display} can be read but not published to; set where to publish on the Sharing screen");
        }

        LoadResult loaded = ConfigLoader.Load(Path.Combine(folder, SiteFolder.ConfigFileName), runtimeDirectory);
        if (!loaded.Ok)
        {
            ConfigIssue first = loaded.Issues.First(i => i.Severity == IssueSeverity.Error);
            return Refused($"the setup has {Counted.Of(loaded.Issues.Count(i => i.Severity == IssueSeverity.Error), "error")}, the first: {first.Where}: {first.Message}");
        }

        if (OutsideTheSite(loaded.Config!, folder).Concat(editedIn is null ? [] : OutsideTheSite(loaded.Config!, editedIn)).FirstOrDefault() is { } outside)
        {
            return Refused(Path.IsPathRooted(outside)
                ? $"the setup names \"{outside}\" by its full path, which a station following it would look for on its own disk rather than in the setup; name it from the setup's folder instead"
                : $"the setup names \"{outside}\", outside its own folder, where a station following it would not find it; move it into the setup's folder");
        }

        IReadOnlyList<SnapshotFile> files = SiteSnapshot.Scan(folder, loaded.Config);
        await target.PrepareAsync(ct).ConfigureAwait(false);
        RemoteObject? found = await target.ReadAsync(SitePointer.FileName, ct).ConfigureAwait(false);
        SitePointer? current = found is null ? null : SitePointer.FromJson(found.Content);
        if (!replaceTheirs && !string.Equals(current?.Snapshot, basedOn, StringComparison.Ordinal))
        {
            return Conflict(current, target);
        }

        (byte[] zip, SnapshotManifest manifest) = SiteSnapshot.Pack(folder, files, by, current?.Snapshot, now);
        var pointer = new SitePointer(
            SitePointer.CurrentFormat,
            SiteSnapshot.NameFor(manifest),
            SiteSnapshot.Hash(zip),
            zip.LongLength,
            manifest.ContentId,
            manifest.Published,
            by,
            current?.Snapshot);

        await target.WriteAsync(pointer.Snapshot, zip, ct).ConfigureAwait(false);
        if (!await target.ReplaceAsync(SitePointer.FileName, pointer.ToJson(), found, ct).ConfigureAwait(false))
        {
            // Someone published between the read and the write. The snapshot written stays,
            // unnamed, and harmless.
            RemoteObject? now2 = await target.ReadAsync(SitePointer.FileName, ct).ConfigureAwait(false);
            return Conflict(now2 is null ? null : SitePointer.FromJson(now2.Content), target);
        }

        string guarantee = target.AtomicReplace
            ? string.Empty
            : $" {target.Display} cannot refuse a second publish made in the same moment, so check that no one else published just now.";
        return new PublishResult(PublishOutcome.Published, pointer, zip, null, $"Published {(what is null ? string.Empty : $"{what} ")}to {target.Display}.{guarantee}");
    }

    private static PublishResult Refused(string why) => new(PublishOutcome.Refused, null, null, null, $"Not published: {why}.");

    private static PublishResult Conflict(SitePointer? theirs, SiteRemote target) => new(
        PublishOutcome.Conflict,
        null,
        null,
        theirs,
        theirs is null
            ? $"Not published: what was published to {target.Display} has been removed since this copy was made."
            : $"Not published: {theirs.By} published to {target.Display} at {theirs.Published.ToLocalTime():yyyy-MM-dd HH:mm}, after this copy was made.");

    /// <summary>
    /// Paths in the configuration that a snapshot cannot carry to a station: relative ones
    /// that leave its folder, and full ones into it, which the snapshot holds but each
    /// station would look for at that path on its own disk. Any other full path is left
    /// alone: it names something each station reaches itself, such as a product list on a
    /// share.
    /// </summary>
    public static IEnumerable<string> OutsideTheSite(LabelConfig config, string folder)
    {
        string root = Path.GetFullPath(folder);
        IEnumerable<string?> named =
        [
            config.DesignFolder,
            config.Branding?.Logo,
            .. config.Stocks.Select(s => s.PreviewBackground),
            .. config.Templates.Select(t => t.PreviewBackground),
            .. config.Templates.SelectMany(t => t.Zones).Select(z => z.Image),
            .. config.Stations.Select(s => s.Products.Path),
            .. config.Stations.Select(s => s.Products.ItemValues),
            .. config.Stations.Select(s => s.Products.Facts?.Table),
            .. config.Stations.Select(s => s.Products.Facts?.Keys),
        ];

        return named
            .OfType<string>()
            .Where(p => p.Length > 0 && (Path.IsPathRooted(p)
                ? SiteFolder.IsInside(Path.GetFullPath(p), root)
                : !SiteFolder.IsInside(Path.GetFullPath(Path.Combine(root, p)), root)))
            .Distinct(StringComparer.OrdinalIgnoreCase);
    }
}
