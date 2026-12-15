using Gumption.Configuration;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

// What both test projects need, compiled into each: tests/Shared is linked by their
// project files, so each of these is written once.

internal static class Repo
{
    public static string Root { get; } = Find();

    /// <summary>The starter configuration: what anyone downloading Gumption gets first.</summary>
    public static string StarterConfigPath => Path.Combine(Root, "config", "gumption.jsonc");

    /// <summary>The packer line tests give the starter's station, as its guided setup asks a business for its own (D15).</summary>
    public const string TestPacker = "Packed by the Test Kitchen, Testville, ST 00000";

    /// <summary>
    /// The starter, loaded in place. Set up, as most tests want it, its station has what its
    /// guided setup would ask for in memory: Gumption's made-up sample products, and
    /// <see cref="TestPacker"/>. As shipped, it has neither.
    /// </summary>
    public static (LabelConfig Config, StationProfile Station) LoadStarter(bool setUp = true)
    {
        LoadResult result = ConfigLoader.Load(StarterConfigPath);
        Assert.True(result.Ok, string.Join(Environment.NewLine, result.Issues));
        StationProfile station = result.Config!.Stations.Single();
        if (setUp)
        {
            SetUp(station);
        }

        return (result.Config!, station);
    }

    /// <summary>Gives the starter's station the sample products and <see cref="TestPacker"/>, as its guided setup would.</summary>
    public static void SetUp(StationProfile station)
    {
        station.Products.Path = SampleProducts.ListPath;
        station.Values["packedBy"] = TestPacker;
    }

    private static string Find()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Gumption.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("repository root not found");
    }
}

/// <summary>A fresh, empty folder under the temp directory, removed when disposed.</summary>
internal sealed class TempFolder : IDisposable
{
    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gumption-test-" + Guid.NewGuid().ToString("N"));

    public TempFolder() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        if (Directory.Exists(Path))
        {
            Directory.Delete(Path, recursive: true);
        }
    }
}

/// <summary>A clock a test sets, so an age can pass without waiting for it.</summary>
internal sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>A site to share: a copy of the starter, which any machine can load.</summary>
internal static class Sites
{
    /// <summary>
    /// A copy of the starter at <paramref name="to"/>. Set up, as most tests want it, its
    /// station file is saved as its guided setup would leave it, with the sample products and
    /// <see cref="Repo.TestPacker"/> (<see cref="Repo.SetUp"/>); as shipped, it asks for both.
    /// </summary>
    public static string CopyStarter(string to, bool setUp = true)
    {
        string from = Path.GetDirectoryName(Repo.StarterConfigPath)!;
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(from, file);
            if (relative.StartsWith("output", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("logs", StringComparison.OrdinalIgnoreCase))
            {
                continue; // what running the repository's starter wrote
            }

            string target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        if (setUp)
        {
            LoadResult copied = ConfigLoader.Load(Path.Combine(to, "gumption.jsonc"));
            Assert.True(copied.Ok, string.Join(Environment.NewLine, copied.Issues));
            StationProfile station = copied.Config!.Stations.Single();
            Repo.SetUp(station);
            StationStore.Save(copied.Config, station);
        }

        return to;
    }

    public static RemoteSpec Folder(string path) => new() { Location = path };

    public static Task<PublishResult> Publish(string share, string site, string? basedOn, string by = "desk", bool replaceTheirs = false, DateTimeOffset? at = null)
    {
        using SiteRemote target = SiteRemotes.Open(Folder(share), null);
        return SitePublisher.PublishAsync(target, site, null, basedOn, replaceTheirs, by, at ?? DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    }

    public static void Edit(string file, string from, string to)
    {
        string text = File.ReadAllText(file);
        Assert.Contains(from, text, StringComparison.Ordinal);
        File.WriteAllText(file, text.Replace(from, to, StringComparison.Ordinal));
    }
}
