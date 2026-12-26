using Gumption.Configuration;
using Gumption.Data;
using Gumption.Printing;
using Gumption.Rendering;
using Xunit;
using ZXing;
using ZXing.Common;

namespace Gumption.Tests;

/// <summary>
/// The software has to take designs and label sizes nobody has made yet. These pin that
/// it does, without depending on any shipped design.
/// </summary>
public sealed class DesignTests
{
    private static Product SampleProduct(string code = "100001") => new(
        code,
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["itemNumber"] = code,
            ["name"] = "Sample Product",
            ["price"] = "4.99",
            ["ingredients"] = "Sugar, cocoa butter, milk.",
        },
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase),
        []);

    private static StationProfile Station(int dpi = 305) => new()
    {
        Id = "test",
        Name = "Test",
        Template = "t",
        Printer = new PrinterProfile { Dpi = dpi },
        Products = new ProductSourceSpec { Path = "unused.csv" },
    };

    private static ZoneSpec Zone(string id, ZoneType type, double x, double y, double w, double h) => new()
    {
        Id = id,
        Type = type,
        X = Length.FromInches(x),
        Y = Length.FromInches(y),
        Width = Length.FromInches(w),
        Height = Length.FromInches(h),
    };

    private static (LabelConfig Config, TemplateSpec Template) Design(double width, double height, params ZoneSpec[] zones)
    {
        var stock = new StockSpec { Id = "s", Width = Length.FromInches(width), Height = Length.FromInches(height) };
        var template = new TemplateSpec { Id = "t", Name = "t", StockId = "s", Zones = [.. zones] };
        var config = new LabelConfig { Stocks = [stock], Templates = [template], Stations = [Station()], BaseDirectory = Repo.Root };
        config.ResolveStocks();
        return (config, template);
    }

    [Fact]
    public void ADifferentLabelSizeRendersAtThatSizeAndSaysSoToThePrinter()
    {
        // A size nothing else in the tests uses: 2.75" x 2.19".
        ZoneSpec name = Zone("name", ZoneType.Text, 0.1, 0.1, 2.55, 0.5);
        name.Text = "{name}";
        name.Face = new FaceConfig { Family = "Arial", ExpectFile = "arial.ttf" };
        name.MinSize = Length.FromPoints(6);
        name.MaxSize = Length.FromPoints(24);
        var (config, template) = Design(2.75, 2.19, name);

        LabelRender r = new LabelRenderer(config).Render(config.Stations[0], template, SampleProduct(), DateTime.Today);

        Assert.True(r.Printable, string.Join("; ", r.Problems.Select(p => p.Detail)));
        Assert.Equal(839, r.Bitmap!.Width);   // 2.75 x 305
        Assert.Equal(668, r.Bitmap.Height);   // 2.19 x 305
        Assert.Contains("<ESC>A1V00668H0839", SbplEncoder.Describe(LabelSinks.Job(r, 1, LabelEncoders.For(PrinterLanguage.Sbpl))), StringComparison.Ordinal);
    }

    [Fact]
    public void ADifferentResolutionScalesTheSameDesign()
    {
        var (config, template) = Design(2, 1, Zone("bar", ZoneType.Box, 0, 0, 1, 0.5));
        config.Stations[0].Printer.Dpi = 203;
        LabelRender r = new LabelRenderer(config).Render(config.Stations[0], template, SampleProduct(), DateTime.Today);
        Assert.Equal(406, r.Bitmap!.Width);
        Assert.Equal(203, r.Bitmap.Height);
    }

    [Fact]
    public void BoxesFillOrOutline()
    {
        ZoneSpec filled = Zone("filled", ZoneType.Box, 0.1, 0.1, 0.5, 0.5);
        ZoneSpec outlined = Zone("outlined", ZoneType.Box, 1.0, 0.1, 0.5, 0.5);
        outlined.Stroke = Length.FromInches(0.02);
        var (config, template) = Design(2, 1, filled, outlined);

        MonoBitmap bmp = new LabelRenderer(config).Render(config.Stations[0], template, SampleProduct(), DateTime.Today).Bitmap!;

        Assert.True(bmp[(int)(0.35 * 305), (int)(0.35 * 305)]);    // inside the filled box
        Assert.False(bmp[(int)(1.25 * 305), (int)(0.35 * 305)]);   // inside the outline
        Assert.True(bmp[(int)(1.0 * 305) + 2, (int)(0.35 * 305)]); // on the outline's left edge
    }

    [Fact]
    public void ACalibrationForTheStockOverridesTheStationOffset()
    {
        var (config, template) = Design(2, 1, Zone("bar", ZoneType.Box, 0.5, 0.25, 0.25, 0.25));
        PrinterProfile printer = config.Stations[0].Printer;
        printer.OffsetX = Length.FromInches(0.5);
        printer.Calibration["s"] = new Calibration { OffsetX = Length.FromInches(0.1) };

        MonoBitmap bmp = new LabelRenderer(config).Render(config.Stations[0], template, SampleProduct(), DateTime.Today).Bitmap!;

        int left = Enumerable.Range(0, bmp.Width).First(x => bmp[x, (int)(0.375 * 305)]);
        Assert.InRange(left, (int)(0.6 * 305) - 1, (int)(0.6 * 305) + 1);
    }

    [Theory]
    [InlineData(BarcodeSymbology.Code39, "100001", BarcodeFormat.CODE_39)]
    [InlineData(BarcodeSymbology.Code128, "ITEM-100001", BarcodeFormat.CODE_128)]
    [InlineData(BarcodeSymbology.Ean13, "400638133393", BarcodeFormat.EAN_13)]
    [InlineData(BarcodeSymbology.UpcA, "03600029145", BarcodeFormat.UPC_A)]
    [InlineData(BarcodeSymbology.QrCode, "https://example.com/p/100001", BarcodeFormat.QR_CODE)]
    [InlineData(BarcodeSymbology.DataMatrix, "100001", BarcodeFormat.DATA_MATRIX)]
    [InlineData(BarcodeSymbology.Gs1Code128, "(01)09521234543213", BarcodeFormat.CODE_128)]
    [InlineData(BarcodeSymbology.Gs1DataMatrix, "(01)09521234543213", BarcodeFormat.DATA_MATRIX)]
    public void EverySymbologyReadsBackFromTheDrawnLabel(BarcodeSymbology symbology, string data, BarcodeFormat format)
    {
        bool twoD = symbology is BarcodeSymbology.QrCode or BarcodeSymbology.DataMatrix or BarcodeSymbology.Gs1DataMatrix;
        ZoneSpec code = Zone("code", ZoneType.Barcode, 0.1, 0.1, 2.8, twoD ? 1.8 : 0.8);
        code.Symbology = symbology;
        code.Text = data;
        code.NarrowBar = Length.FromInches(twoD ? 0.03 : 0.01);
        var (config, template) = Design(3, 2, code);

        LabelRender r = new LabelRenderer(config).Render(config.Stations[0], template, SampleProduct(), DateTime.Today);
        Assert.True(r.Printable, string.Join("; ", r.Problems.Select(p => p.Detail)));

        Result? result = Decode(r.Bitmap!, format);
        Assert.NotNull(result);
        string expected = symbology == BarcodeSymbology.UpcA ? data + "2" : data; // UPC-A check digit computed
        expected = expected.Replace("(01)", "01", StringComparison.Ordinal); // GS1's parentheses are for people,
        result = symbology == BarcodeSymbology.Gs1DataMatrix ? new Result(result!.Text.TrimStart('\u001D'), null, null, format) : result; // and FNC1 for the scanner.
        Assert.Equal(format, result!.BarcodeFormat);
        Assert.StartsWith(symbology == BarcodeSymbology.Ean13 ? data : expected, result.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void ABarcodeThatCannotBeEncodedIsRefusedNotDropped()
    {
        ZoneSpec code = Zone("code", ZoneType.Barcode, 0.1, 0.1, 2, 0.5);
        code.Symbology = BarcodeSymbology.UpcA;
        code.Text = "ABC";
        code.NarrowBar = Length.FromInches(0.01);
        var (config, template) = Design(3, 1, code);

        LabelRender r = new LabelRenderer(config).Render(config.Stations[0], template, SampleProduct(), DateTime.Today);
        Assert.False(r.Printable);
        Assert.Equal(ZoneStatus.Refused, r.Zones.Single().Status);
    }

    [Fact]
    public void AMissingStockIsAnErrorAndATooWideOneAWarning()
    {
        var (config, template) = Design(5, 2);
        template.StockId = "nope";
        config.ResolveStocks();
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Where == "templates[t].stock");

        template.StockId = "s";
        config.ResolveStocks();
        // 5" at 305 dpi is 1525 dots; the default printable width is 1248.
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Warning && i.Message.Contains("1525 dots", StringComparison.Ordinal));
    }

    [Fact]
    public void LengthsKeepTheUnitTheyWereWrittenIn()
    {
        Assert.Equal("85diu", Length.Parse("85diu").ToString());
        Assert.Equal("5.312in", Length.Parse("5.312in").ToString());
        Assert.Equal(Length.Parse("1in"), Length.Parse("96diu"));
    }

    [Fact]
    public void EveryDesignSurvivesASaveUnchangedAndRendersTheSame()
    {
        foreach (string path in new[] { Repo.StarterConfigPath, Fixture.ConfigPath })
        {
            LoadResult loaded = ConfigLoader.Load(path);
            Assert.True(loaded.Ok, string.Join(Environment.NewLine, loaded.Issues));
            if (path == Repo.StarterConfigPath)
            {
                Repo.SetUp(loaded.Config!.Stations.Single()); // its products, for the rendering
            }

            AssertRoundTrips(loaded.Config!);
        }
    }

    private static void AssertRoundTrips(LabelConfig config)
    {
        StationProfile station = config.Stations[0];
        Product product = ProductLoader.Load(config, station).Products[0];
        var renderer = new LabelRenderer(config);

        foreach (TemplateSpec original in config.Templates)
        {
            string saved = DesignStore.Serialize(original);
            TemplateSpec copy = DesignStore.Clone(original);
            copy.Stock = original.Stock;

            Assert.Equal(saved, DesignStore.Serialize(copy));

            LabelRender a = renderer.Render(station, original, product, new DateTime(2026, 11, 9));
            LabelRender b = renderer.Render(station, copy, product, new DateTime(2026, 11, 9));
            Assert.Equal(a.Printable, b.Printable);
            Assert.Equal(a.Zones, b.Zones);
            if (a.Bitmap is not null)
            {
                int differ = DotsThatDiffer(a.Bitmap, b.Bitmap!, out string where);
                Assert.True(differ <= RenderJitter,
                    $"{original.Id}: {differ} dots differ after a save that changed nothing, first at {where}");
            }
        }
    }

    /// <summary>
    /// How many dots two renders of one design may differ by. On this development machine
    /// WPF repeats a render exactly. On GitHub's Windows Server runner it does not: two
    /// renders of the same design, with no save between them, were seen to differ in one or
    /// two dots of a 915 x 1525 label, at a letter's edge (2026-12-10). A save that lost a
    /// face, a size, an alignment or a position would move hundreds.
    /// </summary>
    private const int RenderJitter = 16;

    private static int DotsThatDiffer(MonoBitmap a, MonoBitmap b, out string where)
    {
        Assert.Equal((a.Width, a.Height), (b.Width, b.Height));
        int count = 0;
        where = "none";
        for (int y = 0; y < a.Height; y++)
        {
            for (int x = 0; x < a.Width; x++)
            {
                if (a[x, y] != b[x, y] && count++ == 0)
                {
                    where = $"({x}, {y})";
                }
            }
        }

        return count;
    }

    [Fact]
    public void SavingARenamedDesignMovesItsFile()
    {
        using TempFolder dir = Fixture.Temp();
        var (config, template) = Design(3, 2, Zone("bar", ZoneType.Box, 0, 0, 1, 1));
        config.BaseDirectory = dir.Path;
        config.DesignFolder = "designs";

        string first = DesignStore.Save(config, template);
        template.Id = "renamed";
        string second = DesignStore.Save(config, template);

        Assert.False(File.Exists(first));
        Assert.True(File.Exists(second));
        Assert.EndsWith(Path.Combine("templates", "renamed.json"), second, StringComparison.Ordinal);

        DesignStore.Save(config, config.Stocks[0]);
        File.WriteAllText(dir.File("main.jsonc"), """{ "designFolder": "designs", "stations": [] }""");
        LoadResult reloaded = ConfigLoader.Load(dir.File("main.jsonc"));
        Assert.Equal("renamed", reloaded.Config!.Templates.Single().Id);
        Assert.Equal("s", reloaded.Config.Templates.Single().Stock.Id);
    }

    /// <summary>Designs "a" and "b", each saved to its file, the zone id saying which design it is.</summary>
    private static (LabelConfig Config, TemplateSpec A, TemplateSpec B) Saved(TempFolder dir)
    {
        var (config, a) = Design(3, 2, Zone("was-a", ZoneType.Box, 0, 0, 1, 1));
        a.Id = "a";
        var b = new TemplateSpec { Id = "b", Name = "b", StockId = "s", Zones = [Zone("was-b", ZoneType.Box, 0, 0, 1, 1)] };
        config.Templates.Add(b);
        config.ResolveStocks();
        config.BaseDirectory = dir.Path;
        config.DesignFolder = "designs";
        DesignStore.Save(config, config.Stocks, config.Templates, []);
        return (config, a, b);
    }

    private static string Held(TempFolder dir, string id) =>
        DesignStore.Read<TemplateSpec>(dir.File(Path.Combine("designs", "templates", id + ".json")), [])!.Zones.Single().Id;

    [Fact]
    public void ADesignRenamedToAnotherDesignsNameIsNotSavedOverIt()
    {
        // Saved, the copy was written over the other design's file, and the file it had been
        // read from deleted: the other design was gone from disk. Stocks the same.
        using TempFolder dir = Fixture.Temp();
        var (config, a, b) = Saved(dir);

        a.Id = "B";
        var ex = Assert.Throws<InvalidOperationException>(() => DesignStore.Save(config, [], [a], []));
        Assert.Equal("two designs are called \"B\" and \"b\"; give one of them another name", ex.Message);
        Assert.Equal("was-a", Held(dir, "a"));
        Assert.Equal("was-b", Held(dir, "b"));

        config.Stocks.Add(new StockSpec { Id = "S", Width = Length.FromInches(1), Height = Length.FromInches(1) });
        ex = Assert.Throws<InvalidOperationException>(() => DesignStore.Save(config, [config.Stocks[^1]], [], []));
        Assert.Equal("two stocks are called \"s\" and \"S\"; give one of them another name", ex.Message);
    }

    [Fact]
    public void ANewDesignGivenTheNameOfOneDeletedInTheSameSaveIsKept()
    {
        // The new design's file was written, then deleted as the deleted design's.
        using TempFolder dir = Fixture.Temp();
        var (config, a, _) = Saved(dir);

        string gone = a.SourceFile!;
        config.Templates.Remove(a);
        var again = new TemplateSpec { Id = "a", Name = "a", StockId = "s", Zones = [Zone("new-a", ZoneType.Box, 0, 0, 1, 1)] };
        config.Templates.Add(again);
        config.ResolveStocks();
        DesignStore.Save(config, [], [again], [gone]);

        Assert.Equal("new-a", Held(dir, "a"));
        Assert.Equal("was-b", Held(dir, "b"));
    }

    [Fact]
    public void DesignsRenamedEachToTheNextsOldNameAreAllKept()
    {
        // b to c, then a to b: a's new file was written, then deleted as b's old one.
        // And a swap, a to b as b goes to a.
        using TempFolder dir = Fixture.Temp();
        var (config, a, b) = Saved(dir);

        b.Id = "c";
        a.Id = "b";
        DesignStore.Save(config, [], [a, b], []);
        Assert.Equal("was-a", Held(dir, "b"));
        Assert.Equal("was-b", Held(dir, "c"));
        Assert.False(File.Exists(dir.File(Path.Combine("designs", "templates", "a.json"))));

        a.Id = "c";
        b.Id = "b";
        DesignStore.Save(config, [], [a, b], []);
        Assert.Equal("was-a", Held(dir, "c"));
        Assert.Equal("was-b", Held(dir, "b"));
    }

    [Fact]
    public void AFileThatIsNoDesignsIsNotSavedOver()
    {
        // Such as one that could not be read: it is the site's to put right, not to lose.
        using TempFolder dir = Fixture.Temp();
        var (config, a, _) = Saved(dir);
        string other = dir.File(Path.Combine("designs", "templates", "c.json"));
        File.WriteAllText(other, "{ not a design");

        a.Id = "c";
        var ex = Assert.Throws<InvalidOperationException>(() => DesignStore.Save(config, [], [a], []));
        Assert.Contains("designs/templates/c.json is there already", ex.Message, StringComparison.Ordinal);
        Assert.Equal("{ not a design", File.ReadAllText(other));
        Assert.Equal("was-a", Held(dir, "a"));
    }

    private static Result? Decode(MonoBitmap bmp, BarcodeFormat format)
    {
        byte[] gray = new byte[bmp.Width * bmp.Height];
        for (int y = 0; y < bmp.Height; y++)
        {
            for (int x = 0; x < bmp.Width; x++)
            {
                gray[(y * bmp.Width) + x] = bmp[x, y] ? (byte)0 : (byte)255;
            }
        }

        var source = new RGBLuminanceSource(gray, bmp.Width, bmp.Height, RGBLuminanceSource.BitmapFormat.Gray8);
        var hints = new Dictionary<DecodeHintType, object>
        {
            [DecodeHintType.POSSIBLE_FORMATS] = new List<BarcodeFormat> { format },
            [DecodeHintType.TRY_HARDER] = true,
        };
        return new MultiFormatReader().decode(new BinaryBitmap(new HybridBinarizer(source)), hints);
    }
}

public sealed class LocalSettingsTests
{
    private static LabelConfig Config(string? sharedPin) => new() { SettingsPin = sharedPin };

    [Fact]
    public void NoPinAnywhereOpensStraightAway()
    {
        Assert.False(new LocalSettings().PinRequired(Config(null)));
    }

    [Fact]
    public void TheSharedPinIsAskedForUnlessThisMachineSaysOtherwise()
    {
        var local = new LocalSettings();
        Assert.True(local.PinRequired(Config("1234")));
        Assert.True(local.PinMatches(Config("1234"), "1234"));
        Assert.False(local.PinMatches(Config("1234"), "4321"));

        local.SettingsPin = LocalSettings.NoPin;
        Assert.False(local.PinRequired(Config("1234")));
    }

    /// <summary>
    /// The PIN is stored as its scheme, its iterations, a salt and a hash, never as its
    /// digits. The salt and the hash are random hex, so the check is their form, not
    /// that the digits appear nowhere: until 2026-12-18 it asked the latter, and failed
    /// about one run in 700, as when a hash read "...b1724685...".
    /// </summary>
    [Fact]
    public void AMachinesOwnPinIsStoredHashedAndWins()
    {
        var local = new LocalSettings { SettingsPin = LocalSettings.HashPin("2468") };
        Assert.Matches("^pbkdf2-sha256:[0-9]+:[0-9a-f]{32}:[0-9a-f]{64}$", local.SettingsPin);
        Assert.True(local.PinRequired(Config(null)));
        Assert.True(local.PinMatches(Config("1234"), "2468"));
        Assert.False(local.PinMatches(Config("1234"), "1234"));
    }

    [Fact]
    public void APinIsStoredSaltedAndSlowSoTwoComputersStoreItDifferently()
    {
        string one = LocalSettings.HashPin("2468");
        string two = LocalSettings.HashPin("2468");

        Assert.NotEqual(one, two);
        Assert.Matches("^pbkdf2-sha256:600000:[0-9a-f]{32}:[0-9a-f]{64}$", one);
        Assert.True(LocalSettings.IsPin(one, "2468"));
        Assert.True(LocalSettings.IsPin(two, "2468"));
        Assert.False(LocalSettings.IsPin(one, "24680"));
        Assert.False(LocalSettings.IsPin(one, string.Empty));
    }

    [Fact]
    public void APinStoredTheOldWayStillOpensSettings()
    {
        // As 0.3.0 and before stored "2468": one SHA-256, unsalted.
        var local = new LocalSettings { SettingsPin = "sha256:" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("gumption-settings:2468"u8)) };

        Assert.True(local.PinMatches(Config(null), "2468"));
        Assert.False(local.PinMatches(Config(null), "1234"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("2468")]
    [InlineData("sha256:not-hex")]
    [InlineData("pbkdf2-sha256:0:00:0000000000000000000000000000000000")]
    [InlineData("pbkdf2-sha256:600000::0000000000000000000000000000000000")]
    [InlineData("pbkdf2-sha256:600000:00ff:short")]
    [InlineData("pbkdf2-sha256:99999999999:00ff:00000000000000000000000000000000")]
    public void AStoredPinThatIsNotAHashMatchesNothingAndThrowsNothing(string stored)
    {
        Assert.False(LocalSettings.IsPin(stored, "2468"));
        Assert.False(LocalSettings.IsPin(stored, stored));
    }

    [Fact]
    public void SettingsSurviveASaveAndApplyToACopyOfTheStation()
    {
        LabelConfig config = Fixture.Load();
        using TempFolder dir = Fixture.Temp();
        string path = dir.File("settings.json");
        new LocalSettings
        {
            Station = "south",
            Printer = new PrinterProfile { Output = PrinterOutput.Driver, Queue = "Office printer", Dpi = 600 },
            SettingsPin = LocalSettings.HashPin("2468"),
        }.Save(path);

        LocalSettings loaded = LocalSettings.Load(path, out string? error);
        Assert.Null(error);
        StationProfile station = loaded.Apply(config, null)!;
        Assert.Equal("south", station.Id);
        Assert.Equal(PrinterOutput.Driver, station.Printer.Output);
        Assert.Equal(600, station.Printer.Dpi);
        Assert.NotSame(config.FindStation("south"), station);           // the shared station is untouched
        Assert.Equal(305, config.FindStation("south")!.Printer.Dpi);
        Assert.True(loaded.PinMatches(config, "2468"));
    }
}
