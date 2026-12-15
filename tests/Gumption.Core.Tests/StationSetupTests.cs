using Gumption.Configuration;
using Xunit;

namespace Gumption.Tests;

/// <summary>Whether a station is ready to print its own labels (D15), read from what is set and never recorded.</summary>
public class StationSetupTests
{
    [Fact]
    public void TheStarterAsShippedAsksForItsListItsPackerLineAndItsPrinter()
    {
        (LabelConfig config, StationProfile station) = Repo.LoadStarter(setUp: false);

        Assert.Equal(
            [
                "\"Label station\" has no product list.",
                "\"Label station\" has no packedBy, which the design \"Product label 4 x 6\" prints in its regulated line \"packer\".",
                "This computer has no printer, and has not chosen to write pictures of the labels instead.",
            ],
            StationSetup.Gaps(config, station).Select(g => g.ToString()));
        Assert.True(SampleProducts.In(config), "the starter offers its made-up sample products");
    }

    [Fact]
    public void TheStarterWithTheSampleAndAPackerLineNeedsOnlyItsPrinterChosen()
    {
        (LabelConfig config, StationProfile station) = Starter();

        SetupGap gap = Assert.Single(StationSetup.Gaps(config, station));

        Assert.Equal(SetupStep.Printer, gap.Step);
        Assert.Equal("This computer has no printer, and has not chosen to write pictures of the labels instead.", gap.ToString());
    }

    [Theory]
    [InlineData(PrinterOutput.Png, null, null)]
    [InlineData(PrinterOutput.File, null, null)]
    [InlineData(PrinterOutput.Auto, "Label printer", null)]
    [InlineData(PrinterOutput.Spooler, "Label printer", null)]
    [InlineData(PrinterOutput.Driver, "Label printer", null)]
    [InlineData(PrinterOutput.Tcp, null, "192.0.2.10")]
    public void APrinterOrPicturesChosenAsSuchIsReady(PrinterOutput output, string? queue, string? host)
    {
        (LabelConfig config, StationProfile station) = Starter();
        station.Printer = new PrinterProfile { Output = output, Queue = queue, Host = host };

        Assert.Empty(StationSetup.Gaps(config, station));
    }

    [Theory]
    [InlineData(PrinterOutput.Auto)]
    [InlineData(PrinterOutput.Spooler)]
    [InlineData(PrinterOutput.Driver)]
    [InlineData(PrinterOutput.Tcp)]
    public void AutomaticWithNoQueueWritesPicturesNobodyChose(PrinterOutput output)
    {
        (LabelConfig config, StationProfile station) = Starter();
        station.Printer = new PrinterProfile { Output = output, Queue = " ", Host = " " };

        Assert.Equal([SetupStep.Printer], StationSetup.Gaps(config, station).Select(g => g.Step));
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void AStationWithNoProductListIsAskedForOne(string path)
    {
        (LabelConfig config, StationProfile station) = Ready();
        station.Products.Path = path;

        SetupGap gap = Assert.Single(StationSetup.Gaps(config, station));

        Assert.Equal(SetupStep.Products, gap.Step);
        Assert.Equal("\"Label station\" has no product list.", gap.Message);
    }

    [Fact]
    public void AListWithNoItemNumberColumnIsAskedWhichHoldsIt()
    {
        using var temp = new TempFolder();
        (LabelConfig config, StationProfile station) = Ready();
        File.WriteAllText(temp.File("items.csv"), "code,name\n1,One\n");
        station.Products.Path = temp.File("items.csv");
        station.Products.Columns.Remove("itemNumber");

        SetupGap gap = Assert.Single(StationSetup.Gaps(config, station));

        Assert.Equal(SetupStep.Products, gap.Step);
        Assert.Equal("\"Label station\" has no column of its product list for the item number.", gap.Message);
    }

    [Fact]
    public void AListWithAColumnNamedForTheItemNumberNeedsNoMapping()
    {
        using var temp = new TempFolder();
        (LabelConfig config, StationProfile station) = Ready();
        File.WriteAllText(temp.File("items.csv"), "itemNumber,name\n1,One\n");
        station.Products.Path = temp.File("items.csv");
        station.Products.Columns.Remove("itemNumber");

        Assert.Empty(StationSetup.Gaps(config, station));
    }

    [Fact]
    public void AListThatCannotBeReadIsALoadErrorNotAStepToAnswerAgain()
    {
        using var temp = new TempFolder();
        (LabelConfig config, StationProfile station) = Ready();
        station.Products.Path = temp.File("gone.csv");
        station.Products.Columns.Remove("itemNumber");

        Assert.Empty(StationSetup.Gaps(config, station));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AStationWithNoPackerLineIsAskedForIt(bool emptyRatherThanMissing)
    {
        (LabelConfig config, StationProfile station) = Ready();
        if (emptyRatherThanMissing)
        {
            station.Values["packedBy"] = " ";
        }
        else
        {
            station.Values.Remove("packedBy");
        }

        SetupGap gap = Assert.Single(StationSetup.Gaps(config, station));

        Assert.Equal(SetupStep.Values, gap.Step);
        Assert.Equal("\"Label station\" has no packedBy, which the design \"Product label 4 x 6\" prints in its regulated line \"packer\".", gap.Message);
        Assert.Equal(["packedBy"], StationSetup.RegulatedValues(config, station));
    }

    [Fact]
    public void AValueOnlyAnUnregulatedLineNamesIsNotAsked()
    {
        (LabelConfig config, StationProfile station) = Ready();
        station.Values.Remove("packedBy");
        foreach (ZoneSpec zone in config.Templates.SelectMany(t => t.Zones).Where(z => z.Id == "packer"))
        {
            zone.Regulated = false;
        }

        Assert.Empty(StationSetup.Gaps(config, station));
        Assert.Empty(StationSetup.RegulatedValues(config, station));
    }

    [Fact]
    public void EveryGapIsSaidAtOnceInTheSetupsOrder()
    {
        (LabelConfig config, StationProfile station) = Starter();
        station.Products.Path = string.Empty;
        station.Values.Clear();

        Assert.Equal([SetupStep.Products, SetupStep.Values, SetupStep.Printer], StationSetup.Gaps(config, station).Select(g => g.Step));
    }

    [Fact]
    public void ASiteWithNoStationIsAskedForOne()
    {
        (LabelConfig config, _) = Starter();
        config.Stations.Clear();

        SetupGap gap = Assert.Single(StationSetup.Gaps(config, null));

        Assert.Equal(SetupStep.Station, gap.Step);
        Assert.Equal("The site has no stations yet.", gap.Message);
    }

    [Fact]
    public void OfSeveralStationsTheFirstIsNotTakenForAComputerThatDidNotChoose()
    {
        LoadResult loaded = ConfigLoader.Load(Fixture.ConfigPath);
        LabelConfig config = loaded.Config!;
        StationProfile first = config.Stations[0];

        Assert.Same(first, StationSetup.Chosen(config, first, "north"));
        Assert.Null(StationSetup.Chosen(config, first, null));
        config.Stations.RemoveAt(1);
        Assert.Same(first, StationSetup.Chosen(config, first, null));

        config.Stations.Add(DesignStore.Clone(first));
        SetupGap gap = Assert.Single(StationSetup.Gaps(config, null));
        Assert.Equal("This computer has not chosen which of the site's 2 stations it is.", gap.Message);
    }

    /// <summary>The starter's station with the sample products and a packer line, as a computer that has just answered those runs it: no printer chosen.</summary>
    private static (LabelConfig Config, StationProfile Station) Starter() => Repo.LoadStarter();

    /// <summary>The starter's station with pictures chosen for its printer: ready.</summary>
    private static (LabelConfig Config, StationProfile Station) Ready()
    {
        (LabelConfig config, StationProfile station) = Starter();
        station.Printer = new PrinterProfile { Output = PrinterOutput.Png };
        Assert.Empty(StationSetup.Gaps(config, station));
        return (config, station);
    }
}
