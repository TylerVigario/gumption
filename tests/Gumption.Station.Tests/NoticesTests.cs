using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Xml.Linq;
using Gumption.Tests;
using Gumption.Typography;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The licences that ship beside Gumption.exe: its own, and THIRD-PARTY-NOTICES.txt for
/// every part it is built on. MIT asks that a part's copyright and licence go with every
/// copy, and Apache 2.0 that its licence does; a package added without its notice, or a
/// notice left for one gone, is caught here rather than by whoever reads the folder.
/// </summary>
public sealed partial class NoticesTests
{
    private static string Notices => File.ReadAllText(Path.Combine(Repo.Root, "THIRD-PARTY-NOTICES.txt"));

    /// <summary>The packages a notice names, from its "Packages:" lines; a name ending ".*" stands for a family.</summary>
    private static List<string> Named() => PackagesLine().Matches(Notices)
        .SelectMany(m => m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries))
        .ToList();

    /// <summary>The packages Gumption runs with, from the dependency file the build writes beside it.</summary>
    private static List<string> Shipped()
    {
        using JsonDocument deps = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Gumption.deps.json")));
        return deps.RootElement.GetProperty("libraries").EnumerateObject()
            .Where(library => library.Value.GetProperty("type").GetString() == "package")
            .Select(library => library.Name.Split('/')[0])
            .ToList();
    }

    private static bool Covers(string named, string package) =>
        named.EndsWith(".*", StringComparison.Ordinal)
            ? package.StartsWith(named[..^1], StringComparison.Ordinal)
            : package == named;

    [Fact]
    public void EveryPackageThatShipsHasItsNotice()
    {
        List<string> named = Named();
        List<string> shipped = Shipped();

        Assert.True(shipped.Count > 20, $"only {shipped.Count} packages found in Gumption.deps.json");
        Assert.All(shipped, package => Assert.True(named.Any(n => Covers(n, package)),
            $"{package} ships with Gumption but THIRD-PARTY-NOTICES.txt names it on no Packages: line"));
    }

    [Fact]
    public void EveryNoticeIsForAPackageThatShips()
    {
        List<string> shipped = Shipped();

        Assert.All(Named(), named => Assert.True(shipped.Any(package => Covers(named, package)),
            $"THIRD-PARTY-NOTICES.txt names {named}, which no longer ships with Gumption"));
    }

    [Fact]
    public void EveryLicenceNamedIsWrittenOutOnceAndEveryOneWrittenIsNamed()
    {
        string notices = Notices;
        var named = LicenceLine().Matches(notices).Select(m => m.Groups[1].Value.Trim()).Distinct().ToList();
        var written = LicenceHeading().Matches(notices).Select(m => m.Groups[1].Value).ToList();

        Assert.NotEmpty(named);
        Assert.Equal(written.Distinct().Count(), written.Count);
        Assert.Equal(named.Order(), written.Order());
        Assert.Contains("TERMS AND CONDITIONS FOR USE, REPRODUCTION, AND DISTRIBUTION", notices, StringComparison.Ordinal);
    }

    /// <summary>The list of GS1's identifiers built into Gumption is the release its notice names (D35).</summary>
    [Fact]
    public void GS1sListIsTheReleaseItsNoticeNames()
    {
        string release = File.ReadLines(Path.Combine(Repo.Root, "third_party", "gs1-syntax-dictionary", "gs1-syntax-dictionary.txt"))
            .First(line => line.StartsWith("# Release: ", StringComparison.Ordinal))["# Release: ".Length..];
        Assert.Matches($@"GS1's Barcode Syntax Dictionary:[^:]+Release:\s+{release}\s", Notices);
    }

    /// <summary>
    /// Velopack's notices are for the Velopack that ships: its library, and vpk, which writes
    /// the executables and the MSI. When Dependabot moves them, this fails until
    /// tools/notices/velopack.ps1 has been run. They name the WiX Toolset's parts of the MSI
    /// with their licence and where their source is, at that Velopack's tag, as WiX's
    /// licence asks (D11).
    /// </summary>
    [Fact]
    public void VelopacksNoticesAreForTheVelopackThatShips()
    {
        string library = XDocument.Load(Path.Combine(Repo.Root, "Directory.Packages.props"))
            .Descendants("PackageVersion").Single(p => (string?)p.Attribute("Include") == "Velopack").Attribute("Version")!.Value;
        using JsonDocument tools = JsonDocument.Parse(File.ReadAllText(Path.Combine(Repo.Root, ".config", "dotnet-tools.json")));
        string vpk = tools.RootElement.GetProperty("tools").GetProperty("vpk").GetProperty("version").GetString()!;
        string[] notices = File.ReadAllLines(Path.Combine(Repo.Root, "third_party", "velopack", "THIRD-PARTY-NOTICES.txt"));

        Assert.Equal(library, vpk);
        Assert.Equal($"VELOPACK {library}: THIRD-PARTY NOTICES OF ITS EXECUTABLES AND MSI", notices[0]);
        Assert.Contains("THE WIX TOOLSET, IN GUMPTION'S MSI", notices);
        Assert.Contains($"  Source:    https://github.com/velopack/velopack/tree/{library}/src/vpk/Velopack.Packaging.Windows/Msi", notices);
        Assert.Contains(notices, line => line.StartsWith("---- Microsoft Reciprocal License (MS-RL), for the WiX Toolset ", StringComparison.Ordinal));
    }

    /// <summary>What the build puts beside Gumption.exe, as it reaches this test's own output.</summary>
    [Fact]
    public void TheLicencesShipBesideGumption()
    {
        string beside = AppContext.BaseDirectory;

        Assert.Equal(File.ReadAllBytes(Path.Combine(Repo.Root, "LICENSE")), File.ReadAllBytes(Path.Combine(beside, "LICENSE.txt")));
        Assert.Equal(File.ReadAllBytes(Path.Combine(Repo.Root, "THIRD-PARTY-NOTICES.txt")), File.ReadAllBytes(Path.Combine(beside, "THIRD-PARTY-NOTICES.txt")));
        foreach (Match notice in NoticesLine().Matches(Notices))
        {
            var file = new FileInfo(Path.Combine(beside, notice.Groups[1].Value.Trim()));
            Assert.True(file.Exists && file.Length > 1000, $"{notice.Groups[1].Value.Trim()} is not beside Gumption");
        }
    }

    /// <summary>
    /// Gumption's own fonts (D16): each file beside Gumption is the one third_party/noto-sans
    /// holds, named in the notices at the version it states, and has the hash GumptionFonts
    /// refuses any other by. Moving to another release fails here until all of them agree.
    /// </summary>
    [Fact]
    public void GumptionsOwnFontsShipWithTheirNoticeAndTheirHashes()
    {
        string beside = Path.Combine(AppContext.BaseDirectory, "fonts");
        string vendored = Path.Combine(Repo.Root, "third_party", "noto-sans");
        string[] shipped = [.. Directory.GetFiles(beside).Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal)];
        string[] named = [.. FontsLine().Matches(Notices).SelectMany(m => m.Groups[1].Value.Split(',', StringSplitOptions.TrimEntries)).Order(StringComparer.Ordinal)];
        string version = Assert.Single(VersionLine().Matches(Notices)).Groups[1].Value;

        Assert.NotEmpty(shipped);
        Assert.Equal(Directory.GetFiles(vendored, "*.ttf").Select(f => Path.GetFileName(f)).Order(StringComparer.Ordinal), shipped);
        Assert.Equal(shipped, named);
        Assert.Equal(shipped, GumptionFonts.Folder.Files.Keys.Order(StringComparer.Ordinal));
        foreach (string file in shipped)
        {
            Assert.Equal(GumptionFonts.Folder.Files[file], FontFolder.Sha256(Path.Combine(vendored, file)));
            Assert.Null(GumptionFonts.Folder.Check(Path.Combine(beside, file)));
            Assert.Equal($"Version {version}", FaceIdentity.Version(new GlyphTypeface(new Uri(Path.Combine(beside, file)))));
        }
    }

    [GeneratedRegex(@"^\s+Fonts:\s+(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex FontsLine();

    [GeneratedRegex(@"^\s+Version:\s+(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex VersionLine();

    [GeneratedRegex(@"^\s+Packages:\s+(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex PackagesLine();

    [GeneratedRegex(@"^\s+Licence:\s+(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex LicenceLine();

    [GeneratedRegex(@"^---- (.+) ----\s*$", RegexOptions.Multiline)]
    private static partial Regex LicenceHeading();

    [GeneratedRegex(@"^\s+Notices:\s+(.+?)\s*$", RegexOptions.Multiline)]
    private static partial Regex NoticesLine();
}
