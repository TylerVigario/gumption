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
