using System.Text;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;
using ZXing;
using ZXing.Common;
using ZXing.OneD;

namespace Gumption.Tests;

/// <summary>Faces every Windows install has, so the tests run anywhere.</summary>
internal static class WindowsFaces
{
    public static FaceSpec Arial { get; } =
        FaceSpec.Explicit("Arial", "Arial", System.Windows.FontStretches.Normal, System.Windows.FontWeights.Normal, "arial.ttf");
}

public sealed class FloorTests
{
    [Fact]
    public void AtThePrintersResolutionTheFloorRoundsUpToWholeDots()
    {
        // 1/16" is 19.06 dots at 305 dpi; a glyph sized exactly to it can rasterise to
        // 19 and fall short. The enforced height is 20 dots.
        Points h = ComplianceRule.LetterHeightAtResolution(ComplianceRule.MinimumLetterHeight, 305);
        Assert.Equal(20.0 / 305.0, h.ToInches(), 9);
    }

    [Fact]
    public void ARequestedHeightBelowTheFloorIsRaisedNotHonoured()
    {
        FaceMetrics m = FaceMetrics.Read(WindowsFaces.Arial);
        Points general = ComplianceRule.MinimumPointSize(m, LetterCase.Mixed);
        Points lower = ComplianceRule.MinimumPointSize(m, LetterCase.Mixed, Points.FromInches(1.0 / 32.0));
        Assert.Equal(general.Value, lower.Value, 9);
    }

    [Fact]
    public void AHigherNetQuantityFloorRaisesTheSize()
    {
        FaceMetrics m = FaceMetrics.Read(WindowsFaces.Arial);
        Points general = ComplianceRule.MinimumPointSize(m, LetterCase.Mixed);
        Points eighth = ComplianceRule.MinimumPointSize(m, LetterCase.Mixed, Points.FromInches(1.0 / 8.0));
        Assert.Equal(general.Value * 2, eighth.Value, 6);
    }

    [Theory]
    [InlineData("Ingredients: sugar", LetterCase.Mixed)]
    [InlineData("MADE IN A FACILITY", LetterCase.AllCaps)]
    [InlineData("NET WT 7 OZ (198 g)", LetterCase.Mixed)]
    public void LetterCaseIsReadFromTheText(string text, LetterCase expected)
    {
        Assert.Equal(expected, ComplianceRule.LetterCaseOf(text));
    }
}

public sealed class RendererTests
{
    private static (LabelConfig Config, StationProfile Station, IReadOnlyList<Product> Products) North()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        return (config, station, ProductLoader.Load(config, station).Products);
    }

    [Fact]
    public void TheBitmapIsTheStockAtThePrintersResolution()
    {
        var (config, station, products) = North();
        LabelRender r = new LabelRenderer(config).Render(station, config.FindTemplate(station.Template)!, products[0], DateTime.Today);

        Assert.True(r.Printable, string.Join("; ", r.Problems.Select(p => p.Detail)));
        Assert.Equal(915, r.Bitmap!.Width);    // 3" at 305 dpi
        Assert.Equal(1525, r.Bitmap.Height);   // 5"
        Assert.True(r.Bitmap.BlackDots() > 1000);
    }

    /// <summary>What a screen reader is told a label says (D55): every word that prints, from the top down.</summary>
    [Fact]
    public void ALabelsWordsAreReadFromTheTopDown()
    {
        var (config, station, products) = North();
        LabelRender r = new LabelRenderer(config).Render(station, config.FindTemplate(station.Template)!, products[0], DateTime.Today, rasterize: false);

        int at = -1;
        foreach ((ZoneSpec zone, ZoneOutcome outcome) in r.Template.Zones.Zip(r.Zones).OrderBy(z => z.First.Y.ToDiu().Value).ThenBy(z => z.First.X.ToDiu().Value))
        {
            Assert.Equal(zone.Id, outcome.ZoneId);
            if (outcome is { Status: ZoneStatus.Drawn, Type: ZoneType.Text })
            {
                int next = r.Words.IndexOf(string.Join(' ', outcome.Text!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)), Math.Max(at, 0), StringComparison.Ordinal);
                Assert.True(next >= at && next >= 0, $"{zone.Id} is missing from, or out of place in: {r.Words}");
                at = next;
            }
        }

        Assert.True(at > 0);
        Assert.DoesNotContain('\n', r.Words);
    }

    [Theory]
    [InlineData("Net Wt 16 oz", "Net Wt 16 oz.")]
    [InlineData("Keep\r\n  refrigerated.", "Keep refrigerated.")]
    [InlineData("  ", "")]
    public void EachElementIsASentence(string words, string read) => Assert.Equal(read, LabelRender.Sentence(words));

    [Fact]
    public void ALongStatementIsRefusedNotShrunk()
    {
        var (config, station, products) = North();
        Product everything = products.Single(p => p.Code == "100004");
        LabelRender r = new LabelRenderer(config).Render(station, config.FindTemplate(station.Template)!, everything, DateTime.Today);

        Assert.False(r.Printable);
        ZoneOutcome ingredients = r.Zones.Single(z => z.ZoneId == "ingredients");
        Assert.Equal(ZoneStatus.Refused, ingredients.Status);
        Assert.Contains("21 CFR 101.2(c)", ingredients.Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void EveryDrawnRegulatedZoneIsAtOrAboveItsFloor()
    {
        var (config, station, products) = North();
        var renderer = new LabelRenderer(config);
        foreach (Product p in products)
        {
            LabelRender r = renderer.Render(station, config.FindTemplate(station.Template)!, p, DateTime.Today, rasterize: false);
            foreach (ZoneOutcome z in r.Zones.Where(z => z.Regulated && z.Status == ZoneStatus.Drawn))
            {
                Assert.True(z.Size!.Value.Value >= z.Floor!.Value.Value - 1e-9, $"{p.Code} {z.ZoneId}: {z.Size} under {z.Floor}");
            }
        }
    }

    [Theory]
    [InlineData(203)]
    [InlineData(300)]
    [InlineData(305)]
    public void ARegulatedOAtItsFloorIsAtLeastASixteenthOfAnInchInTheDotsSent(int dpi)
    {
        // Arial's hinting draws its o a row short of its outline at the floor at 300 dpi
        // (DrawnLetter): the label is counted here in the dots that would be sent.
        var stock = new StockSpec { Id = "s", Width = Length.FromInches(2), Height = Length.FromInches(1) };
        var zone = new ZoneSpec
        {
            Id = "statement",
            Type = ZoneType.Text,
            X = Length.FromInches(0.2),
            Y = Length.FromInches(0.2),
            Width = Length.FromInches(1.6),
            Height = Length.FromInches(0.5),
            Text = "oooooooo",
            Face = new FaceConfig { Family = "Arial" },
            Regulated = true,
            MaxSize = Length.FromPoints(6), // under the floor, so it is drawn at the floor
        };
        var template = new TemplateSpec { Id = "t", Name = "t", StockId = "s", Zones = [zone] };
        var station = new StationProfile { Id = "k", Name = "K", Template = "t", Printer = new PrinterProfile { Dpi = dpi }, Products = new ProductSourceSpec { Path = "unused.csv" } };
        var config = new LabelConfig { Stocks = [stock], Templates = [template], Stations = [station], BaseDirectory = Path.GetTempPath() };
        config.ResolveStocks();

        LabelRender r = new LabelRenderer(config).Render(station, template, Product.FromFields("1", new Dictionary<string, string>()), DateTime.Today);

        Assert.True(r.Printable, string.Join("; ", r.Problems.Select(p => p.Detail)));
        ZoneOutcome drawn = r.Zones.Single();
        Assert.Equal(drawn.Floor, drawn.Size);
        int need = (int)Math.Ceiling((dpi / 16.0) - 1e-9);
        int top = -1, bottom = -1;
        for (int y = 0; y < r.Bitmap!.Height; y++)
        {
            for (int x = 0; x < r.Bitmap.Width; x++)
            {
                if (r.Bitmap[x, y])
                {
                    top = top < 0 ? y : top;
                    bottom = y;
                    break;
                }
            }
        }

        Assert.True(bottom - top + 1 >= need, $"the o is {bottom - top + 1} dots tall at {dpi} dpi, under 1/16 in ({need} dots), at {drawn.Size}");
    }

    [Fact]
    public void APackerBoxTooSmallForTheFloorRefusesTheLabel()
    {
        // The small-footer design gives the packer line and facility statement 88 x 20
        // DIU, under one line at the legal floor. No product prints on it -- which is
        // the point: the design is wrong, and the preflight says so before the counter.
        var (config, station, products) = North();
        LabelRender r = new LabelRenderer(config).Render(station, config.FindTemplate("small-footer")!, products[0], DateTime.Today, rasterize: false);
        Assert.False(r.Printable);
        ZoneOutcome packer = r.Zones.Single(z => z.ZoneId == "packer");
        Assert.Equal(ZoneStatus.Refused, packer.Status);
    }

    [Fact]
    public void AZeroWeightHidesTheWeightLine()
    {
        var (config, station, products) = North();
        Product count = products.Single(p => p.Code == "100005");
        LabelRender r = new LabelRenderer(config).Render(station, config.FindTemplate(station.Template)!, count, DateTime.Today, rasterize: false);
        Assert.Equal(ZoneStatus.Hidden, r.Zones.Single(z => z.ZoneId == "weight").Status);
    }

    [Fact]
    public void TheStationOffsetMovesTheWholeLabel()
    {
        LabelConfig config = Fixture.Load();
        StationProfile north = config.FindStation("north")!;
        StationProfile south = config.FindStation("south")!;
        Product almonds = ProductLoader.Load(config, north).Products.Single(p => p.Code == "100001");
        TemplateSpec template = config.FindTemplate(north.Template)!;
        var renderer = new LabelRenderer(config);

        int leftNorth = LeftmostInk(renderer.Render(north, template, almonds, DateTime.Today).Bitmap!);
        int leftSouth = LeftmostInk(renderer.Render(south, template, almonds, DateTime.Today).Bitmap!);

        // South's offset is 6 DIU, which at 305 dpi is 19.06 dots.
        Assert.InRange(leftSouth - leftNorth, 18, 20);
    }

    [Fact]
    public void TheDrawnBarcodeDecodesWithAnIndependentReader()
    {
        var (config, station, products) = North();
        LabelRender r = new LabelRenderer(config).Render(station, config.FindTemplate(station.Template)!, products[0], DateTime.Today);
        ZoneSpec zone = r.Template.Zones.Single(z => z.Id == "barcode");

        int y = (zone.Y + station.Printer.OffsetY).ToDots(r.Dpi) + (zone.Height.ToDots(r.Dpi) / 2);
        Assert.Equal("100001", DecodeRow(r.Bitmap!, y));
    }

    [Theory]
    [InlineData("0123456789")]
    [InlineData("ABCXYZ-. $/+%")]
    [InlineData("2100332")]
    public void EveryCharacterDecodes(string data)
    {
        var bmp = new MonoBitmap(1600, 40);
        Code39.Draw(bmp.FillRect, data, 40, 0, 40, 2, 6);
        Assert.Equal(data, DecodeRow(bmp, 20));
    }

    [Fact]
    public void ThePatternTableIsStructurallyCode39()
    {
        // Nine elements, exactly three wide; all forty-four distinct. Catches most
        // transcription slips; the decode tests catch the rest.
        Assert.Equal(44, Code39.PatternTable.Count);
        Assert.Equal(44, Code39.PatternTable.Distinct().Count());
        Assert.All(Code39.PatternTable, p => Assert.Equal(3, System.Numerics.BitOperations.PopCount((uint)p)));
    }

    private static int LeftmostInk(MonoBitmap bmp)
    {
        for (int x = 0; x < bmp.Width; x++)
        {
            for (int y = 0; y < bmp.Height; y++)
            {
                if (bmp[x, y])
                {
                    return x;
                }
            }
        }

        return -1;
    }

    private static string? DecodeRow(MonoBitmap bmp, int y)
    {
        var row = new BitArray(bmp.Width);
        for (int x = 0; x < bmp.Width; x++)
        {
            if (bmp[x, y])
            {
                row[x] = true;
            }
        }

        Result? result = new Code39Reader(false, false).decodeRow(y, row, null);
        return result?.Text;
    }
}

public sealed class SbplTests
{
    private static PrinterProfile Printer(bool stxEtx = true, SbplGraphicEncoding graphic = SbplGraphicEncoding.Hex, int? darkness = null) =>
        new() { Dpi = 305, Sbpl = new SbplOptions { StxEtx = stxEtx, Graphic = graphic }, Darkness = darkness };

    [Fact]
    public void TheJobHasTheShapeTheManualDescribes()
    {
        var label = new MonoBitmap(915, 1525);
        byte[] job = SbplEncoder.Encode(label, 3, Printer(), 915, 1525);
        string text = SbplEncoder.Describe(job);

        // 915 dots -> 115 bytes; 1525 rows -> 191 units of 8 (padded to 1528).
        Assert.Equal(
            "<STX><ESC>A<ESC>A1V01525H0915<ESC>V00001<ESC>H0001<ESC>GH115191[351440 bytes of graphic data]<ESC>Q000003<ESC>Z<ETX>",
            text);
    }

    [Fact]
    public void BinaryGraphicsCarryOneBytePerEightDots()
    {
        byte[] job = SbplEncoder.Encode(new MonoBitmap(915, 1525), 1, Printer(stxEtx: false, graphic: SbplGraphicEncoding.Binary), 915, 1525);
        Assert.Contains("GB115191[175720 bytes of graphic data]", SbplEncoder.Describe(job), StringComparison.Ordinal);
        Assert.Equal(SbplEncoder.Esc, job[0]);
    }

    [Fact]
    public void DarknessIsSentOnlyWhenConfigured()
    {
        // It persists through power-off, so sending it is a change to the printer.
        var label = new MonoBitmap(16, 16);
        Assert.DoesNotContain("#E", SbplEncoder.Describe(SbplEncoder.Encode(label, 1, Printer(), 16, 16)), StringComparison.Ordinal);
        Assert.Contains("<ESC>#E3", SbplEncoder.Describe(SbplEncoder.Encode(label, 1, Printer(darkness: 3), 16, 16)), StringComparison.Ordinal);
    }

    [Fact]
    public void TheLeftmostDotIsTheHighBitAndOneIsBlack()
    {
        var label = new MonoBitmap(16, 8);
        label[0, 0] = true;
        label[9, 0] = true;
        byte[] job = SbplEncoder.Encode(label, 1, Printer(stxEtx: false), 16, 8);
        string ascii = Encoding.ASCII.GetString(job);
        int data = ascii.IndexOf("GH002001", StringComparison.Ordinal) + 8;
        Assert.Equal("8040", ascii.Substring(data, 4));
    }

    [Fact]
    public void TheBitOrderAndPolarityAreSettingsForTheFirstTestPattern()
    {
        // Both are inferred from SATO's examples rather than stated for the CL4NX Plus.
        // The defaults held on one CL4NX Plus (2026-12-08); they stay settings, so other
        // firmware can be corrected at the printer without a new build.
        var label = new MonoBitmap(16, 8);
        label[0, 0] = true;
        label[9, 0] = true;

        PrinterProfile reversed = Printer(stxEtx: false);
        reversed.Sbpl.ReverseBitOrder = true;
        PrinterProfile inverted = Printer(stxEtx: false);
        inverted.InvertGraphic = true;

        Assert.Equal("0102", GraphicHead(SbplEncoder.Encode(label, 1, reversed, 16, 8)));
        Assert.Equal("7FBF", GraphicHead(SbplEncoder.Encode(label, 1, inverted, 16, 8)));
        Assert.Equal(new byte[] { 0x01, 0x02, 0xF0, 0x00 }, SbplEncoder.ReverseBits([0x80, 0x40, 0x0F, 0x00]));

        static string GraphicHead(byte[] job)
        {
            string ascii = Encoding.ASCII.GetString(job);
            return ascii.Substring(ascii.IndexOf("GH002001", StringComparison.Ordinal) + 8, 4);
        }
    }

    [Fact]
    public void RotatingTwiceIsTheIdentity()
    {
        var bmp = new MonoBitmap(13, 7);
        bmp[0, 0] = true;
        bmp[12, 3] = true;
        MonoBitmap once = bmp.Rotate180();
        Assert.True(once[12, 6]);
        Assert.True(once[0, 3]);
        Assert.Equal(bmp.Data, once.Rotate180().Data);
    }

    [Fact]
    public void DotsApartCountsWhatOnlyOneOfTwoHas()
    {
        var a = new MonoBitmap(13, 7);
        var b = new MonoBitmap(13, 7);
        a[0, 0] = b[0, 0] = a[12, 6] = b[5, 3] = b[6, 3] = true;
        Assert.Equal((3, 3, 0), (a.DotsApart(b), b.DotsApart(a), a.DotsApart(a)));
        Assert.Throws<ArgumentException>(() => a.DotsApart(new MonoBitmap(16, 7)));
    }

    [Fact]
    public void PaddingAddsWhiteOnly()
    {
        var bmp = new MonoBitmap(13, 7);
        for (int x = 0; x < 13; x++)
        {
            bmp[x, 6] = true;
        }

        MonoBitmap padded = bmp.PadTo(8);
        Assert.Equal(16, padded.Width);
        Assert.Equal(8, padded.Height);
        Assert.Equal(13, padded.BlackDots());
    }
}
