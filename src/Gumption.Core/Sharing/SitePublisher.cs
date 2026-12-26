using Gumption.Configuration;

namespace Gumption.Sharing;

public enum PublishOutcome
{
    /// <summary>The site is now the one every station following the location gets.</summary>
    Published,

    /// <summary>Someone else published since this copy was made; nothing was changed.</summary>
    Conflict,

    /// <summary>
    /// The site now uses something an earlier Gumption does not know, and what is published
    /// there does not: a computer not updated would stop following it. Nothing was changed.
    /// </summary>
    LeavesOldBehind,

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
    /// <param name="leaveOldBehind">Publish even if computers with an earlier Gumption then keep the setup they have: asked for after <see cref="PublishOutcome.LeavesOldBehind"/>, never assumed.</param>
    /// <param name="by">Who is publishing, as stations will show it.</param>
    /// <param name="now">The time.</param>
    /// <param name="ct">Cancellation.</param>
    public static async Task<PublishResult> PublishAsync(
        SiteRemote target,
        string folder,
        string? runtimeDirectory,
        string? basedOn,
        bool replaceTheirs,
        bool leaveOldBehind,
        string by,
        DateTimeOffset now,
        CancellationToken ct = default)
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

        if (OutsideTheSite(loaded.Config!, folder).FirstOrDefault() is { } outside)
        {
            return Refused(Path.IsPathRooted(outside)
                ? $"the setup names \"{outside}\" by its full path, which a station following it would look for on its own disk rather than in the setup; name it from the setup's folder instead"
                : $"the setup names \"{outside}\", outside its own folder, where a station following it would not find it; move it into the setup's folder");
        }

        IReadOnlyList<SnapshotFile> files = SiteSnapshot.Scan(folder, loaded.Config);
        await target.PrepareAsync(ct).ConfigureAwait(false);
        RemoteObject? found = await target.ReadAsync(SitePointer.FileName, ct).ConfigureAwait(false);
        SitePointer? current = found is null ? null : SitePointer.FromJson(found.Content);
        if (current?.TooNew is { } tooNew)
        {
            // Over it, this site would take away at every station what this Gumption cannot see.
            return Refused($"a newer Gumption published the setup at {target.Display}, and {tooNew}; update Gumption here first");
        }

        if (!replaceTheirs && !string.Equals(current?.Snapshot, basedOn, StringComparison.Ordinal))
        {
            return Conflict(current, target);
        }

        IReadOnlyList<SiteNeed> needs = SiteNeeds.Of(loaded.Config!);
        SiteNeed[] added = [.. needs.Where(n => current?.Needs?.Any(c => string.Equals(c.Feature, n.Feature, StringComparison.Ordinal)) != true)];
        if (current is not null && added.Length > 0 && !leaveOldBehind)
        {
            string stops = loaded.Config!.SiteCopy.RefuseAfterDays is { } days ? $", and stops printing after {Counted.Of((int)Math.Ceiling(days), "day")}" : string.Empty;
            return new PublishResult(PublishOutcome.LeavesOldBehind, null, null, null,
                $"This setup now uses {SiteNeeds.Words(added)}, which Gumption {SiteNeeds.After(added)} and earlier do not know. A computer that follows it with one of those keeps the setup it has until its Gumption is updated{stops}.");
        }

        (byte[] zip, SnapshotManifest manifest) = SiteSnapshot.Pack(folder, files, by, current?.Snapshot, now);
        var pointer = new SitePointer(
            needs.Count > 0 ? SitePointer.NeedsFormat : SitePointer.CurrentFormat,
            SiteSnapshot.NameFor(manifest),
            SiteSnapshot.Hash(zip),
            zip.LongLength,
            manifest.ContentId,
            manifest.Published,
            by,
            current?.Snapshot)
        {
            Needs = needs.Count > 0 ? needs : null,
        };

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
        return new PublishResult(PublishOutcome.Published, pointer, zip, null, $"Published to {target.Display}.{guarantee}");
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
