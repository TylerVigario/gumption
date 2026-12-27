using System.Globalization;

namespace Gumption.Configuration;

/// <summary>A design as it was once (D44).</summary>
/// <param name="Id">The design's id.</param>
/// <param name="Name">What it was called then.</param>
/// <param name="At">When it became so: when it was published, or saved.</param>
/// <param name="OrEarlier">Whether it was already so at <paramref name="At"/>, and how much earlier is not known yet.</param>
/// <param name="By">Who published it; null where only the time is known.</param>
/// <param name="Text">Its file, as <see cref="DesignStore.Serialize{T}"/> writes it.</param>
public sealed record DesignVersion(string Id, string Name, DateTimeOffset At, bool OrEarlier, string? By, string Text);

/// <summary>Where the earlier versions of a site's designs are read from.</summary>
public interface IDesignHistory
{
    /// <summary>Every version read so far, each design's newest first.</summary>
    IReadOnlyList<DesignVersion> Versions { get; }

    /// <summary>Whether there may be more, further back.</summary>
    bool HasMore { get; }

    /// <summary>Why the last read stopped before it should have; null if it did not.</summary>
    string? Problem { get; }

    /// <summary>Read further back. What it could not read is in <see cref="Problem"/>, not thrown.</summary>
    Task ReadMoreAsync(CancellationToken ct);
}

/// <summary>
/// The earlier versions a site of this computer's own keeps: <c>.history/templates</c> in
/// its design folder, a copy of each design's file from before a save changed it or took it
/// away, named for the file and when it had been written. A shared site has none, since
/// every publish of it is kept whole.
/// </summary>
public sealed class SavedDesigns(LabelConfig config) : IDesignHistory
{
    /// <summary>Hidden, as its name begins with a dot, so it is never published (<see cref="Sharing.SiteSnapshot"/>).</summary>
    public const string FolderName = ".history";

    private const string Stamp = "yyyyMMdd'T'HHmmssfff'Z'";

    public IReadOnlyList<DesignVersion> Versions { get; private set; } = [];

    public bool HasMore { get; private set; } = true;

    public string? Problem { get; private set; }

    private static string FolderIn(string root) => Path.Combine(root, FolderName, DesignStore.TemplatesFolder);

    public Task ReadMoreAsync(CancellationToken ct) => Task.Run(
        () =>
        {
            Problem = null;
            try
            {
                Versions = config.DesignFolderPath is { } root ? Read(FolderIn(root)) : [];
                HasMore = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Problem = ex.Message;
            }
        },
        ct);

    private static List<DesignVersion> Read(string folder)
    {
        var versions = new List<DesignVersion>();
        foreach (string file in DesignStore.Files(folder))
        {
            string stamp = Path.GetExtension(Path.GetFileNameWithoutExtension(file)).TrimStart('.');
            if (DateTimeOffset.TryParseExact(stamp, Stamp, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset at)
                && DesignStore.ReadTemplate(File.ReadAllText(file)) is { } design)
            {
                versions.Add(new DesignVersion(design.Id, design.Name, at, OrEarlier: false, By: null, DesignStore.Serialize(design)));
            }
        }

        return [.. versions.OrderByDescending(v => v.At)];
    }

    /// <summary>Keep a copy of a design's file as it is, before a save changes it or takes it away.</summary>
    internal static void Keep(string root, string file)
    {
        string folder = FolderIn(root);
        string stamp = File.GetLastWriteTimeUtc(file).ToString(Stamp, CultureInfo.InvariantCulture);
        string kept = Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(file)}.{stamp}.json");
        if (!File.Exists(kept))
        {
            Directory.CreateDirectory(folder);
            string temp = kept + ".tmp";
            File.Copy(file, temp, overwrite: true);
            File.Move(temp, kept);
        }
    }
}
