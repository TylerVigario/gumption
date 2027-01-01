using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;
using ZXing;
using ZXing.Common;

namespace Gumption.Tests;

/// <summary>A GS1-128 or a GS1 DataMatrix: an item number, a lot, a date or a weight, each under GS1's number for it (D35).</summary>
public sealed class Gs1BarcodeTests
{
    private const char Gs = Gs1Barcode.Separator;
    private const string Gtin = "09521234543213"; // GS1's own example, under a prefix it keeps for examples.

    private static readonly DateTime Packed = new(2026, 12, 25);

    private static Product Item(params (string Field, string Value)[] fields) => Product.FromFields(
        "100001", new[] { ("name", "Test Cheddar"), ("gtin", Gtin) }.Concat(fields).GroupBy(f => f.Item1).ToDictionary(g => g.Key, g => g.Last().Item2));

    private static ZoneSpec Code(string data, BarcodeSymbology symbology = BarcodeSymbology.Gs1Code128, string id = "code") => new()
    {
        Id = id, Type = ZoneType.Barcode, Symbology = symbology, Text = data, NarrowBar = Length.FromInches(symbology == BarcodeSymbology.Gs1Code128 ? 0.01 : 0.03),
        X = Length.FromInches(0.05), Y = Length.FromInches(0.05), Width = Length.FromInches(3.9), Height = Length.FromInches(1.25),
    };

    private static (LabelConfig Config, TemplateSpec Design) Design(string? under, params ZoneSpec[] codes)
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec design = config.FindTemplate("standard")!;
        ZoneSpec text = design.Zones.First(z => z.Type == ZoneType.Text);
        design.Stock.Width = Length.FromInches(4);
        design.Stock.Height = Length.FromInches(3);
        design.Zones.Clear();
        design.Zones.AddRange(codes);
        if (under is not null)
        {
            (text.Id, text.Text, text.When, text.Regulated, text.Wrap) = ("under", under, null, false, true);
            (text.X, text.Y, text.Width, text.Height) = (Length.FromInches(0.1), Length.FromInches(1.5), Length.FromInches(3), Length.FromInches(1));
            design.Zones.Add(text);
        }

        return (config, design);
    }

    private static LabelRender Render((LabelConfig Config, TemplateSpec Design) of, Product? product = null, params (string Question, string Answer)[] answers) =>
        new LabelRenderer(of.Config).Render(
            of.Config.FindStation("north")!, of.Design, product ?? Item(), Packed, answers: answers.ToDictionary(a => a.Question, a => a.Answer, StringComparer.OrdinalIgnoreCase));

    private static LabelRender Render(string data, Product? product = null, params (string Question, string Answer)[] answers) =>
        Render(Design(null, Code(data)), product, answers);

    private static string Says(LabelRender label, string zone = "code")
    {
        Assert.True(label.Printable, string.Join("; ", label.Problems.Select(p => p.Detail)));
        return label.Zones.Single(z => z.ZoneId == zone).Text!;
    }

    private static string Refused(LabelRender label)
    {
        Assert.False(label.Printable);
        return label.Zones.Single(z => z.ZoneId == "code").Detail!;
    }

    /// <summary>What a scanner sends for the drawn bars, a separator as the character GS.</summary>
    private static string Scan(LabelRender label, BarcodeFormat format)
    {
        Assert.True(label.Printable, string.Join("; ", label.Problems.Select(p => p.Detail)));
        MonoBitmap bitmap = label.Bitmap!;
        byte[] luminance = new byte[bitmap.Width * bitmap.Height];
        for (int y = 0; y < bitmap.Height; y++)
        {
            for (int x = 0; x < bitmap.Width; x++)
            {
                luminance[(y * bitmap.Width) + x] = bitmap[x, y] ? (byte)0 : (byte)255;
            }
        }

        var reader = new BarcodeReaderGeneric { Options = new DecodingOptions { PossibleFormats = [format], TryHarder = true, AssumeGS1 = true, PureBarcode = format == BarcodeFormat.DATA_MATRIX } };
        Result? result = reader.Decode(new RGBLuminanceSource(luminance, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.Gray8));
        Assert.NotNull(result);

        // "]C1" and "]d2" are how a scanner says the barcode holds GS1's fields.
        string kind = format == BarcodeFormat.CODE_128 ? "]C1" : "]d2";
        Assert.Equal(kind, result!.ResultMetadata[ResultMetadataType.SYMBOLOGY_IDENTIFIER]);
        string text = result.Text.StartsWith(kind, StringComparison.Ordinal) ? result.Text[kind.Length..] : result.Text;
        return text.TrimStart(Gs); // ZXing.Net's reader gives a Data Matrix's first FNC1 as a separator, which a scanner does not send.
    }

    public static TheoryData<string, string> Lots => new()
    {
        // Lengths either side of a symbol's size, odd and even digits, letters last: what a wrong pad or a missed separator would spoil.
        { "ABC123", "2-1" }, { "A", "1" }, { "abc", "x" }, { "12345", "9" }, { "123456", "12" }, { "LOT-26359/2", "Z_" }, { "A1B2C3D4E5F6G7H8J9K0", "?" },
    };

    [Theory]
    [MemberData(nameof(Lots))]
    public void AScannerReadsEveryFieldFromEither(string lot, string serial)
    {
        // The lot is followed by another field, so something must say where it ends; the date and the last field need nothing.
        string expected = $"01{Gtin}13261225" + $"10{lot}{Gs}21{serial}";
        const string Data = "(01){gtin}(13){packDate:yyMMdd}(10){ask:Lot code}(21){ask:Serial}";
        foreach ((BarcodeSymbology symbology, BarcodeFormat format) in new[] { (BarcodeSymbology.Gs1Code128, BarcodeFormat.CODE_128), (BarcodeSymbology.Gs1DataMatrix, BarcodeFormat.DATA_MATRIX) })
        {
            if (symbology == BarcodeSymbology.Gs1Code128 && expected.Length > 48)
            {
                continue;
            }

            LabelRender label = Render(Design(null, Code(Data, symbology)), null, ("Lot code", lot), ("Serial", serial));
            Assert.Equal(expected, Scan(label, format));
            Assert.Equal($"(01){Gtin}(13)261225(10){lot}(21){serial}", Says(label));
        }
    }

    [Fact]
    public void ADataMatrixReadsBackAtEverySizeItPrints()
    {
        // One character more each time, through the symbols of one region and into those of four.
        for (int length = 1; length <= 90; length++)
        {
            string note = string.Concat(Enumerable.Range(0, length).Select(i => "AB7c-9"[i % 6]));
            ZoneSpec code = Code("(91){note}", BarcodeSymbology.Gs1DataMatrix);
            code.NarrowBar = Length.FromInches(0.02);
            Assert.Equal("91" + note, Scan(Render(Design(null, code), Item(("note", note))), BarcodeFormat.DATA_MATRIX));
        }
    }

    [Fact]
    public void GS1sListIsReadWhole()
    {
        // General Specifications 26.0, table 7-6: these first two digits, and no others, need no separator.
        string[] predefined = ["00", "01", "02", "03", "04", "11", "12", "13", "14", "15", "16", "17", "18", "19", "20", "31", "32", "33", "34", "35", "36", "41"];
        Gs1Identifier[] all = [.. Gs1Identifier.All];
        Assert.Equal(541, all.Length); // 224 lines, some of them a range, in the release of 2026-01-27.
        Assert.All(all, i => Assert.Equal(predefined.Contains(i.Code[..2]), i.Predefined));
        Assert.Equal(["(8110)", "(8112)"], all.Where(i => i.Title.Length == 0).Select(i => i.ToString()).Order()); // Its coupons, which it gives no name.
        Assert.All(all, i => Assert.NotEmpty(i.StandIn("Lot code")));

        Assert.Equal("(3202) NET WEIGHT (lb)", Gs1Identifier.Find("3202")!.ToString());
        Assert.Equal("(10) BATCH/LOT", Gs1Identifier.Find("10")!.ToString());
        Assert.Null(Gs1Identifier.Find("3206"));
        Assert.Null(Gs1Identifier.Find("05"));
    }

    [Theory]
    [InlineData("01", "09521234543213", "09521234543213")]
    [InlineData("01", "036000291452", "00036000291452")] // A UPC-A's twelve digits.
    [InlineData("01", "4006381333931", "04006381333931")] // An EAN-13's thirteen.
    [InlineData("01", "96385074", "00000096385074")] // A GTIN-8.
    [InlineData("15", "261200", "261200")] // GS1's "some day in December".
    [InlineData("3202", "42.15", "004215")] // The foodservice distributor's example, 42.15 lb.
    [InlineData("3202", "004215", "004215")]
    [InlineData("3202", "8", "000800")]
    [InlineData("3203", "42.150", "042150")]
    [InlineData("3200", "42", "000042")]
    [InlineData("3103", "0.5", "000500")]
    [InlineData("3922", "9.16", "916")]
    [InlineData("3922", "12", "1200")] // An amount without a point is still dollars.
    [InlineData("3932", "8409.16", "840916")] // The currency's three digits, and the amount.
    [InlineData("37", "24", "24")]
    [InlineData("10", "a%Lot_9", "a%Lot_9")]
    [InlineData("8010", "AB-1/2#", "AB-1/2#")]
    [InlineData("8003", "09521234543213A7", "09521234543213A7")]
    public void AValueIsWrittenAsTheBarcodeHoldsIt(string code, string value, string expected) =>
        Assert.Equal(expected, Gs1Identifier.Find(code)!.Write(value));

    [Theory]
    [InlineData("01", "09521234543214", "ends in 4, and its other digits make its check digit 3")]
    [InlineData("01", "036000291453", "ends in 3, and its other digits make its check digit 2")]
    [InlineData("01", "0952123454321", "check digit")]
    [InlineData("01", "12345", "is 5 characters, and (01) takes 14")]
    [InlineData("01", "0952123454321X", "has 'X' in it, and only digits go there")]
    [InlineData("10", "A 17", "has a space in it")]
    [InlineData("10", "A#17", "has '#' in it")]
    [InlineData("10", "A\u001D21B", "in it, and only letters, digits and")]
    [InlineData("10", "123456789012345678901", "is 21 characters, and (10) takes no more than 20")]
    [InlineData("13", "26359", "is 5 characters, and (13) takes 6")]
    [InlineData("13", "261301", "is not a date as GS1 writes one")]
    [InlineData("13", "260229", "is not a date as GS1 writes one")]
    [InlineData("7006", "261200", "is not a date as GS1 writes one")]
    [InlineData("3202", "42.155", "has more decimals than the 2 that (3202) holds")]
    [InlineData("3200", "42.5", "has decimals, and (3200) holds none")]
    [InlineData("3202", "12345.67", "is 7 characters, and (3202) takes 6")]
    [InlineData("3202", "-1.00", "is not a number")]
    [InlineData("3202", "1,000", "is not a number")]
    [InlineData("8010", "abc", "only capital letters")]
    public void AValueGS1DoesNotAllowIsRefused(string code, string value, string says)
    {
        string said = Assert.Throws<FieldFormatException>(() => Gs1Identifier.Find(code)!.Write(value)).Message;
        Assert.StartsWith($"({code}) ", said, StringComparison.Ordinal);
        Assert.Contains(says, said, StringComparison.Ordinal);
    }

    [Fact]
    public void AFieldWithNothingInItIsLeftOutOnlyOnALineOfItsOwn()
    {
        const string Lines = "(01){gtin}\n(15){bestBy:yyMMdd}\r\n(10){lot}";
        Assert.Equal($"(01){Gtin}(15)261230(10)A17", Says(Render(Lines, Item(("shelfLifeDays", "5"), ("lot", "A17")))));
        Assert.Equal($"(01){Gtin}(10)A17", Says(Render(Lines, Item(("lot", "A17")))));
        Assert.Equal($"(01){Gtin}", Says(Render(Lines)));

        string together = Refused(Render("(01){gtin}(10){lot}"));
        Assert.Contains("(10) BATCH/LOT: this product has nothing for {lot}. Put it on a line of its own", together, StringComparison.Ordinal);

        // The rest is about the item, so its number is never left out.
        string none = Refused(Render(Lines, Item(("gtin", ""), ("lot", "A17"))));
        Assert.Equal("(01) GTIN: this product has nothing for {gtin}", none);
    }

    [Fact]
    public void ALotThatLooksLikeAFieldIsStillALot()
    {
        LabelRender label = Render("(01){gtin}(10){ask:Lot (10)}", null, ("Lot (10)", "A(21)B"));
        Assert.Equal($"01{Gtin}10A(21)B", Scan(label, BarcodeFormat.CODE_128));
    }

    [Fact]
    public void AWeighedPackageCarriesTheWeightEntered()
    {
        const string Data = "(01){gtin}\n(3202){packageWeight}\n(10){lot}";
        Product weighed = Item(("weighed", "yes"), ("lot", "7"));
        (LabelConfig config, TemplateSpec design) = Design(null, Code(Data));
        StationProfile station = config.FindStation("north")!;
        Assert.Equal([WeighedPackage.Question], CounterQuestions.For(design, new FieldContext(weighed, station, design, Packed)));
        Assert.Equal($"(01){Gtin}(3202)004215(10)7", Says(Render(Data, weighed, (WeighedPackage.Question.Label, "42.15"))));
        Assert.Contains("is not entered", Refused(Render(Data, weighed)), StringComparison.Ordinal);
        Assert.Contains("as the scale shows it", Refused(Render(Data, weighed, (WeighedPackage.Question.Label, "4215"))), StringComparison.Ordinal);

        // One that is not weighed has no weight to carry, and asks for none.
        Assert.Equal($"(01){Gtin}(10)7", Says(Render(Data, Item(("lot", "7")))));
        Assert.Empty(CounterQuestions.For(design, new FieldContext(Item(), station, design, Packed)));
        Assert.Contains("weighed", DesignFields.ProductFields(config, station));

        // In words it would be a net weight held to nothing.
        LabelRender words = Render(Design("NET WT {packageWeight} LB", Code("(01){gtin}")), weighed, (WeighedPackage.Question.Label, "42.15"));
        Assert.Contains("is for a barcode", words.Zones.Single(z => z.ZoneId == "under").Detail, StringComparison.Ordinal);
    }

    /// <summary>The example in docs/designs.md, "A barcode for a case", and the split it advises for a 4 in label, at GS1's size.</summary>
    [Fact]
    public void TheGuidesCaseLabelPrints()
    {
        Product weighed = Item(("weighed", "yes"));
        (string, string)[] entered = [(WeighedPackage.Question.Label, "42.15"), ("Lot code", "ABC123")];
        LabelRender label = Render("(01){gtin}\n(13){packDate:yyMMdd}\n(3202){packageWeight}\n(10){ask:Lot code}", weighed, entered);
        Assert.Equal($"01{Gtin}13261225320200421510ABC123", Scan(label, BarcodeFormat.CODE_128));

        (LabelConfig config, TemplateSpec design) = Design("{gs1Text}", Code("(01){gtin}"), Code("(13){packDate:yyMMdd}\n(10){ask:Lot code}", id: "rest"));
        foreach (ZoneSpec code in design.Zones.Take(2))
        {
            (code.X, code.Width, code.NarrowBar) = (Length.Zero, Length.FromInches(4), Length.FromInches(0.02));
        }

        Assert.All(design.Zones, z => Assert.Null(Preflight.AdviceFor(design, z, 305)));
        LabelRender split = Render((config, design), weighed, entered);
        Assert.True(split.Printable, string.Join("; ", split.Problems.Select(p => p.Detail)));
        Assert.Equal("(13)261225(10)ABC123", Says(split, "rest"));
    }

    [Fact]
    public void TheTextBesideItSaysWhatItSays()
    {
        const string Data = "(01){gtin}(15)261230(10){ask:Lot code}";
        string Under(LabelRender label) => Says(label, "under").Replace("\u2060", "", StringComparison.Ordinal);

        LabelRender label = Render(Design("{gs1Text}", Code(Data)), null, ("Lot code", "7-A"));
        Assert.Equal($"(01)\u00A0{Gtin} (15)\u00A0261230 (10)\u00A07-A", Under(label));

        // Two barcodes, a square of the same, and one line of each: every field is said once.
        ZoneSpec[] three = [Code("(01){gtin}(15)261230"), Code("(10){ask:Lot code}", id: "lot"), Code(Data, BarcodeSymbology.Gs1DataMatrix, "square")];
        Assert.Equal(Under(label), Under(Render(Design("{gs1Text}", three), null, ("Lot code", "7-A"))));
        Assert.Equal($"(10)\u00A07-A\n(01)\u00A0{Gtin} (15)\u00A0261230", Under(Render(Design("{gs1Text:10}\n{gs1Text:01 15}", three), null, ("Lot code", "7-A"))));

        // Empty where the barcode is refused or nobody is asked, so it is the barcode that says why.
        LabelRender refused = Render(Design("{gs1Text}", Code(Data)), null, ("Lot code", "7 A"));
        Assert.Equal(["code"], refused.Problems.Select(p => p.ZoneId));
        (LabelConfig config, TemplateSpec design) = Design("{gs1Text}", Code(Data));
        LabelRender unasked = new LabelRenderer(config).Render(config.FindStation("north")!, design, Item(), Packed, rasterize: false);
        Assert.True(unasked.Printable);
        Assert.All(unasked.Zones, z => Assert.Equal(ZoneStatus.Hidden, z.Status));

        Assert.Contains("this design has none", Problem(Render(Design("{gs1Text}"))), StringComparison.Ordinal);
        Assert.Contains("has (21)", Problem(Render(Design("{gs1Text:21}", Code("(01){gtin}")))), StringComparison.Ordinal);
        Assert.Contains("it is what the barcode says", Refused(Render("(10){gs1Text}")), StringComparison.Ordinal);
        ZoneSpec itself = Code("(01){gtin}");
        itself.When = "{gs1Text}";
        Assert.Contains("it is what the barcode says", Refused(Render(Design(null, itself))), StringComparison.Ordinal);

        static string Problem(LabelRender label) => label.Zones.Single(z => z.ZoneId == "under").Detail!;
    }

    /// <summary>GS1 General Specifications 26.0, 4.14: a field "SHALL NOT be broken into multiple lines".</summary>
    [Fact]
    public void AFieldOfTheTextDoesNotBreakAcrossLines()
    {
        const string Lot = "A%B?C!D(E)F-GH";
        int Lines(string text, double width)
        {
            (LabelConfig config, TemplateSpec design) = Design(text, Code("(01){gtin}(10){lot}"));
            ZoneSpec under = design.Zones[1];
            (under.Size, under.Width) = (Length.FromPoints(10), Length.FromInches(width));
            LabelRender label = Render((config, design), Item(("lot", Lot)));
            Assert.True(label.Printable, string.Join("; ", label.Problems.Select(p => p.Detail)));
            int top = Length.FromInches(1.4).ToDots(label.Dpi), rows = 0;
            bool ink = false;
            for (int y = top; y < label.Bitmap!.Height; y++)
            {
                bool now = Enumerable.Range(0, label.Bitmap.Width).Any(x => label.Bitmap[x, y]);
                rows += now && !ink ? 1 : 0;
                ink = now;
            }

            return rows;
        }

        // Each field fits a line, and both do not. Broken where the marks let a line break, the lot would still take two.
        Assert.Equal(1, Lines("{gs1Text:10}", 1.5));
        Assert.Equal(2, Lines("{gs1Text}", 1.5));
        for (double width = 1.5; width < 2.6; width += 0.1)
        {
            (LabelConfig config, TemplateSpec design) = Design("{gs1Text}", Code("(01){gtin}(10){lot}"));
            Assert.Equal(2, Lines("{gs1Text}", width));
        }
    }

    [Theory]
    [InlineData("{gtin}", "starts with the number GS1 gives its kind")]
    [InlineData("{gtin}(10){lot}", "starts with the number GS1 gives its kind")]
    [InlineData("(01){gtin}\n{lot}", "starts with the number GS1 gives its kind")]
    [InlineData("(1){gtin}", "starts with the number GS1 gives its kind")]
    [InlineData("(05){gtin}", "(05) is not one of GS1's application identifiers")]
    [InlineData("(3206){lot}", "(3206) is not one of GS1's application identifiers")]
    [InlineData("(01)(10){lot}", "(01) GTIN has nothing after it")]
    [InlineData("(01){gtin}(10){lot}(10)2", "(10) BATCH/LOT is there more than once")]
    public void DataThatIsNotGS1sDoesNotLoad(string data, string says)
    {
        (LabelConfig config, TemplateSpec _) = Design(null, Code(data));
        ConfigIssue issue = Assert.Single(ConfigLoader.Validate(config), i => i.Where == "templates[standard].zones[code].text");
        Assert.Equal(IssueSeverity.Error, issue.Severity);
        Assert.Contains(says, issue.Message, StringComparison.Ordinal);
        Assert.Contains(says, Refused(Render(data)), StringComparison.Ordinal);
    }

    [Fact]
    public void TextNamingNoFieldDoesNotLoad()
    {
        (LabelConfig config, TemplateSpec design) = Design("{gs1Text:lot}", Code("(01){gtin}(10){lot}"));
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Message.Contains("lot is not one of GS1's application identifiers", StringComparison.Ordinal));
        design.Zones[1].Text = "{gs1Text:01, 10}";
        Assert.DoesNotContain(ConfigLoader.Validate(config), i => i.Message.Contains("gs1Text", StringComparison.Ordinal));
        Assert.DoesNotContain("gs1Text", DesignFields.ProductFields(config, config.FindStation("north")!));
    }

    [Fact]
    public void AGS1128HoldsNoMoreThanGS1Allows()
    {
        // 16 for the item number, 10 for a weight, 2 and 20 for a lot: 48.
        const string Data = "(01){gtin}(3202)1.50(10){lot}";
        Assert.Equal(48, Scan(Render(Data, Item(("lot", "12345678901234567890"))), BarcodeFormat.CODE_128).Length);
        string over = Refused(Render("(01){gtin}(3202)1.50(21)1(10){lot}", Item(("lot", "12345678901234567890"))));
        Assert.Contains("is 52 characters, and a GS1-128 holds 48", over, StringComparison.Ordinal);

        (LabelConfig config, TemplateSpec design) = Design(null, Code(Data));
        design.Stock.Width = Length.FromInches(12);
        (design.Zones[0].Width, design.Zones[0].NarrowBar) = (Length.FromInches(11.9), Length.FromInches(0.03));
        Assert.Contains("and GS1 allows 6.5", Refused(Render((config, design), Item(("lot", "12345678901234567890")))), StringComparison.Ordinal);
    }

    [Fact]
    public void ABarcodeThatHasAPriceForARegisterIsNotOneOfThese() =>
        Assert.Contains("this is GS1-128", Refused(Render("(01){gtin}(3922){barcodePrice:5}", Item(("price", "9.16")))), StringComparison.Ordinal);

    /// <summary>On the Design screen a question stands in for its answer, which as a lot, a count or a date it could not be.</summary>
    [Fact]
    public void AQuestionStandsInForAnswersOfEveryKind()
    {
        (LabelConfig config, TemplateSpec design) = Design("{gs1Text}", Code("(01){ask:Case GTIN}(13){ask:Packed on}"), Code("(10){packDate:yyjjj}-{ask:Lot code}(37){ask:How many}", id: "lot"));
        LabelRender label = new LabelRenderer(config).Render(
            config.FindStation("north")!, design, Item(), Packed, answers: CounterQuestions.StandIns(design, Item(), Packed));
        Assert.Equal("(01)00000000000000(13)000000", Says(label));
        Assert.Equal("(10)26359-Lotcode(37)0", Says(label, "lot"));
    }

    [Fact]
    public void ADesignIsToldWhatGS1AsksOfACase()
    {
        (LabelConfig _, TemplateSpec design) = Design("{gs1Text}", Code("(01){gtin}(10){lot}"));
        ZoneSpec code = design.Zones[0];
        Assert.Equal(
            "A scanner on a conveyor may not read this barcode. Its narrow bars print 0.0099 in wide, and GS1 asks for 0.0195 in or more on a case: " +
            "set the narrow bar to 0.02in or more. A case too small for that may have bars down to 0.0098 in wide and 0.5 in tall.",
            Preflight.AdviceFor(design, code, 203));

        foreach (int dpi in new[] { 203, 300, 305, 406, 600, 609 })
        {
            code.NarrowBar = Length.FromInches(0.02);
            Assert.Null(Preflight.AdviceFor(design, code, dpi));
        }

        code.Height = Length.FromInches(0.5);
        Assert.Contains("The bars are 0.5 in tall, and GS1 asks for 1.25 in on a case.", Preflight.AdviceFor(design, code, 203), StringComparison.Ordinal);
        (code.Height, code.NarrowBar) = (Length.FromInches(1.25), Length.FromInches(0.05));
        Assert.Contains("GS1 allows no more than 0.04 in", Preflight.AdviceFor(design, code, 203), StringComparison.Ordinal);

        (code.Symbology, code.NarrowBar) = (BarcodeSymbology.Gs1DataMatrix, Length.FromInches(0.01));
        Assert.Contains("set the module to 0.02in or more", Preflight.AdviceFor(design, code, 203), StringComparison.Ordinal);
        code.NarrowBar = Length.FromInches(0.02);
        Assert.Null(Preflight.AdviceFor(design, code, 203));
        Assert.Equal("Squares print 4 dots wide at 203 dpi: 0.0197 in.", RegisterBarcode.BarSize(code, 203));
    }

    [Fact]
    public void ADesignIsToldWhatGoesTogether()
    {
        string? Advice(string? under, params ZoneSpec[] codes)
        {
            foreach (ZoneSpec code in codes)
            {
                code.NarrowBar = Length.FromInches(0.02);
            }

            (LabelConfig _, TemplateSpec design) = Design(under, codes);
            return Preflight.AdviceFor(design, codes[0], 305);
        }

        Assert.Equal("GS1 asks for what a barcode says in text beside it, to key when it will not scan: add a text element with {gs1Text}.", Advice(null, Code("(01){gtin}(10){lot}")));
        Assert.EndsWith("add a text element with {gs1Text}, which has (10) too.", Advice("{gs1Text:01}", Code("(01){gtin}(10){lot}")), StringComparison.Ordinal);

        Assert.StartsWith("(10) BATCH/LOT means nothing to a scanner without (01), or (02), or (03), or (8006), or (8026): add it here, unless", Advice("{gs1Text}", Code("(10){lot}")), StringComparison.Ordinal);
        Assert.Null(Advice("{gs1Text}", Code("(10){lot}"), Code("(01){gtin}", id: "item")));
        Assert.Contains("(3922) PRICE means nothing to a scanner without (30), or (31nn)", Advice("{gs1Text}", Code("(01){gtin}(3922){price}")), StringComparison.Ordinal);
        Assert.Null(Advice("{gs1Text}", Code("(01){gtin}(3202)1.5(3922){price}")));
        Assert.Contains("GS1 does not allow (01) GTIN beside (37) on one item.", Advice("{gs1Text}", Code("(01){gtin}(37)5")), StringComparison.Ordinal);
        Assert.Contains("GS1 does not allow (3202) NET WEIGHT (lb) beside (3203) on one item.", Advice("{gs1Text}", Code("(01){gtin}(3202)1(3203)1")), StringComparison.Ordinal);

        // What will not load is said first, alone.
        Assert.Null(Advice(null, Code("(05)1")));
    }
}
