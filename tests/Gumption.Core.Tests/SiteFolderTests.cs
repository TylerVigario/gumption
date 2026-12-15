using Gumption.Configuration;
using Xunit;

namespace Gumption.Tests;

public sealed class SiteFolderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gumption-site-" + Guid.NewGuid().ToString("N"));

    private string Starter => Path.Combine(_root, "program", "starter");

    private string Site => Path.Combine(_root, "ProgramData", "Gumption");

    public SiteFolderTests()
    {
        Write(Starter, "gumption.jsonc", "{ \"designFolder\": \"designs\" }");
        Write(Starter, Path.Combine("designs", "templates", "product.json"), "starter design");
        Write(Starter, Path.Combine("sample", "products.csv"), "code,name");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static void Write(string folder, string relative, string text)
    {
        string path = Path.Combine(folder, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    [Fact]
    public void TheFirstRunMakesTheSiteFromTheStarterBesideMachineFilesAlreadyThere()
    {
        // ProgramData may already hold this machine's settings and offline copies.
        Write(Site, "settings.json", "machine");

        Assert.Null(SiteFolder.MakeFromStarter(Starter, Site));

        Assert.True(File.Exists(Path.Combine(Site, "gumption.jsonc")));
        Assert.Equal("starter design", File.ReadAllText(Path.Combine(Site, "designs", "templates", "product.json")));
        Assert.True(File.Exists(Path.Combine(Site, "sample", "products.csv")));
        Assert.Equal("machine", File.ReadAllText(Path.Combine(Site, "settings.json")));
    }

    [Fact]
    public void ASiteThatExistsIsNeverTouchedAgain()
    {
        // The point of D7: what a person made outlives every update to the starter.
        Write(Site, "gumption.jsonc", "{ \"designFolder\": \"designs\", \"edited\": true }");
        Write(Site, Path.Combine("designs", "templates", "product.json"), "edited at the counter");
        File.Delete(Path.Combine(Site, "designs", "templates", "product.json"));

        Assert.Null(SiteFolder.MakeFromStarter(Starter, Site));

        Assert.Contains("edited", File.ReadAllText(Path.Combine(Site, "gumption.jsonc")), StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Site, "designs", "templates", "product.json")), "a design deleted on purpose came back");
    }

    [Fact]
    public void AnInterruptedFirstRunIsFinishedWithoutOverwritingWhatItCopied()
    {
        // The configuration is copied last, so a site without one is still being made.
        Write(Site, Path.Combine("designs", "templates", "product.json"), "copied, then changed");

        Assert.Null(SiteFolder.MakeFromStarter(Starter, Site));

        Assert.True(File.Exists(Path.Combine(Site, "gumption.jsonc")));
        Assert.Equal("copied, then changed", File.ReadAllText(Path.Combine(Site, "designs", "templates", "product.json")));
    }

    [Fact]
    public void NoStarterIsAReasonNotACrash()
    {
        string? problem = SiteFolder.MakeFromStarter(Path.Combine(_root, "nowhere"), Site);
        Assert.NotNull(problem);
        Assert.Contains("no starter", problem, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(Site, "gumption.jsonc")));
    }

    /// <summary>
    /// Run in Gumption's own source tree, the station uses a copy of the starter in
    /// <c>out\site\</c>, made the first time and kept after: the starter ships unanswered,
    /// and answering its setup there would change what ships.
    /// </summary>
    [Fact]
    public void ARunInTheSourceTreeUsesACopyOfTheStarterAndNeverChangesIt()
    {
        string tree = Path.Combine(_root, "source");
        Write(tree, SiteFolder.SourceTreeMarker, "<Solution />");
        Write(Path.Combine(tree, "config"), "gumption.jsonc", "{ \"designFolder\": \"designs\" }");
        Write(Path.Combine(tree, "config"), Path.Combine("stations", "station.json"), "as shipped");
        string started = Path.Combine(tree, "src", "Gumption.Station", "bin", "Debug");
        Directory.CreateDirectory(started);
        string copy = Path.Combine(tree, "out", "site");

        // Asking where changes nothing.
        var where = SiteFolder.InWorkingFolder(started, Starter, make: false);
        Assert.Equal(Path.Combine(copy, "gumption.jsonc"), where?.Path);
        Assert.False(Directory.Exists(copy));

        var made = SiteFolder.InWorkingFolder(started, Starter, make: true);
        Assert.Equal(Path.Combine(copy, "gumption.jsonc"), made?.Path);
        Assert.Null(made?.Problem);
        Assert.Equal("as shipped", File.ReadAllText(Path.Combine(copy, "stations", "station.json")));

        // What a run answers goes into the copy and stays there; the starter stays as it ships.
        File.WriteAllText(Path.Combine(copy, "stations", "station.json"), "answered");
        SiteFolder.InWorkingFolder(started, Starter, make: true);
        Assert.Equal("answered", File.ReadAllText(Path.Combine(copy, "stations", "station.json")));
        Assert.Equal("as shipped", File.ReadAllText(Path.Combine(tree, "config", "stations", "station.json")));
    }

    /// <summary>A <c>config\</c> with no source tree around it is a site folder: the site itself, used where it is.</summary>
    [Fact]
    public void ASiteFoldersConfigIsUsedWhereItIs()
    {
        string folder = Path.Combine(_root, "shop");
        Write(Path.Combine(folder, "config"), "gumption.jsonc", "{}");
        string started = Path.Combine(folder, "today");
        Directory.CreateDirectory(started);

        var found = SiteFolder.InWorkingFolder(started, Starter, make: true);
        Assert.Equal(Path.Combine(folder, "config", "gumption.jsonc"), found?.Path);
        Assert.Null(found?.Problem);
        Assert.False(Directory.Exists(Path.Combine(folder, "out")));
    }

    /// <summary>What is in Gumption's own folder is edited in place and replaced by an update: never used (D7).</summary>
    [Fact]
    public void AConfigInsideGumptionsOwnFolderIsNotUsed()
    {
        string program = Path.Combine(_root, "app");
        Write(Path.Combine(program, "config"), "gumption.jsonc", "{}");

        Assert.NotEqual(Path.Combine(program, "config", "gumption.jsonc"), SiteFolder.InWorkingFolder(program, program, make: true)?.Path);
    }

    /// <summary>This repository is a source tree as Gumption knows one: a run in it gets a copy, never <c>config\</c> itself.</summary>
    [Fact]
    public void ThisRepositoryIsKnownAsASourceTree()
    {
        var found = SiteFolder.InWorkingFolder(Path.Combine(Repo.Root, "src", "Gumption.Station"), Starter, make: false);
        Assert.Equal(Path.Combine(Repo.Root, "out", "site", "gumption.jsonc"), found?.Path);
    }

    [Theory]
    [InlineData(@"C:\Gumption\app\starter\designs", @"C:\Gumption\app", true)]
    [InlineData(@"C:\Gumption\app", @"C:\Gumption\app\", true)]
    [InlineData(@"c:\gumption\APP\designs", @"C:\Gumption\app", true)]
    [InlineData(@"C:\Gumption\application\designs", @"C:\Gumption\app", false)]
    [InlineData(@"C:\ProgramData\Gumption\designs", @"C:\Gumption\app", false)]
    public void InsideMeansInTheFolderNotJustSharingItsNamesStart(string path, string folder, bool inside)
    {
        Assert.Equal(inside, SiteFolder.IsInside(path, folder));
    }
}
