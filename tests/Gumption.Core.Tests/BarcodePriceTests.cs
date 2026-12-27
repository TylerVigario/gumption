using Gumption.Configuration;
using Gumption.Data;
using Gumption.Fields;
using Gumption.Rendering;
using Gumption.Typography;
using Xunit;
using ZXing;
using ZXing.Common;

namespace Gumption.Tests;

/// <summary>A price in a barcode for a register to charge (D31).</summary>
public sealed class BarcodePriceTests
{
    private const string FourDigits = "2{itemNumber:D5}{barcodePrice:check 4}";

    private static Product Item(string code = "12345", string? price = "19.95", string? weighed = null, string? pricePer = null)
    {
        var fields = new Dictionary<string, string> { ["name"] = "Test Cheddar" };
        foreach ((string field, string? value) in new[] { ("price", price), ("weighed", weighed), ("pricePer", pricePer) })
        {
            if (value is not null)
            {
                fields[field] = value;
            }
        }

        return Product.FromFields(code, fields);
    }

    private static Dictionary<string, string> Entered(string weight) => new() { [WeighedPackage.Question.Label] = weight };

    private static (LabelConfig Config, TemplateSpec Design) Design(string data, BarcodeSymbology symbology = BarcodeSymbology.UpcA, string? under = null)
    {
        LabelConfig config = Fixture.Load();
        TemplateSpec design = config.FindTemplate("standard")!;
        ZoneSpec text = design.Zones.First(z => z.Type == ZoneType.Text);
        design.Zones.Clear();
        design.Zones.Add(new ZoneSpec
        {
            Id = "code", Type = ZoneType.Barcode, Symbology = symbology, Text = data, NarrowBar = Length.FromInches(0.013),
            X = Length.FromInches(0.1), Y = Length.FromInches(0.1), Width = Length.FromInches(2), Height = Length.FromInches(0.72),
        });
        if (under is not null)
        {
            text.Text = under;
            text.When = null;
            text.Regulated = false;
            design.Zones.Add(text);
        }

        return (config, design);
    }

    private static LabelRender Render(string data, Product product, BarcodeSymbology symbology = BarcodeSymbology.UpcA, Dictionary<string, string>? answers = null, string? under = null)
    {
        (LabelConfig config, TemplateSpec design) = Design(data, symbology, under);
        return new LabelRenderer(config).Render(config.FindStation("north")!, design, product, new DateTime(2026, 12, 25), answers: answers);
    }

    private static string Refused(LabelRender label)
    {
        Assert.False(label.Printable);
        return label.Zones.Single(z => z.ZoneId == "code").Detail!;
    }

    /// <summary>What a scanner reads from the drawn bars.</summary>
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

        var reader = new BarcodeReaderGeneric { Options = new DecodingOptions { PossibleFormats = [format], TryHarder = true } };
        Result? read = reader.Decode(new RGBLuminanceSource(luminance, bitmap.Width, bitmap.Height, RGBLuminanceSource.BitmapFormat.Gray8));
        Assert.NotNull(read);
        return read.Text;
    }

    [Theory]
    [InlineData("2875", '9')] // GS1 General Specifications 26.0, table 7-15
    [InlineData("14685", '6')] // and table 7-17
    [InlineData("9999", '6')] // a register maker's example, 298765699991
    [InlineData("0000", '0')]
    [InlineData("00000", '0')]
    public void ThePriceCheckDigitIsTheStandards(string price, char expected) => Assert.Equal(expected, BarcodePrice.CheckDigit(price));

    [Fact]
    public void NoOneDigitMisreadPassesThePriceCheckDigit()
    {
        foreach (string price in new[] { "0499", "1995", "9999", "01995", "12869" })
        {
            for (int at = 0; at < price.Length; at++)
            {
                foreach (char wrong in "0123456789".Where(c => c != price[at]))
                {
                    string misread = price[..at] + wrong + price[(at + 1)..];
                    Assert.NotEqual(BarcodePrice.CheckDigit(price), BarcodePrice.CheckDigit(misread));
                }
            }
        }
    }

    [Theory]
    // The layouts registers document, each with its own digits around the price. The last two
    // are printed in their maker's guide with a last digit no scanner would pass.
    [InlineData("2{itemNumber:D5}{barcodePrice:check 4}", BarcodeSymbology.UpcA, "98765", "99.99", "298765699991")]
    [InlineData("2{itemNumber:D5}{barcodePrice:5}", BarcodeSymbology.UpcA, "98765", "999.99", "298765999992")]
    [InlineData("2{itemNumber:D5}{barcodePrice:5}", BarcodeSymbology.UpcA, "25", "4.89", "200025004896")]
    [InlineData("2{itemNumber:D5}0{barcodePrice:4}", BarcodeSymbology.UpcA, "101", "34.12", "200101034120")]
    [InlineData("20{itemNumber:D5}{barcodePrice:5}", BarcodeSymbology.Ean13, "12345", "198.95", "2012345198951")]
    [InlineData("02{itemNumber:D5}{barcodePrice:5}", BarcodeSymbology.Ean13, "12345", "198.95", "0212345198957")]
    public void AScannerReadsWhatTheRegisterExpects(string data, BarcodeSymbology symbology, string code, string price, string expected)
    {
        LabelRender label = Render(data, Item(code, price), symbology, under: "{barcodeDigits}");
        BarcodeFormat format = symbology == BarcodeSymbology.UpcA ? BarcodeFormat.UPC_A : BarcodeFormat.EAN_13;
        Assert.Equal(expected, Scan(label, format));
        Assert.Equal(expected, label.Zones.Single(z => z.Type == ZoneType.Text).Text);
    }

    [Fact]
    public void AWeighedPackagesTotalIsWhatItCarries()
    {
        Product cheese = Item(price: "5.99", weighed: "yes", pricePer: "lb");
        Assert.Equal("0916", FieldFormatter.Expand("{barcodePrice:4}", Context(cheese, Entered("1.53"))));
        Assert.Equal("0000", FieldFormatter.Expand("{barcodePrice:4}", Context(cheese, null))); // the preflight, where no one is asked
        Assert.Equal("0599", FieldFormatter.Expand("{barcodePrice:4}", Context(Item(price: "5.99", weighed: "yes", pricePer: "each"), Entered("1.53"))));
        Assert.Contains("not entered", Refused(Render(FourDigits, cheese, answers: [])), StringComparison.Ordinal);
    }

    private static FieldContext Context(Product product, IReadOnlyDictionary<string, string>? answers)
    {
        LabelConfig config = Fixture.Load();
        return new FieldContext(product, config.FindStation("north")!, config.FindTemplate("standard")!, DateTime.Today) { Answers = answers };
    }

    [Theory]
    [InlineData("100.00", null, null, "does not fit the 4 digits")]
    [InlineData("", null, null, "is not a price")]
    [InlineData("0", null, null, "is not a price")]
    [InlineData("6.505", null, null, "is not a price")]
    [InlineData("5.99", null, "lb", "nothing says what the package costs")]
    [InlineData("5.99", "yes", null, "give it pricePer")]
    [InlineData("0.30", "yes", "lb", "$0.00")]
    public void APriceTheRegisterWouldGetWrongIsRefused(string price, string? weighed, string? pricePer, string says) =>
        Assert.Contains(says, Refused(Render(FourDigits, Item(price: price, weighed: weighed, pricePer: pricePer), answers: Entered("0.01"))), StringComparison.Ordinal);

    [Fact]
    public void ACodeThatDoesNotFitIsRefusedEvenWhereItsLastDigitPassesForTheCheckDigit()
    {
        int passed = 0;
        for (int code = 200001; code <= 200040; code++)
        {
            string says = Refused(Render(FourDigits, Item(code.ToString(System.Globalization.CultureInfo.InvariantCulture))));
            Assert.Contains("is not the 11 digits", says, StringComparison.Ordinal);

            // The same twelve digits, typed rather than composed, are a barcode when the last one fits.
            string data = $"2{code}{BarcodePrice.CheckDigit("1995")}1995";
            passed += Render(data, Item()).Printable ? 1 : 0;
        }

        Assert.InRange(passed, 1, 10);
    }

    [Theory]
    [InlineData("0{itemNumber:D5}{barcodePrice:5}", BarcodeSymbology.UpcA, "another company's")]
    [InlineData("40{itemNumber:D5}{barcodePrice:5}", BarcodeSymbology.Ean13, "another company's")]
    [InlineData("2{itemNumber:D5}{barcodePrice:4}", BarcodeSymbology.UpcA, "is not the 11 digits")]
    [InlineData("2{itemNumber:D5}{barcodePrice:5}", BarcodeSymbology.Code128, "UPC-A or an EAN-13")]
    public void ADesignARegisterCouldNotReadIsRefused(string data, BarcodeSymbology symbology, string says) =>
        Assert.Contains(says, Refused(Render(data, Item(), symbology)), StringComparison.Ordinal);

    [Theory]
    [InlineData("{barcodePrice}")]
    [InlineData("{barcodePrice:0.00}")]
    [InlineData("{barcodePrice:check}")]
    [InlineData("{barcodePrice:check 6}")]
    public void ADesignThatDoesNotSayTheDigitsIsAnError(string data)
    {
        (LabelConfig config, _) = Design("2{itemNumber:D5}" + data);
        Assert.Contains(ConfigLoader.Validate(config), i => i.Severity == IssueSeverity.Error && i.Message.Contains("check 4 or check 5", StringComparison.Ordinal));
        Assert.DoesNotContain(ConfigLoader.Validate(Design(FourDigits, under: "{barcodeDigits}").Config), i => i.Message.Contains("{barcode", StringComparison.Ordinal));
    }

    [Fact]
    public void TheDigitsUnderneathFollowTheBarcode()
    {
        static string Under(LabelRender label) => label.Zones.Single(z => z.Type == ZoneType.Text) is { Status: ZoneStatus.Drawn } zone ? zone.Text! : string.Empty;

        // With its check digit already, or for the counter to finish, or not printed at all.
        Assert.Equal("036000291452", Under(Render("036000291452", Item(), under: "{barcodeDigits}")));
        Assert.Equal("036000291452", Under(Render("03600029145", Item(), under: "{barcodeDigits}")));
        Assert.Empty(Under(Render("2{ask:Code}00000", Item(), under: "{barcodeDigits}")));

        (LabelConfig config, TemplateSpec design) = Design("03600029145", under: "{barcodeDigits}");
        design.Zones[0].When = "{upc}";
        Assert.Empty(Under(new LabelRenderer(config).Render(config.FindStation("north")!, design, Item(), DateTime.Today)));

        // Neither its own data nor its condition can ask for them.
        Assert.Contains("its own", Refused(Render("{barcodeDigits}", Item())), StringComparison.Ordinal);
        design.Zones[0].When = "{barcodeDigits}";
        Assert.False(new LabelRenderer(config).Render(config.FindStation("north")!, design, Item(), DateTime.Today).Printable);

        // Under one that is refused they say nothing more: the barcode says why.
        LabelRender over = Render(FourDigits, Item(price: "101.83"), under: "{barcodeDigits}");
        Assert.Contains("$101.83 does not fit", Assert.Single(over.Problems).Detail, StringComparison.Ordinal);

        LabelRender none = Render("12345", Item(), BarcodeSymbology.Code128, under: "{barcodeDigits}");
        Assert.Contains("has neither", none.Zones.Single(z => z.Type == ZoneType.Text).Detail, StringComparison.Ordinal);
    }

    [Fact]
    public void ADesignWithOneIsNoShelfTagAndReadsItsFields()
    {
        (LabelConfig config, TemplateSpec design) = Design("{itemNumber}", BarcodeSymbology.Code128, "${price}");
        Assert.True(ShelfTag.Is(design));

        (config, design) = Design(FourDigits, under: "${price} {barcodeDigits}");
        Assert.False(ShelfTag.Is(design));
        IReadOnlyList<string> fields = DesignFields.ProductFields(config, config.FindStation("north")!);
        Assert.Contains("weighed", fields);
        Assert.Contains("pricePer", fields);
        Assert.DoesNotContain(fields, f => f.StartsWith("barcode", StringComparison.OrdinalIgnoreCase));
    }
}
