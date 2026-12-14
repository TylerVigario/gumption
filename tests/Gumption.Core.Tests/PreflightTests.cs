using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

public class PreflightTests
{
    private const string NoPacker =
        "packer: this station has no packedBy, so this regulated line does not print; set it on the Design screen's Station tab";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStationWithNoPackerLineIsToldEveryLabelPrintsWithoutOne(bool emptyRatherThanMissing)
    {
        (LabelConfig config, StationProfile station, IReadOnlyList<Product> products) = Starter();
        if (emptyRatherThanMissing)
        {
            station.Values["packedBy"] = string.Empty;
        }
        else
        {
            station.Values.Remove("packedBy");
        }

        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, station, products);

        Assert.Equal(4, rows.Count);
        Assert.All(rows, row =>
        {
            Assert.Equal(PreflightStatus.Review, row.Status);
            Assert.Contains(NoPacker, row.Findings);
        });
    }

    [Fact]
    public void TheConfigurationWarnsOfAStationWithNoPackerLine()
    {
        (LabelConfig config, StationProfile station, _) = Starter();
        Assert.DoesNotContain(ConfigLoader.Validate(config), i => i.Where.EndsWith("$.values", StringComparison.Ordinal));

        station.Values.Remove("packedBy");

        ConfigIssue warning = Assert.Single(ConfigLoader.Validate(config), i => i.Where == "stations/station.json $.values");
        Assert.Equal(IssueSeverity.Warning, warning.Severity);
        Assert.Equal("no packedBy, which design \"product-4x6\" prints in its regulated line \"packer\", so its labels print without that line", warning.Message);
    }

    [Fact]
    public void AStationWithItsPackerLineIsToldNothingOfIt()
    {
        (LabelConfig config, StationProfile station, IReadOnlyList<Product> products) = Starter();

        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, station, products);

        Assert.All(rows, row => Assert.DoesNotContain(row.Findings, f => f.StartsWith("packer:", StringComparison.Ordinal)));
    }

    [Fact]
    public void AnEmptyLineThatIsNotRegulatedIsLeftToHideItself()
    {
        (LabelConfig config, StationProfile station, IReadOnlyList<Product> products) = Starter();
        station.Values.Remove("packedBy");
        foreach (TemplateSpec template in config.Templates)
        {
            foreach (ZoneSpec zone in template.Zones.Where(z => z.Id == "packer"))
            {
                zone.Regulated = false;
            }
        }

        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, station, products);

        Assert.All(rows, row => Assert.DoesNotContain(NoPacker, row.Findings));
    }

    private static (LabelConfig Config, StationProfile Station, IReadOnlyList<Product> Products) Starter()
    {
        LoadResult result = ConfigLoader.Load(Repo.StarterConfigPath);
        Assert.True(result.Ok, string.Join(Environment.NewLine, result.Issues));
        LabelConfig config = result.Config!;
        StationProfile station = config.Stations.Single();
        Assert.True(station.Values.ContainsKey("packedBy"), "the starter's station prints a packer line");
        return (config, station, ProductLoader.Load(config, station).Products);
    }
}
