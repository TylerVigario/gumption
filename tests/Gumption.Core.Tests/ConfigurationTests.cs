using System.Text.Json;
using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// Two made-up stores that share a product-facts table, under <c>Fixtures/two-stores</c>.
/// Nothing in it is anybody's real data; it exists so every behaviour of the facts join,
/// the per-station settings and the designs can be tested without a site's files.
/// </summary>
internal static class Fixture
{
    public static string Folder => Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");

    public static string ConfigPath => Path.Combine(Folder, "gumption.jsonc");

    public static LabelConfig Load()
    {
        LoadResult result = ConfigLoader.Load(ConfigPath);
        Assert.True(result.Ok, string.Join(Environment.NewLine, result.Issues));
        return result.Config!;
    }

    public static IReadOnlyList<Product> Products(string station)
    {
        LabelConfig config = Load();
        return ProductLoader.Load(config, config.FindStation(station)!).Products;
    }

    /// <summary>A fresh, empty folder under the temp directory, removed when disposed.</summary>
    public static TempFolder Temp() => new();
}

public sealed class LengthTests
{
    [Theory]
    [InlineData("1in", 1.0)]
    [InlineData("96diu", 1.0)]
    [InlineData("72pt", 1.0)]
    [InlineData("25.4mm", 1.0)]
    [InlineData(" 0.885 in ", 0.885)]
    [InlineData("85diu", 85.0 / 96.0)]
    public void ParsesEachUnit(string text, double inches)
    {
        Assert.Equal(inches, Length.Parse(text).Inches, 9);
    }

    [Theory]
    [InlineData("8")]
    [InlineData("8.0")]
    [InlineData("")]
    [InlineData("8px")]
    [InlineData("in")]
    public void RefusesAnythingWithoutAKnownUnit(string text)
    {
        Assert.False(Length.TryParse(text, out _, out string? error));
        Assert.False(string.IsNullOrEmpty(error));
    }

    [Fact]
    public void ABareJsonNumberIsRefused()
    {
        // The configuration-file form of the 1.333x trap: a font size of "8" could be
        // 8 pt or 8 DIU. A config that accepted 8 would leave it unknowable which.
        var ex = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Length>("8", ConfigLoader.JsonOptions));
        Assert.Contains("unit", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DotsDependOnResolution()
    {
        Assert.Equal(915, Length.Parse("3in").ToDots(305));
        Assert.Equal(1525, Length.Parse("5in").ToDots(305));
        Assert.Equal(19, Length.Parse("0.0625in").ToDots(305));
    }
}

public sealed class ConfigurationTests
{
    [Fact]
    public void TheFixtureLoadsWithoutErrors()
    {
        LabelConfig config = Fixture.Load();
        Assert.Equal(["roomy", "small-footer", "standard"], config.Templates.Select(t => t.Id).Order());
        Assert.Equal(["north", "south"], config.Stations.Select(s => s.Id));
    }

    [Fact]
    public void TheStarterLoadsCleanAndWarnsOnlyOfWhatItsSetupAsks()
    {
        // What anyone downloading Gumption gets first. It loads without an error, and its
        // station asks, through its guided setup, only what a business must answer itself:
        // its products and who packed them (D15). A print log not made yet is no fault.
        LoadResult result = ConfigLoader.Load(Repo.StarterConfigPath);
        Assert.True(result.Ok, string.Join(Environment.NewLine, result.Issues));
        Assert.DoesNotContain(result.Issues, i => i.Severity == IssueSeverity.Error);
        Assert.Null(result.Config!.Branding);

        string[] warned = [.. result.Issues.Select(i => i.Where).Where(w => !w.EndsWith("$.printLog", StringComparison.Ordinal))];
        Assert.Equal(["stations/station.json $.values", "stations/station.json $.products.path"], warned);
    }

    [Fact]
    public void AnUnnamedColumnIsWarnedOfOnlyWhenTheListHasNoneHeadedForTheField()
    {
        // The sample names no columns: its headers are the fields' own names.
        (LabelConfig config, StationProfile station) = Repo.LoadStarter();
        Assert.Empty(station.Products.Columns);
        Assert.DoesNotContain(ConfigLoader.Validate(config), i => i.Where.EndsWith("$.products.columns", StringComparison.Ordinal));

        using var temp = new TempFolder();
        File.WriteAllText(temp.File("items.csv"), "code,title\n1,One\n");
        station.Products.Path = temp.File("items.csv");

        Assert.Equal(
            ["no column is mapped to \"itemNumber\", and the list has none headed \"itemNumber\"", "no column is mapped to \"name\", and the list has none headed \"name\""],
            ConfigLoader.Validate(config).Where(i => i.Where.EndsWith("$.products.columns", StringComparison.Ordinal)).Select(i => i.Message));
    }

    [Fact]
    public void TheStarterWithItsSampleProductsPrintsEveryProductOnEveryDesign()
    {
        // The starter as its setup leaves it when the made-up sample is chosen: it prints.
        (LabelConfig config, StationProfile station) = Repo.LoadStarter();
        var renderer = new Rendering.LabelRenderer(config);
        IReadOnlyList<Product> products = ProductLoader.Load(config, station).Products;
        Assert.Equal(4, products.Count);

        foreach (TemplateSpec template in config.Templates)
        {
            foreach (Product product in products)
            {
                Rendering.LabelRender r = renderer.Render(station, template, product, DateTime.Today);
                Assert.True(r.Printable, $"{template.Id} / {product.Name}: {string.Join("; ", r.Problems.Select(p => $"{p.ZoneId}: {p.Detail}"))}");
            }
        }
    }

    [Fact]
    public void AFilterThatIsNotARegularExpressionIsALoadErrorNotAStationCrash()
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        north.Products.Include["status"] = "^(1 ";
        north.Products.IncludeAny["dept"] = "^(1 ";
        north.Products.Facts!.Expect["label"] = "[house";

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where == "stations[north].products.include[status]");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where == "stations[north].products.includeAny[dept]");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where == "stations[north].products.facts.expect[label]");
    }

    /// <summary>
    /// A site's patterns run on every station that follows it, so each is run so that it
    /// cannot hold one: a pattern needing backtracking, or too big to build, is refused at
    /// load, where it is published, and never reaches a station.
    /// </summary>
    [Theory]
    [InlineData("^(?!discontinued)", "negative lookahead")]
    [InlineData(@"^(a)\1$", "backreference")]
    [InlineData("(a{0,1000}){1000}", "10000")]
    public void AFilterAStationCouldNotRunInTimeIsALoadError(string pattern, string named)
    {
        LabelConfig config = Fixture.Load();
        config.FindStation("north")!.Products.Include["status"] = pattern;
        config.FindStation("north")!.Products.Facts!.Include["label"] = pattern;

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);
        ConfigIssue issue = Assert.Single(issues, i => i.Where == "stations[north].products.include[status]");
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Contains(named, issue.Message, StringComparison.Ordinal);
        Assert.Contains("match what to keep instead", issue.Message, StringComparison.Ordinal);
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where == "stations[north].products.facts.include[label]");
    }

    /// <summary>The patterns sites write are the kind it runs: anchors, alternation, classes, counts and (?i).</summary>
    [Theory]
    [InlineData("^1 ")]
    [InlineData("(?i)^(house)?$")]
    [InlineData("^(bagged|fudge)")]
    [InlineData(@"^\d{6}$")]
    [InlineData("^(?:12|14)$")]
    public void TheFiltersSitesWriteAreRun(string pattern)
    {
        Assert.Null(SitePattern.Problem(pattern));
    }

    [Theory]
    [InlineData(null, false, true)]
    [InlineData("https://github.com/someone/gumption", false, true)]
    [InlineData("http://updates.example/gumption", false, false)]
    [InlineData("HTTP://updates.example/gumption", false, false)]
    [InlineData("http://updates.example/gumption", true, true)]
    [InlineData(@"C:\Releases\Gumption", false, true)]
    [InlineData(@"\\server\share\gumption", false, true)]
    [InlineData(@"releases\gumption", false, false)]
    [InlineData("ftp://server/gumption", true, false)]
    [InlineData("", false, false)]
    public void AnUpdateSourceIsAWebAddressOrAFoldersFullPath(string? source, bool allowUnencrypted, bool valid)
    {
        LabelConfig config = Fixture.Load();
        Assert.True(config.Updates.Check);
        Assert.Null(config.Updates.Source);
        Assert.False(config.Updates.AllowUnencrypted);

        config.Updates.Source = source;
        config.Updates.AllowUnencrypted = allowUnencrypted;

        IReadOnlyList<ConfigIssue> issues = ConfigLoader.Validate(config);
        Assert.Equal(!valid, issues.Any(i => i.Severity == IssueSeverity.Error && i.Where == "updates.source"));
    }

    [Theory]
    [InlineData(24, true)]
    [InlineData(1, true)]
    [InlineData(1.5, true)]
    [InlineData(168, true)]
    [InlineData(0.5, false)]
    [InlineData(0, false)]
    [InlineData(-24, false)]
    [InlineData(169, false)]
    [InlineData(double.NaN, false)]
    public void ARunningStationLooksForUpdatesFromHourlyToWeekly(double hours, bool valid)
    {
        LabelConfig config = Fixture.Load();
        Assert.Equal(24, config.Updates.CheckHours);

        config.Updates.CheckHours = hours;

        ConfigIssue? issue = ConfigLoader.Validate(config).SingleOrDefault(i => i.Severity == IssueSeverity.Error && i.Where == "updates.checkHours");
        Assert.Equal(valid, issue is null);
        if (issue is not null)
        {
            Assert.Equal("must be from 1 to 168 hours (a week); to never look, set updates.check to false", issue.Message);
        }
    }

    [Fact]
    public void TemplateCodesArePerStation()
    {
        // The same code can name different designs at different stores.
        LabelConfig config = Fixture.Load();
        Assert.Equal("standard", config.FindStation("north")!.TemplateCodes["A"]);
        Assert.Equal("roomy", config.FindStation("south")!.TemplateCodes["A"]);
        Assert.Equal("standard", config.FindStation("south")!.TemplateCodes["B"]);
    }

    internal static IReadOnlyList<ConfigIssue> ValidateZone(string zoneJson)
    {
        string json = $$"""
        {
          "stocks": [ { "id": "s", "width": "3in", "height": "5in" } ],
          "templates": [ { "id": "t", "name": "t", "stock": "s", "zones": [ {{zoneJson}} ] } ],
          "stations": []
        }
        """;
        LoadResult result = ConfigLoader.Parse(json, Repo.Root);
        Assert.NotNull(result.Config);
        return result.Issues.Where(i => i.Where.StartsWith("templates", StringComparison.Ordinal)).ToList();
    }

    private const string Arial = """{ "family": "Arial", "expectFile": "arial.ttf" }""";

    [Fact]
    public void ARegulatedZoneIsValidWithoutAMinimumSize()
    {
        var issues = ValidateZone($$"""{ "id": "i", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "{ingredients}", "regulated": true, "face": {{Arial}} }""");
        Assert.DoesNotContain(issues, i => i.Severity == IssueSeverity.Error);
    }

    [Fact]
    public void ARegulatedZoneRefusesAConfiguredMinimumSize()
    {
        // An auto-fit range of 4-8 pt is the usual way ingredient lists end up illegal.
        var issues = ValidateZone($$"""{ "id": "i", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "x", "regulated": true, "minSize": "4pt", "maxSize": "8pt", "face": {{Arial}} }""");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".minSize", StringComparison.Ordinal));
    }

    [Fact]
    public void ARegulatedZoneRefusesALetterHeightBelowOneSixteenth()
    {
        var issues = ValidateZone($$"""{ "id": "i", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "x", "regulated": true, "minLetterHeight": "0.03125in", "face": {{Arial}} }""");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".minLetterHeight", StringComparison.Ordinal));
    }

    [Fact]
    public void ARegulatedZoneRefusesAFallbackFace()
    {
        var issues = ValidateZone("""
            { "id": "i", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "x", "regulated": true,
              "face": { "family": "Arial", "expectFile": "arial.ttf",
                        "fallback": { "family": "Segoe UI", "expectFile": "segoeui.ttf" } } }
            """);
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".fallback", StringComparison.Ordinal));
    }

    [Fact]
    public void ARegulatedZoneCatchesAFamilyStringThatResolvesToAnotherFace()
    {
        // WPF reads trailing words of a family string as style names: "Arial Bold" is
        // the bold face, whatever weight the zone says. Bold has different metrics, so
        // a different legal floor -- the loader says which family and face it got (D16).
        var issues = ValidateZone("""
            { "id": "i", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "x", "regulated": true,
              "face": { "family": "Arial Bold" } }
            """);
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error &&
            i.Message.Contains("WPF read its last words as a style of \"Arial\"", StringComparison.Ordinal) &&
            i.Message.Contains("arialbd.ttf", StringComparison.Ordinal));
    }

    [Fact]
    public void ARegulatedZoneNamesNoFontFile()
    {
        // The face is known by what it says it is, and measured as it is (D16).
        var issues = ValidateZone("""
            { "id": "i", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "{ingredients}", "regulated": true,
              "face": { "family": "Noto Sans", "source": "gumption" } }
            """);
        Assert.Empty(issues);
    }

    [Fact]
    public void ARegulatedFaceFromAnotherFileOrVersionIsNotedNotRefused()
    {
        // Windows treats as Arial whatever file its registry names for it, and a font copied
        // in from another computer is often registered as "Copy of arial.ttf". That face is
        // what every program there prints; refusing it refused a correct label (D16).
        var issues = ValidateZone("""
            { "id": "i", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "x", "regulated": true,
              "face": { "family": "Arial", "expectFile": "copy of arial.ttf", "expectVersion": "Version 2.90" } }
            """);
        Assert.DoesNotContain(issues, i => i.Severity == IssueSeverity.Error);
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Warning && i.Where.EndsWith(".face.expectFile", StringComparison.Ordinal) &&
            i.Message.Contains("arial.ttf, not copy of arial.ttf", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Warning && i.Where.EndsWith(".face.expectVersion", StringComparison.Ordinal));
    }

    [Fact]
    public void AFaceFromGumptionMustBeOneGumptionShips()
    {
        var issues = ValidateZone("""
            { "id": "i", "x": "0in", "y": "0in", "width": "2in", "height": "1in", "text": "x", "regulated": true,
              "face": { "family": "Arial", "source": "gumption" } }
            """);
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error &&
            i.Message.StartsWith("'Arial' is not one of Gumption's own fonts (Noto Sans)", StringComparison.Ordinal));
    }

    [Fact]
    public void TheStarterPrintsInGumptionsOwnFontsAlone()
    {
        // The starter has to work for anyone, so it names no font a computer may lack or
        // have in another version (D16).
        (LabelConfig config, _) = Repo.LoadStarter();
        FaceConfig[] faces = [.. config.Templates.SelectMany(t => t.Zones).Select(z => z.Face).OfType<FaceConfig>()];

        Assert.NotEmpty(faces);
        Assert.All(faces, face => Assert.Equal(Gumption.Typography.FontSource.Gumption, face.Source));
        Assert.All(faces, face => Assert.Null(face.Fallback));
    }

    [Fact]
    public void AZoneOutsideTheStockIsAnError()
    {
        var issues = ValidateZone($$"""{ "id": "i", "x": "2.5in", "y": "0in", "width": "1in", "height": "1in", "text": "x", "size": "8pt", "face": {{Arial}} }""");
        Assert.Contains(issues, i => i.Severity == IssueSeverity.Error && i.Message.Contains("past the", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(366)]
    public void ANumberOfDaysNoListCouldShowIsAnError(int days)
    {
        LabelConfig config = Fixture.Load();
        config.FindStation("north")!.PackDaysBack = days;
        ConfigIssue issue = Assert.Single(ConfigLoader.Validate(config), i => i.Where == "stations[north].packDaysBack");
        Assert.Equal((IssueSeverity.Error, $"{days} is not a number of days from 0 to 365"), (issue.Severity, issue.Message));
    }
}
