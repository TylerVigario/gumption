using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

public class PreflightTests
{
    private const string NoPacker =
        "packer: this station has no packedBy, so this regulated line does not print; set it in the station's setup, Set up this station in its menu, or on Stations";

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

    /// <summary>
    /// What stops labels first, then the reason with the most products, in the list's order
    /// within each. A label that cannot print is under what stops it alone (D53, D58).
    /// </summary>
    [Fact]
    public void FindingsAreGroupedByReasonTheWorstFirst()
    {
        PreflightReason[] reasons =
        [
            .. Preflight.ByReason(
            [
                Row("1", PreflightStatus.Ok),
                Row("2", PreflightStatus.Review, "no allergens"),
                Row("3", PreflightStatus.Review, "no price", "no allergens; give it some"),
                Row("4", PreflightStatus.Blocked, "ingredients: does not fit; 300 characters need more", "no allergens") with { Stops = ["ingredients: does not fit; 300 characters need more"] },
                Row("5", PreflightStatus.Blocked, "ingredients: does not fit; 280 characters need more") with { Stops = ["ingredients: does not fit; 280 characters need more"] },
                Row("6", PreflightStatus.Blocked, "no weight") with { Stops = ["no weight"] },
            ]),
        ];

        Assert.Equal(
            [
                (PreflightStatus.Blocked, "ingredients: does not fit", "4 5"),
                (PreflightStatus.Blocked, "no weight", "6"),
                (PreflightStatus.Review, "no allergens", "2 3"),
                (PreflightStatus.Review, "no price", "3"),
            ],
            reasons.Select(r => (r.Status, r.Brief, string.Join(' ', r.Products.Select(p => p.Product.Code)))));
        Assert.Equal("ingredients: does not fit; 280 characters need more", reasons[0].Products[1].Finding);
        Assert.Empty(Preflight.ByReason([Row("1", PreflightStatus.Ok)]));

        static PreflightRow Row(string code, PreflightStatus status, params string[] findings) =>
            new(new Product(code, new() { ["name"] = code }, [], []), new TemplateSpec { Id = "bag", Name = "Bag", StockId = "bag" }, status, findings);
    }

    /// <summary>A text too long for its element is one reason for every product it is too long for, whatever each one's figures.</summary>
    [Fact]
    public void EveryTextTooLongForAnElementIsOneReason()
    {
        (LabelConfig config, StationProfile station, IReadOnlyList<Product> products) = Starter();
        TemplateSpec design = config.FindTemplate("product-4x6")!;
        design.Zones.Single(z => z.Id == "ingredients").Height = Length.Parse("0.03in");

        PreflightReason stopped = Preflight.ByReason(Preflight.Run(config, station, products, design))[0];

        Assert.Equal((PreflightStatus.Blocked, "ingredients: does not fit"), (stopped.Status, stopped.Brief));
        Assert.Equal(["100001", "100002", "100003"], stopped.Products.Select(p => p.Product.Code));
        Assert.Equal(3, stopped.Products.Select(p => p.Finding).Distinct().Count());
    }

    private static (LabelConfig Config, StationProfile Station, IReadOnlyList<Product> Products) Starter()
    {
        (LabelConfig config, StationProfile station) = Repo.LoadStarter();
        return (config, station, ProductLoader.Load(config, station).Products);
    }
}
