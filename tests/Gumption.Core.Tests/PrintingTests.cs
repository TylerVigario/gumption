using System.IO.Packaging;
using System.Net;
using System.Net.Sockets;
using System.Printing;
using System.Text;
using System.Windows.Documents;
using System.Windows.Xps.Packaging;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using Xunit;

namespace Gumption.Tests;

/// <summary>Any printer applicable to the work: native languages, the network, and any Windows driver.</summary>
public sealed class PrintingTests
{
    private sealed class FakeCatalog(params InstalledPrinter[] printers) : IPrinterCatalog
    {
        public IReadOnlyList<InstalledPrinter> Printers { get; } = printers;
    }

    private static (LabelConfig Config, StationProfile Station, LabelRender Render) Label(Action<PrinterProfile>? printer = null)
    {
        var stock = new StockSpec { Id = "s", Width = Length.FromInches(2), Height = Length.FromInches(1) };
        var bar = new ZoneSpec
        {
            Id = "bar",
            Type = ZoneType.Box,
            X = Length.FromInches(0.25),
            Y = Length.FromInches(0.25),
            Width = Length.FromInches(1),
            Height = Length.FromInches(0.25),
        };
        var template = new TemplateSpec { Id = "t", Name = "t", StockId = "s", Zones = [bar] };
        var station = new StationProfile
        {
            Id = "k",
            Name = "K",
            Template = "t",
            Printer = new PrinterProfile { Dpi = 300, Queue = "Label printer" },
            Products = new ProductSourceSpec { Path = "unused.csv" },
        };
        printer?.Invoke(station.Printer);
        var config = new LabelConfig { Stocks = [stock], Templates = [template], Stations = [station], BaseDirectory = Path.GetTempPath() };
        config.ResolveStocks();
        Product product = Product.FromFields("100001", new Dictionary<string, string> { ["name"] = "Test" });
        LabelRender render = new LabelRenderer(config).Render(station, template, product, DateTime.Today);
        return (config, station, render);
    }

    // ---- ZPL ----

    [Fact]
    public void ZplCarriesTheLabelAsOneGraphicField()
    {
        var (_, _, render) = Label();
        string zpl = Encoding.ASCII.GetString(LabelSinks.Job(render, 4, LabelEncoders.For(PrinterLanguage.Zpl)));

        // 2" x 1" at 300 dpi: 600 x 300 dots, 75 bytes a row, 22,500 bytes in all.
        Assert.StartsWith("^XA\n^PW600\n^LL300\n^LH0,0\n^FO0,0^GFA,22500,22500,75,", zpl, StringComparison.Ordinal);
        Assert.EndsWith("^FS\n^PQ4\n^XZ\n", zpl, StringComparison.Ordinal);
        int data = zpl.IndexOf(",75,", StringComparison.Ordinal) + 4;
        Assert.Equal(45_000, zpl.IndexOf("^FS", StringComparison.Ordinal) - data);
    }

    [Fact]
    public void ZplLeftmostDotIsTheHighBitAndOneIsBlack()
    {
        var bmp = new MonoBitmap(16, 1);
        bmp[0, 0] = true;
        bmp[9, 0] = true;
        string zpl = Encoding.ASCII.GetString(LabelEncoders.For(PrinterLanguage.Zpl).Encode(bmp, 1, new PrinterProfile(), 16, 1));
        Assert.Contains("^GFA,2,2,2,8040^FS", zpl, StringComparison.Ordinal);
    }

    [Fact]
    public void ZplSendsDarknessAndSpeedOnlyWhenConfigured()
    {
        var bmp = new MonoBitmap(8, 8);
        ILabelEncoder zpl = LabelEncoders.For(PrinterLanguage.Zpl);
        string plain = Encoding.ASCII.GetString(zpl.Encode(bmp, 1, new PrinterProfile(), 8, 8));
        string set = Encoding.ASCII.GetString(zpl.Encode(bmp, 1, new PrinterProfile { Darkness = 5, Speed = 4 }, 8, 8));
        Assert.DoesNotContain("^MD", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("^PR", plain, StringComparison.Ordinal);
        Assert.Contains("^MD5\n", set, StringComparison.Ordinal);
        Assert.Contains("^PR4\n", set, StringComparison.Ordinal);
    }

    [Fact]
    public void ZplSplitsALargeLabelIntoStripsUnderTheGraphicLimit()
    {
        // 3" x 5" at 305 dpi is 115 x 1525 = 175,375 bytes; one ^GF takes 99,999.
        var bmp = new MonoBitmap(915, 1525);
        for (int x = 0; x < 915; x++)
        {
            bmp[x, 1524] = true; // the last row, which a single clamped field would lose
        }

        string zpl = Encoding.ASCII.GetString(LabelEncoders.For(PrinterLanguage.Zpl).Encode(bmp, 1, new PrinterProfile(), 915, 1525));
        var fields = System.Text.RegularExpressions.Regex.Matches(zpl, @"\^FO0,(\d+)\^GFA,(\d+),(\d+),115,([0-9A-F]*)\^FS");

        Assert.Equal(2, fields.Count);
        Assert.All(fields, f => Assert.True(int.Parse(f.Groups[2].Value) <= 99_999));
        Assert.Equal(175_375, fields.Sum(f => int.Parse(f.Groups[2].Value)));
        Assert.Equal("0", fields[0].Groups[1].Value);
        Assert.Equal("869", fields[1].Groups[1].Value);  // 99,999 / 115 = 869 rows a strip
        Assert.EndsWith(new string('F', 228) + "E0", fields[1].Groups[4].Value, StringComparison.Ordinal);
    }

    [Fact]
    public void EplSendsRawBinaryWithZeroAsBlack()
    {
        var bmp = new MonoBitmap(16, 2);
        bmp[0, 0] = true;
        ILabelEncoder epl = LabelEncoders.For(PrinterLanguage.Epl);
        byte[] job = epl.Encode(bmp, 3, new PrinterProfile(), 16, 2);

        Assert.Equal("\nq16\nN\nGW0,0,2,2,[4 bytes]\nP3\n", epl.Describe(job));
        int data = Encoding.ASCII.GetString(job).IndexOf("GW0,0,2,2,", StringComparison.Ordinal) + 10;
        Assert.Equal(new byte[] { 0x7F, 0xFF, 0xFF, 0xFF }, job[data..(data + 4)]);
    }

    [Fact]
    public void TsplSizesInMillimetresAndSendsZeroAsBlack()
    {
        var bmp = new MonoBitmap(16, 2);
        bmp[0, 0] = true;
        ILabelEncoder tspl = LabelEncoders.For(PrinterLanguage.Tspl);
        byte[] job = tspl.Encode(bmp, 2, new PrinterProfile { Dpi = 203 }, 406, 203);

        Assert.Equal("SIZE 50.8 mm,25.4 mm\r\nCLS\r\nBITMAP 0,0,2,2,0,[4 bytes]\r\nPRINT 2\r\n", tspl.Describe(job));
        int data = Encoding.ASCII.GetString(job).IndexOf("BITMAP 0,0,2,2,0,", StringComparison.Ordinal) + 17;
        Assert.Equal(0x7F, job[data]);
    }

    /// <summary>
    /// EZPL's graphic mode: <c>~G</c>, then a row of <c>G</c>, its length in one byte and
    /// its bytes, for each dot row, then <c>E</c>. A 1 bit is black (GoDEX's manual, p.80).
    /// </summary>
    [Fact]
    public void EzplSendsEachRowWithItsLengthAndOneAsBlack()
    {
        var bmp = new MonoBitmap(16, 2);
        bmp[0, 0] = true;
        ILabelEncoder ezpl = LabelEncoders.For(PrinterLanguage.Ezpl);
        byte[] job = ezpl.Encode(bmp, 3, new PrinterProfile { Dpi = 203 }, 609, 203);

        // 609 dots at 203 dpi is 76.2 mm, rounded up so nothing is cut off.
        Assert.Equal("^C1\r\n^P3\r\n^W77\r\n~G\r\n[2 rows of 2 bytes]\r\nE\r\n", ezpl.Describe(job));
        int rows = Encoding.ASCII.GetString(job).IndexOf("~G\r\n", StringComparison.Ordinal) + 4;
        Assert.Equal(new byte[] { (byte)'G', 2, 0x80, 0x00, 13, 10, (byte)'G', 2, 0x00, 0x00, 13, 10 }, job[rows..(rows + 12)]);
    }

    /// <summary>Darkness and speed go only when set, since the printer keeps them.</summary>
    [Fact]
    public void EzplSendsDarknessAndSpeedOnlyWhenSet()
    {
        var bmp = new MonoBitmap(8, 1);
        ILabelEncoder ezpl = LabelEncoders.For(PrinterLanguage.Ezpl);
        string plain = ezpl.Describe(ezpl.Encode(bmp, 1, new PrinterProfile(), 8, 1));
        string set = ezpl.Describe(ezpl.Encode(bmp, 1, new PrinterProfile { Darkness = 12, Speed = 4 }, 8, 1));

        Assert.DoesNotContain("^H", plain, StringComparison.Ordinal);
        Assert.DoesNotContain("^S", plain, StringComparison.Ordinal);
        Assert.Contains("^H12\r\n^S4\r\n~G", set, StringComparison.Ordinal);
    }

    /// <summary>
    /// A row's length is one byte, so EZPL carries at most 255 bytes, 2040 dots, a row:
    /// a wider label is refused, never sent with its length wrong.
    /// </summary>
    [Fact]
    public void EzplRefusesALabelWiderThanARowCanSay()
    {
        ILabelEncoder ezpl = LabelEncoders.For(PrinterLanguage.Ezpl);
        byte[] widest = ezpl.Encode(new MonoBitmap(2040, 1), 1, new PrinterProfile(), 2040, 1);
        int row = Encoding.ASCII.GetString(widest).IndexOf("~G\r\n", StringComparison.Ordinal) + 4;
        Assert.Equal(255, widest[row + 1]);
        Assert.Equal(2040, ezpl.MaxWidthDots);

        var ex = Assert.Throws<ArgumentException>(() => ezpl.Encode(new MonoBitmap(2041, 1), 1, new PrinterProfile(), 2041, 1));
        Assert.Contains("2040 dots", ex.Message, StringComparison.Ordinal);
        Assert.Contains("driver", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// DPL stores the label as an image in module D, as Datamax's 7-bit file: a record a
    /// dot row, in hex, 0 as black (the sample on p.280), then places it with an image
    /// record. Each job deletes the image the last one left, and always sends D11.
    /// </summary>
    [Fact]
    public void DplStoresTheLabelAsHexRowsWithZeroAsBlackAndPlacesIt()
    {
        var bmp = new MonoBitmap(16, 2);
        bmp[0, 0] = true;
        ILabelEncoder dpl = LabelEncoders.For(PrinterLanguage.Dpl);
        byte[] job = dpl.Encode(bmp, 3, new PrinterProfile { Dpi = 203 }, 16, 2);

        Assert.Equal(
            "<STX>xDGGUMPTION<CR><STX>zD<CR><STX>IDAFGUMPTION<CR>[2 rows]<CR>FFFF<CR>" +
            "<STX>L<CR>D11<CR>1Y1100000000000GUMPTION<CR>Q3<CR>E<CR>",
            dpl.Describe(job));
        Assert.Contains("\rGUMPTION\r80027FFF\r8002FFFF\rFFFF\r", Encoding.ASCII.GetString(job).Replace("\u0002IDAF", "\r", StringComparison.Ordinal), StringComparison.Ordinal);
    }

    /// <summary>Heat goes as two digits, and speed as Table L-1's letter for whole inches a second.</summary>
    [Theory]
    [InlineData(1, "PA")]
    [InlineData(2, "PC")]
    [InlineData(12, "PW")]
    [InlineData(13, "PX")]
    [InlineData(20, "Pe")]
    public void DplSendsHeatAndTheSpeedsLetterOnlyWhenSet(int speed, string letter)
    {
        var bmp = new MonoBitmap(8, 1);
        ILabelEncoder dpl = LabelEncoders.For(PrinterLanguage.Dpl);
        string plain = dpl.Describe(dpl.Encode(bmp, 1, new PrinterProfile(), 8, 1));
        string set = dpl.Describe(dpl.Encode(bmp, 1, new PrinterProfile { Darkness = 5, Speed = speed }, 8, 1));

        Assert.Contains("<STX>L<CR>D11<CR>1Y", plain, StringComparison.Ordinal);
        Assert.Contains($"<STX>L<CR>D11<CR>H05<CR>{letter}<CR>1Y", set, StringComparison.Ordinal);
    }

    /// <summary>
    /// A row's byte count is two hex digits, so DPL too carries at most 2040 dots a row;
    /// and 9999 labels is never sent, since DPL reads it as printing without end.
    /// </summary>
    [Fact]
    public void DplRefusesALabelTooWideAndAQuantityItWouldNotStop()
    {
        ILabelEncoder dpl = LabelEncoders.For(PrinterLanguage.Dpl);
        Assert.Contains("\r80FF", Encoding.ASCII.GetString(dpl.Encode(new MonoBitmap(2040, 1), 1, new PrinterProfile(), 2040, 1)), StringComparison.Ordinal);
        Assert.Equal(2040, dpl.MaxWidthDots);
        var ex = Assert.Throws<ArgumentException>(() => dpl.Encode(new MonoBitmap(2041, 1), 1, new PrinterProfile(), 2041, 1));
        Assert.Contains("2040 dots", ex.Message, StringComparison.Ordinal);

        Assert.Contains("<CR>Q9998<CR>", dpl.Describe(dpl.Encode(new MonoBitmap(8, 1), 9998, new PrinterProfile(), 8, 1)), StringComparison.Ordinal);
        Assert.Throws<ArgumentOutOfRangeException>(() => dpl.Encode(new MonoBitmap(8, 1), 9999, new PrinterProfile(), 8, 1));
    }

    /// <summary>
    /// A station whose stock is wider than its language carries is told so as it loads,
    /// before a label is refused at the counter.
    /// </summary>
    [Theory]
    [InlineData(PrinterLanguage.Ezpl, "EZPL")]
    [InlineData(PrinterLanguage.Dpl, "DPL")]
    public void AStockWiderThanItsLanguageCarriesIsWarnedOfAtItsStation(PrinterLanguage language, string name)
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = config.FindStation("north")!;
        StockSpec stock = config.Stocks[0];
        stock.Width = Length.FromInches(4);
        station.Printer.Language = language;
        station.Printer.Dpi = 600;
        station.Printer.MaxWidthDots = 2496;

        ConfigIssue issue = Assert.Single(ConfigLoader.Validate(config), i => i.Where.EndsWith(".printer.language", StringComparison.Ordinal) && i.Message.Contains(stock.Id, StringComparison.Ordinal));
        Assert.Equal(IssueSeverity.Warning, issue.Severity);
        Assert.Contains($"2400 dots wide at 600 dpi; {name} carries at most 2040", issue.Message, StringComparison.Ordinal);

        station.Printer.Dpi = 203;
        Assert.DoesNotContain(ConfigLoader.Validate(config), i => i.Where.EndsWith(".printer.language", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(PrinterLanguage.Zpl)]
    [InlineData(PrinterLanguage.Epl)]
    [InlineData(PrinterLanguage.Tspl)]
    [InlineData(PrinterLanguage.Ezpl)]
    [InlineData(PrinterLanguage.Dpl)]
    public void InvertGraphicFlipsThePolarity(PrinterLanguage language)
    {
        var bmp = new MonoBitmap(8, 1);
        bmp[0, 0] = true;
        ILabelEncoder encoder = LabelEncoders.For(language);
        byte[] normal = encoder.Encode(bmp, 1, new PrinterProfile(), 8, 1);
        byte[] inverted = encoder.Encode(bmp, 1, new PrinterProfile { InvertGraphic = true }, 8, 1);
        Assert.NotEqual(normal, inverted);
        Assert.Equal(normal.Length, inverted.Length);
    }

    [Fact]
    public void MediaSizeCanBeLeftToThePrinter()
    {
        var bmp = new MonoBitmap(8, 8);
        var printer = new PrinterProfile { SendMediaSize = false };
        Assert.DoesNotContain("^PW", Encoding.ASCII.GetString(LabelEncoders.For(PrinterLanguage.Zpl).Encode(bmp, 1, printer, 8, 8)), StringComparison.Ordinal);
        Assert.DoesNotContain("SIZE", Encoding.ASCII.GetString(LabelEncoders.For(PrinterLanguage.Tspl).Encode(bmp, 1, printer, 8, 8)), StringComparison.Ordinal);
        Assert.DoesNotContain("\nq", Encoding.ASCII.GetString(LabelEncoders.For(PrinterLanguage.Epl).Encode(bmp, 1, printer, 8, 8)), StringComparison.Ordinal);
        Assert.DoesNotContain("^W", Encoding.ASCII.GetString(LabelEncoders.For(PrinterLanguage.Ezpl).Encode(bmp, 1, printer, 8, 8)), StringComparison.Ordinal);
    }

    /// <summary>
    /// A language is named on screen as its maker and the printer's manual write it, not as
    /// the enum spells it: the station's header reads "(SBPL)", not "(Sbpl)".
    /// </summary>
    [Fact]
    public void ALanguageIsNamedAsItsManualWritesIt()
    {
        Assert.Equal(
            ["SBPL", "ZPL", "EPL", "TSPL", "DPL", "EZPL"],
            Enum.GetValues<PrinterLanguage>().Where(l => l != PrinterLanguage.Auto).Select(l => l.Name()));
        Assert.Equal("Printing to 192.0.2.10:9100 (SBPL)", new TcpSink("192.0.2.10", 9100, LabelEncoders.For(PrinterLanguage.Sbpl)).Description);
        Assert.Equal("Printing to \"Label printer\" (ZPL)", new SpoolerSink("Label printer", LabelEncoders.For(PrinterLanguage.Zpl)).Description);
    }

    // ---- recognising printers ----

    [Theory]
    [InlineData("SATO CL4NX Plus 305dpi", PrinterLanguage.Sbpl)]
    [InlineData("ZDesigner ZD421-203dpi ZPL", PrinterLanguage.Zpl)]
    [InlineData("ZDesigner ZT411-300dpi", PrinterLanguage.Zpl)]
    [InlineData("ZDesigner LP 2844", PrinterLanguage.Epl)]
    [InlineData("Zebra TLP2844", PrinterLanguage.Epl)]
    [InlineData("TSC TE210", PrinterLanguage.Tspl)]
    [InlineData("Datamax-O'Neil E-4205A", PrinterLanguage.Dpl)]
    [InlineData("Honeywell PC42t (DPL)", PrinterLanguage.Dpl)]
    [InlineData("Godex G500", PrinterLanguage.Ezpl)]
    [InlineData("Canon Generic Plus UFR II", null)]
    [InlineData("Microsoft Print To PDF", null)]
    public void TheLanguageIsReadFromTheDriverName(string driver, PrinterLanguage? expected)
    {
        Assert.Equal(expected, PrinterCatalog.DetectLanguage(driver));
    }

    [Theory]
    [InlineData("SATO CL4NX Plus 305dpi", 305)]
    [InlineData("ZDesigner ZD421-203dpi ZPL", 203)]
    [InlineData("ZDesigner ZT411 300 dpi", 300)]
    [InlineData("Canon MF663Cdw", null)]
    [InlineData("SATO CL4NX Plus \uFF13\uFF10\uFF15dpi", null)] // threw: .NET's \d is a digit in any script
    public void TheResolutionIsReadFromTheName(string name, int? dpi)
    {
        Assert.Equal(dpi, PrinterCatalog.DetectDpi(name));
    }

    // ---- choosing the route ----

    [Fact]
    public void AutoWritesFilesWhereThePrinterIsNotInstalled()
    {
        var (config, station, _) = Label();
        PrintRoute route = LabelSinks.Resolve(config, station, new FakeCatalog());
        Assert.IsType<PngSink>(route.Sink);
        Assert.False(route.Sink.IsLive);
        Assert.Contains("not installed", route.Sink.Description, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("SATO CL4NX Plus 300dpi", PrinterLanguage.Sbpl)]
    [InlineData("ZDesigner ZT411-300dpi ZPL", PrinterLanguage.Zpl)]
    public void AutoPrintsInTheLanguageTheDriverNames(string driver, PrinterLanguage language)
    {
        var (config, station, _) = Label();
        PrintRoute route = LabelSinks.Resolve(config, station, new FakeCatalog(new InstalledPrinter("Label printer", driver, "USB001")));
        Assert.IsType<SpoolerSink>(route.Sink);
        Assert.True(route.Sink.IsLive);
        Assert.Equal(language, route.Language);
        Assert.Empty(route.Warnings);
    }

    [Fact]
    public void AnUnrecognisedPrinterPrintsThroughItsDriver()
    {
        var (config, station, _) = Label();
        PrintRoute route = LabelSinks.Resolve(config, station, new FakeCatalog(new InstalledPrinter("Label printer", "Brother QL-820NWB", "USB001")));
        Assert.IsType<DriverSink>(route.Sink);
        Assert.Contains(route.Warnings, w => w.Contains("not recognised", StringComparison.Ordinal));
    }

    [Fact]
    public void AnExplicitLanguageOverridesDetection()
    {
        var (config, station, _) = Label(p => p.Language = PrinterLanguage.Zpl);
        PrintRoute route = LabelSinks.Resolve(config, station, new FakeCatalog(new InstalledPrinter("Label printer", "Citizen CL-S621", "USB001")));
        Assert.Equal(PrinterLanguage.Zpl, route.Language);
    }

    [Fact]
    public void AResolutionMismatchIsFlagged()
    {
        var (config, station, _) = Label();
        PrintRoute route = LabelSinks.Resolve(config, station, new FakeCatalog(new InstalledPrinter("Label printer", "ZDesigner ZD421-203dpi ZPL", "USB001")));
        Assert.Contains(route.Warnings, w => w.Contains("203 dpi", StringComparison.Ordinal));
    }

    [Fact]
    public void ARouteThatCannotPrintSaysSoBeforeAnyonePresses()
    {
        var (config, station, render) = Label(p =>
        {
            p.Output = PrinterOutput.Tcp;
            p.Language = PrinterLanguage.Auto;
            p.Host = "10.0.0.5";
        });
        PrintRoute route = LabelSinks.Resolve(config, station, new FakeCatalog());
        Assert.IsType<UnavailableSink>(route.Sink);
        Assert.False(route.Sink.Print(render, 1).Ok);
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".language", StringComparison.Ordinal));
    }

    [Fact]
    public void DarknessIsCheckedAgainstTheLanguagesRange()
    {
        var (config, _, _) = Label(p =>
        {
            p.Output = PrinterOutput.Spooler;
            p.Language = PrinterLanguage.Sbpl;
            p.Darkness = 9;
        });
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".darkness", StringComparison.Ordinal));

        config.Stations[0].Printer.Language = PrinterLanguage.Zpl;
        Assert.DoesNotContain(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".darkness", StringComparison.Ordinal));
    }

    // ---- the network ----

    [Fact]
    public async Task TcpDeliversTheExactJobToThePrintersPort()
    {
        var (_, station, render) = Label();
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        try
        {
            CancellationToken cancel = TestContext.Current.CancellationToken;
            Task<byte[]> received = Task.Run(
                async () =>
                {
                    using TcpClient client = await listener.AcceptTcpClientAsync(cancel);
                    using var ms = new MemoryStream();
                    await client.GetStream().CopyToAsync(ms, cancel);
                    return ms.ToArray();
                },
                cancel);

            ILabelEncoder zpl = LabelEncoders.For(PrinterLanguage.Zpl);
            PrintOutcome outcome = new TcpSink("127.0.0.1", port, zpl).Print(render, 2);

            Assert.True(outcome.Ok, outcome.Message);
            Assert.Equal(LabelSinks.Job(render, 2, zpl), await received.WaitAsync(TimeSpan.FromSeconds(10), cancel));
        }
        finally
        {
            listener.Stop();
        }
    }

    /// <summary>Labels that differ go over one connection, a job each, so nothing prints between them (D41).</summary>
    [Fact]
    public async Task NumberedLabelsGoOverOneConnection()
    {
        var (config, station, render) = Label();
        LabelRender[] set = [.. Enumerable.Range(1, 3).Select(n =>
            new LabelRenderer(config).Render(station, render.Template, render.Product, render.PackDate, number: new LabelNumber(n, 3)))];
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            CancellationToken cancel = TestContext.Current.CancellationToken;
            Task<byte[]> received = Task.Run(
                async () =>
                {
                    using TcpClient client = await listener.AcceptTcpClientAsync(cancel);
                    using var ms = new MemoryStream();
                    await client.GetStream().CopyToAsync(ms, cancel);
                    return ms.ToArray();
                },
                cancel);
            ILabelEncoder zpl = LabelEncoders.For(PrinterLanguage.Zpl);
            PrintOutcome outcome = new TcpSink("127.0.0.1", ((IPEndPoint)listener.LocalEndpoint).Port, zpl).Print(set, 3);
            Assert.True(outcome.Ok, outcome.Message);
            Assert.Equal(set.SelectMany(l => LabelSinks.Job(l, 1, zpl)), await received.WaitAsync(TimeSpan.FromSeconds(10), cancel));
        }
        finally
        {
            listener.Stop();
        }
    }

    [Fact]
    public void NumberedLabelsToFilesAreAFileEach()
    {
        using var temp = new TempFolder();
        var (config, station, render) = Label();
        ILabelSink files = new PngSink(temp.File("out"), null);
        PrintOutcome outcome = files.Print(Enumerable.Range(2, 2).Select(n =>
            new LabelRenderer(config).Render(station, render.Template, render.Product, render.PackDate, number: new LabelNumber(n, 12))), 2);
        Assert.True(outcome.Ok, outcome.Message);
        Assert.Equal(["2of12.png", "3of12.png"], Directory.GetFiles(temp.File("out")).Select(f => f[(f.LastIndexOf('-') + 1)..]).Order());
    }

    [Fact]
    public void AnUnreachablePrinterFailsQuicklyAndSaysWhere()
    {
        var (_, _, render) = Label();
        TcpSink.Timeout = TimeSpan.FromSeconds(1);
        PrintOutcome outcome = new TcpSink("127.0.0.1", 9, LabelEncoders.For(PrinterLanguage.Zpl)).Print(render, 1);
        Assert.False(outcome.Ok);
        Assert.Contains("127.0.0.1:9", outcome.Message, StringComparison.Ordinal);
    }

    // ---- any Windows driver ----

    [Fact]
    public void ADriverPageIsTheStockSizeWithTheLabelOnIt()
    {
        var (_, _, render) = Label();
        string path = Path.Combine(Path.GetTempPath(), $"gumption-driver-{Guid.NewGuid():N}.xps");
        try
        {
            Sta.Run(() =>
            {
                using (var doc = new XpsDocument(path, FileAccess.ReadWrite))
                {
                    var ticket = new PrintTicket { PageMediaSize = new PageMediaSize(192, 96) };
                    DriverSink.Write(XpsDocument.CreateXpsDocumentWriter(doc), DriverSink.Page(render), ticket, 3);
                }

                using (var doc = new XpsDocument(path + ".set", FileAccess.ReadWrite))
                {
                    // Pages that differ, drawn as they are written (D41).
                    var ticket = new PrintTicket { PageMediaSize = new PageMediaSize(192, 96) };
                    DriverSink.Write(XpsDocument.CreateXpsDocumentWriter(doc), Enumerable.Range(1, 4).Select(_ => DriverSink.Page(render)), ticket);
                }

                using (var doc = new XpsDocument(path + ".set", FileAccess.Read))
                {
                    Assert.Equal(4, doc.GetFixedDocumentSequence().DocumentPaginator.PageCount);
                }

                using (var doc = new XpsDocument(path, FileAccess.Read))
                {
                    DocumentPaginator pages = doc.GetFixedDocumentSequence().DocumentPaginator;
                    Assert.Equal(3, pages.PageCount);
                    Assert.Equal(192, pages.GetPage(0).Size.Width, 1);   // 2" in DIU
                    Assert.Equal(96, pages.GetPage(0).Size.Height, 1);   // 1"
                }

                return 0;
            });
        }
        finally
        {
            File.Delete(path);
            File.Delete(path + ".set");
        }
    }
}
