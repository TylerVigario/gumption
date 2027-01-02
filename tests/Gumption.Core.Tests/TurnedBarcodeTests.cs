using Gumption.Configuration;
using Gumption.Data;
using Gumption.Rendering;
using Xunit;
using ZXing;
using ZXing.Common;

namespace Gumption.Tests;

/// <summary>A barcode prints turned a quarter either way, and is measured by its bars, whichever way they lie (D89).</summary>
public sealed class TurnedBarcodeTests
{
    private const int Dpi = 300;

    public static TheoryData<BarcodeSymbology, string, BarcodeFormat, int> EachKindEachWay()
    {
        var data = new TheoryData<BarcodeSymbology, string, BarcodeFormat, int>();
        foreach (int degrees in new[] { 90, 270 })
        {
            data.Add(BarcodeSymbology.Code39, "100001", BarcodeFormat.CODE_39, degrees);
            data.Add(BarcodeSymbology.Code128, "ITEM-100001", BarcodeFormat.CODE_128, degrees);
            data.Add(BarcodeSymbology.Ean13, "400638133393", BarcodeFormat.EAN_13, degrees);
            data.Add(BarcodeSymbology.UpcA, "03600029145", BarcodeFormat.UPC_A, degrees);
            data.Add(BarcodeSymbology.QrCode, "https://example.com/p/100001", BarcodeFormat.QR_CODE, degrees);
            data.Add(BarcodeSymbology.DataMatrix, "100001", BarcodeFormat.DATA_MATRIX, degrees);
            data.Add(BarcodeSymbology.Gs1Code128, "(01)09521234543213", BarcodeFormat.CODE_128, degrees);
            data.Add(BarcodeSymbology.Gs1DataMatrix, "(01)09521234543213", BarcodeFormat.DATA_MATRIX, degrees);
        }

        return data;
    }

    /// <summary>
    /// The whole label turned on the table: every dot of it, on a label whose sides and
    /// margins all differ, so that a barcode a dot out, mirrored or turned the other way fails.
    /// </summary>
    [Theory]
    [MemberData(nameof(EachKindEachWay))]
    public void ItIsTheUprightOneTurnedDotForDot(BarcodeSymbology symbology, string data, BarcodeFormat format, int degrees)
    {
        const double Wide = 3, High = 2, X = 0.13, Y = 0.21, W = 2.71, H = 1.61;
        MonoBitmap upright = Drawn(Wide, High, Code(symbology, data, X, Y, W, H));
        ZoneSpec turnedCode = degrees == 90 ? Code(symbology, data, High - Y - H, X, H, W) : Code(symbology, data, Y, Wide - X - W, H, W);
        turnedCode.Rotate = degrees;
        MonoBitmap turned = Drawn(High, Wide, turnedCode);

        Assert.Equal((upright.Height, upright.Width), (turned.Width, turned.Height));
        int dots = 0;
        for (int y = 0; y < upright.Height; y++)
        {
            for (int x = 0; x < upright.Width; x++)
            {
                bool there = degrees == 90 ? turned[upright.Height - 1 - y, x] : turned[y, upright.Width - 1 - x];
                Assert.True(upright[x, y] == there, $"the dot at {x}, {y}");
                dots += upright[x, y] ? 1 : 0;
            }
        }

        Assert.True(dots > 1000, "nothing was drawn");
        Assert.Equal(Read(upright, format), Read(turned, format));
    }

    /// <summary>What it needs is along its bars: a tall narrow element holds one turned, and a wide short one does not.</summary>
    [Theory]
    [InlineData(BarcodeSymbology.Code39, 0, 1.6, 0.4, null)]
    [InlineData(BarcodeSymbology.Code39, 0, 0.4, 1.6, "; the zone is 120")]
    [InlineData(BarcodeSymbology.Code39, 90, 0.4, 1.6, null)]
    [InlineData(BarcodeSymbology.Code39, 270, 0.4, 1.6, null)]
    [InlineData(BarcodeSymbology.Code39, 90, 1.6, 0.4, "; it is turned, and the zone is 120 tall")]
    [InlineData(BarcodeSymbology.Code128, 270, 1.6, 0.4, "; it is turned, and the zone is 120 tall")]
    [InlineData(BarcodeSymbology.QrCode, 0, 0.5, 1.6, "; the zone is 150x480")]
    [InlineData(BarcodeSymbology.QrCode, 90, 0.5, 1.6, "; the zone is 480x150, turned")]
    public void ItNeedsRoomAlongItsBars(BarcodeSymbology symbology, int degrees, double width, double height, string? ends)
    {
        ZoneSpec code = Code(symbology, "100001", 0.1, 0.1, width, height);
        code.Rotate = degrees;
        ZoneOutcome outcome = Render(2, 2, code).Zones.Single();

        Assert.Equal(ends is null ? ZoneStatus.Drawn : ZoneStatus.Refused, outcome.Status);
        if (ends is not null)
        {
            Assert.EndsWith(ends, outcome.Detail, StringComparison.Ordinal);
        }
    }

    /// <summary>Exactly long enough is enough, and a dot less is not, with the clear space still kept at both ends.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(90)]
    [InlineData(270)]
    public void ItsClearSpaceIsKeptAtItsEnds(int degrees)
    {
        // A UPC-A is 95 bars and spaces, with 11 clear at each end: 117, of 3 dots at 0.01 in.
        foreach ((int dots, bool fits) in new[] { (351, true), (350, false) })
        {
            (double w, double h) = degrees == 0 ? (dots / 300.0, 0.5) : (0.5, dots / 300.0);
            ZoneSpec code = Code(BarcodeSymbology.UpcA, "03600029145", 0, 0, w, h);
            code.Rotate = degrees;
            LabelRender render = Render(2, 2, code);
            Assert.Equal(fits, render.Printable);
            if (fits)
            {
                int[] black = [.. Enumerable.Range(0, 600).Where(at => degrees == 0 ? render.Bitmap![at, 75] : render.Bitmap![75, at])];
                Assert.Equal((33, 317), (black[0], black[^1]));
            }
        }
    }

    /// <summary>With room to spare it is in the middle of its element, so the clear space is as much at one end as the other.</summary>
    [Theory]
    [InlineData(BarcodeSymbology.Code39, 0)]
    [InlineData(BarcodeSymbology.Code39, 90)]
    [InlineData(BarcodeSymbology.Code39, 270)]
    [InlineData(BarcodeSymbology.Code128, 0)]
    [InlineData(BarcodeSymbology.Code128, 90)]
    [InlineData(BarcodeSymbology.Code128, 270)]
    public void ItIsInTheMiddle(BarcodeSymbology symbology, int degrees)
    {
        ZoneSpec code = degrees == 0 ? Code(symbology, "100001", 0, 0, 2, 0.5) : Code(symbology, "100001", 0, 0, 0.5, 2);
        code.Rotate = degrees;
        MonoBitmap label = Drawn(2, 2, code);
        int[] black = [.. Enumerable.Range(0, 600).Where(at => degrees == 0 ? label[at, 75] : label[75, at])];
        Assert.InRange(black[0] - (599 - black[^1]), -1, 1);
    }

    /// <summary>GS1's table is of bars, so a turned one is told of its own, and where on the element to change them.</summary>
    [Theory]
    [InlineData(90)]
    [InlineData(270)]
    public void ARegistersAdviceIsOfTheBars(int degrees)
    {
        ZoneSpec code = Code(BarcodeSymbology.UpcA, "03600029145", 0, 0, 1.2, 0.5);
        Assert.Equal(
            "A register may not scan this barcode. The bars are 0.5 in tall. GS1 asks for 0.72 in where the narrow ones are 0.01 in wide, " +
            "so that a register reads them whichever way the package is turned.", RegisterBarcode.Advice(code, Dpi));

        (code.Width, code.Height, code.Rotate) = (code.Height, code.Width, degrees);
        Assert.Equal(
            "A register may not scan this barcode. The bars are 0.5 in tall, which is the element's width, since it is turned. GS1 asks for 0.72 in " +
            "where the narrow ones are 0.01 in wide, so that a register reads them whichever way the package is turned.", RegisterBarcode.Advice(code, Dpi));

        (code.Width, code.Height) = (Length.FromInches(0.72), Length.FromInches(1.1));
        Assert.Equal(
            "A register may not scan this barcode. The element is 1.1 in tall, and the bars with the clear space a scanner needs beside them take 1.18 in.",
            RegisterBarcode.Advice(code, Dpi));

        code.Height = Length.FromInches(1.18);
        Assert.Null(RegisterBarcode.Advice(code, Dpi));
    }

    [Theory]
    [InlineData(0, 3.8, 1.25, null)]
    [InlineData(0, 3.8, 0.5, "The bars are 0.5 in tall, and GS1 asks for 1.25 in on a case.")]
    [InlineData(90, 1.25, 3.8, null)]
    [InlineData(90, 0.5, 3.8, "The bars are 0.5 in tall, which is the element's width, since it is turned, and GS1 asks for 1.25 in on a case.")]
    [InlineData(270, 3.8, 0.5, null)]
    public void ACasesAdviceIsOfTheBars(int degrees, double width, double height, string? says)
    {
        ZoneSpec code = Code(BarcodeSymbology.Gs1Code128, "(01)09521234543213", 0, 0, width, height);
        code.NarrowBar = Length.FromInches(0.02);
        code.Rotate = degrees;
        ZoneSpec text = Code(BarcodeSymbology.Code39, $"{{{Fields.Gs1Barcode.Field}}}", 0, 0, 1, 1);
        (text.Id, text.Type) = ("text", ZoneType.Text);
        string? advice = CaseBarcode.Advice(new TemplateSpec { Id = "t", Name = "t", StockId = "s", Zones = [code, text] }, code, Dpi);

        Assert.Equal(says is null, advice is null);
        Assert.Contains(says ?? string.Empty, advice ?? string.Empty, StringComparison.Ordinal);
    }

    /// <summary>A turn that cannot be made is refused, as text's is, and one on what never turns is said to be ignored.</summary>
    [Theory]
    [InlineData(ZoneType.Barcode, 90, null, "")]
    [InlineData(ZoneType.Barcode, 270, null, "")]
    [InlineData(ZoneType.Barcode, 180, IssueSeverity.Error, "180 is not supported; use 0, 90 or 270")]
    [InlineData(ZoneType.Text, 45, IssueSeverity.Error, "45 is not supported; use 0, 90 or 270")]
    [InlineData(ZoneType.Box, 0, null, "")]
    [InlineData(ZoneType.Box, 90, IssueSeverity.Warning, "only text and barcodes turn, so this is ignored and the element prints upright")]
    [InlineData(ZoneType.Image, 90, IssueSeverity.Warning, "only text and barcodes turn, so this is ignored and the element prints upright")]
    [InlineData(ZoneType.NutritionFacts, 270, IssueSeverity.Warning, "only text and barcodes turn, so this is ignored and the element prints upright")]
    public void WhatCannotTurnSaysSo(ZoneType type, int degrees, IssueSeverity? severity, string says)
    {
        ZoneSpec zone = Code(BarcodeSymbology.Code39, "100001", 0.1, 0.1, 0.5, 1.5);
        (zone.Type, zone.Rotate) = (type, degrees);
        ConfigIssue[] issues = [.. ConfigLoader.Validate(Design(2, 2, zone).Config).Where(i => i.Where.EndsWith(".rotate", StringComparison.Ordinal))];

        Assert.Equal(severity is null ? [] : new[] { (severity.Value, says) }, issues.Select(i => (i.Severity, i.Message)));
    }

    /// <summary>Text the law sets a size for is fitted upright, so it is not turned.</summary>
    [Fact]
    public void RegulatedTextDoesNotTurn()
    {
        ZoneSpec zone = Code(BarcodeSymbology.Code39, "{ingredients}", 0.1, 0.1, 0.5, 1.5);
        (zone.Type, zone.Regulated, zone.Rotate) = (ZoneType.Text, true, 90);
        zone.Face = new FaceConfig { Family = "Arial" };
        ConfigIssue issue = Assert.Single(ConfigLoader.Validate(Design(2, 2, zone).Config), i => i.Where.EndsWith(".rotate", StringComparison.Ordinal));
        Assert.Equal((IssueSeverity.Error, "rotation is supported on unregulated zones only; the regulated fitter works on upright text"), (issue.Severity, issue.Message));
    }

    private static ZoneSpec Code(BarcodeSymbology symbology, string data, double x, double y, double width, double height) => new()
    {
        Id = "code",
        Type = ZoneType.Barcode,
        Symbology = symbology,
        Text = data,
        NarrowBar = Length.FromInches(symbology is BarcodeSymbology.QrCode or BarcodeSymbology.DataMatrix or BarcodeSymbology.Gs1DataMatrix ? 0.03 : 0.01),
        X = Length.FromInches(x),
        Y = Length.FromInches(y),
        Width = Length.FromInches(width),
        Height = Length.FromInches(height),
    };

    private static (LabelConfig Config, TemplateSpec Template) Design(double width, double height, ZoneSpec zone)
    {
        var station = new StationProfile
        {
            Id = "test", Name = "Test", Template = "t", Printer = new PrinterProfile { Dpi = Dpi }, Products = new ProductSourceSpec { Path = "unused.csv" },
        };
        var stock = new StockSpec { Id = "s", Width = Length.FromInches(width), Height = Length.FromInches(height) };
        var template = new TemplateSpec { Id = "t", Name = "t", StockId = "s", Zones = [zone] };
        var config = new LabelConfig { Stocks = [stock], Templates = [template], Stations = [station], BaseDirectory = Repo.Root };
        config.ResolveStocks();
        return (config, template);
    }

    private static LabelRender Render(double width, double height, ZoneSpec zone)
    {
        (LabelConfig config, TemplateSpec template) = Design(width, height, zone);
        var product = new Product("100001", new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["itemNumber"] = "100001", ["name"] = "Sample" },
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), []);
        return new LabelRenderer(config).Render(config.Stations[0], template, product, new DateTime(2027, 1, 2));
    }

    private static MonoBitmap Drawn(double width, double height, ZoneSpec zone)
    {
        LabelRender render = Render(width, height, zone);
        Assert.True(render.Printable, string.Join("; ", render.Problems.Select(p => p.Detail)));
        return render.Bitmap!;
    }

    private static string Read(MonoBitmap bitmap, BarcodeFormat format)
    {
        byte[] gray = new byte[bitmap.Width * bitmap.Height];
        for (int i = 0; i < gray.Length; i++)
        {
            gray[i] = bitmap[i % bitmap.Width, i / bitmap.Width] ? (byte)0 : (byte)255;
        }

        var source = new RGBLuminanceSource(gray, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.Gray8);
        Result? read = new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { format },
            [DecodeHintType.TRY_HARDER] = true,
        });
        Assert.NotNull(read);
        Assert.Equal(format, read.BarcodeFormat);
        return read.Text;
    }
}
