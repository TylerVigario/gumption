using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>A UPC-A or an EAN-13 is held to the size a register scans, as advice (D34).</summary>
public sealed class RegisterBarcodeTests
{
    /// <summary>GS1 General Specifications 26.0, table 5-60: what a label printer's dots make of a bar, and what is under its least.</summary>
    [Theory]
    [InlineData(203, 0.0066, "Narrow bars print 1 dot wide at 203 dpi: 0.0049 in.", false)]
    [InlineData(203, 0.01, "Narrow bars print 2 dots wide at 203 dpi: 0.0099 in.", true)] // 75.76% in the table
    [InlineData(203, 0.013, "Narrow bars print 3 dots wide at 203 dpi: 0.0148 in.", true)]
    [InlineData(300, 0.0066, "Narrow bars print 2 dots wide at 300 dpi: 0.0067 in.", false)]
    [InlineData(300, 0.01, "Narrow bars print 3 dots wide at 300 dpi: 0.01 in.", true)]
    [InlineData(300, 0.013, "Narrow bars print 4 dots wide at 300 dpi: 0.0133 in.", true)]
    [InlineData(600, 0.0066, "Narrow bars print 4 dots wide at 600 dpi: 0.0067 in.", false)]
    [InlineData(600, 0.01, "Narrow bars print 6 dots wide at 600 dpi: 0.01 in.", true)]
    public void ABarIsWholeDotsAndNoNarrowerThanALabelPrinterMay(int dpi, double bar, string prints, bool wideEnough)
    {
        ZoneSpec zone = Upc(bar, height: 2, width: 3);
        Assert.Equal(prints, RegisterBarcode.BarSize(zone, dpi));
        Assert.Equal(wideEnough, RegisterBarcode.Advice(zone, dpi) is null);
    }

    /// <summary>The bar a new barcode starts with is one a register takes on every label printer.</summary>
    [Theory]
    [InlineData(203)]
    [InlineData(300)]
    [InlineData(305)]
    [InlineData(406)]
    [InlineData(600)]
    [InlineData(609)]
    public void ANewBarcodeStartsAtASizeARegisterTakes(int dpi) =>
        Assert.Null(RegisterBarcode.Advice(Upc(RegisterBarcode.StartingBar.Inches, height: 0.72, width: 1.2), dpi));

    /// <summary>What it says to set is enough, at any resolution: done, it says nothing more.</summary>
    [Theory]
    [InlineData(0.002)]
    [InlineData(0.05)]
    public void WhatItSaysToSetIsEnough(double bar)
    {
        foreach (int dpi in new[] { 150, 180, 203, 240, 300, 305, 360, 406, 600, 609, 1200 })
        {
            string advice = RegisterBarcode.Advice(Upc(bar, height: 2, width: 3), dpi)!;
            string set = advice.Split("set the narrow bar to ")[1].Split(' ')[0];
            Assert.True(RegisterBarcode.Advice(Upc(Length.Parse(set).Inches, height: 2, width: 3), dpi) is null, $"{dpi} dpi: {advice}");
        }
    }

    /// <summary>The table's heights go with its bars: 0.720 in at 0.0104, 0.900 at 0.0130 and 1.800 at 0.0260.</summary>
    [Theory]
    [InlineData(305, 0.013, 0.9, null)]
    [InlineData(305, 0.013, 0.72, "The bars are 0.72 in tall. GS1 asks for 0.91 in where the narrow ones are 0.0131 in wide, or 0.72 in at the narrowest,")]
    [InlineData(203, 0.013, 0.9, "The bars are 0.9 in tall. GS1 asks for 1.03 in where the narrow ones are 0.0148 in wide, or 0.72 in at the narrowest,")]
    [InlineData(203, 0.01, 0.72, null)]
    [InlineData(203, 0.01, 0.5, "The bars are 0.5 in tall. GS1 asks for 0.72 in where the narrow ones are 0.0099 in wide, so that")]
    public void WiderBarsAreTaller(int dpi, double bar, double height, string? says)
    {
        string? advice = RegisterBarcode.Advice(Upc(bar, height, width: 3), dpi);
        if (says is null)
        {
            Assert.Null(advice);
        }
        else
        {
            Assert.Contains(says, advice, StringComparison.Ordinal);
        }
    }

    /// <summary>A smaller barcode than GS1's ordinary least keeps that one's width in clear space, and one with its clear space set to none is said.</summary>
    [Fact]
    public void ClearSpaceIsPartOfTheWidth()
    {
        Assert.Contains("take 1.18 in.", RegisterBarcode.Advice(Upc(0.01, height: 1, width: 1.1), 203), StringComparison.Ordinal);

        ZoneSpec tight = Upc(0.013, height: 1, width: 1.3);
        tight.QuietZone = 0;
        Assert.Contains("take 1.49 in.", RegisterBarcode.Advice(tight, 305), StringComparison.Ordinal); // 95 bars and 9 each side
        tight.Symbology = BarcodeSymbology.Ean13;
        Assert.Contains("take 1.54 in.", RegisterBarcode.Advice(tight, 305), StringComparison.Ordinal); // 11 each side
    }

    /// <summary>A register may read these too, but GS1's table for registers has no size for them.</summary>
    [Theory]
    [InlineData(BarcodeSymbology.Code39, "Narrow bars print 1 dot wide")]
    [InlineData(BarcodeSymbology.Code128, "Narrow bars print 1 dot wide")]
    [InlineData(BarcodeSymbology.QrCode, "Squares print 1 dot wide")]
    [InlineData(BarcodeSymbology.DataMatrix, "Squares print 1 dot wide")]
    public void OtherBarcodesHaveNoSizeToBeHeldTo(BarcodeSymbology symbology, string prints)
    {
        ZoneSpec zone = Upc(0.0066, height: 0.2, width: 1);
        zone.Symbology = symbology;
        Assert.Null(RegisterBarcode.Advice(zone, 203));
        Assert.StartsWith(prints, RegisterBarcode.BarSize(zone, 203), StringComparison.Ordinal);
    }

    /// <summary>It is the design's, so it is said once, and no product is held or marked for it: nobody at the counter can change it.</summary>
    [Fact]
    public void ItIsSaidOnceForTheDesignAndHoldsNoProduct()
    {
        var stock = new StockSpec { Id = "s", Name = "s", Width = Length.FromInches(4), Height = Length.FromInches(2) };
        ZoneSpec small = Upc(0.0066, height: 0.4, width: 2);
        small.Text = "03600029145";
        var design = new TemplateSpec { Id = "t", Name = "t", StockId = "s", Stock = stock, Zones = [small] };
        var station = new StationProfile { Id = "a", Name = "A", Template = "t", Printer = new PrinterProfile { Dpi = 203 }, Products = new ProductSourceSpec { Path = string.Empty } };
        var config = new LabelConfig { Stocks = [stock], Templates = [design], Stations = [station] };
        Product[] products = [.. new[] { "1", "2" }.Select(code => new Product(code, new(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = code, ["name"] = "Nuts" }, new(StringComparer.OrdinalIgnoreCase), []))];

        IReadOnlyList<PreflightRow> rows = Preflight.Run(config, station, products, design);
        Assert.All(rows, r => Assert.NotEqual(PreflightStatus.Blocked, r.Status));
        Assert.DoesNotContain(rows.SelectMany(r => r.Findings), f => f.Contains("register", StringComparison.Ordinal));

        string summary = Preflight.Summary(rows, station);
        Assert.Equal(2, summary.Split("! code: A register may not scan this barcode.").Length);
    }

    private static ZoneSpec Upc(double bar, double height, double width) => new()
    {
        Id = "code",
        Type = ZoneType.Barcode,
        Symbology = BarcodeSymbology.UpcA,
        Text = "{upc}",
        X = Length.Zero,
        Y = Length.Zero,
        Width = Length.FromInches(width),
        Height = Length.FromInches(height),
        NarrowBar = Length.FromInches(bar),
    };
}
