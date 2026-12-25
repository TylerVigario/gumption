using System.Globalization;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// What a number in a workbook's cell reads as, from the number and its format (D32): what
/// Excel shows, written plainly. The expected values were checked against LibreOffice's CSV
/// export of the same formats and numbers, "as shown".
/// </summary>
public sealed class ExcelNumberFormatTests
{
    [Theory]
    // As stored, on the 15 digits Excel keeps: what a person typed, not the binary number nearest it.
    [InlineData("General", 5.99, "5.99")]
    [InlineData("General", 0.30000000000000004, "0.3")]
    [InlineData("General", 36000291452, "36000291452")]
    [InlineData("General", 0.0000001, "0.0000001")]
    [InlineData("@", 42, "42")]
    // Rounded to the places shown, a half away from zero.
    [InlineData("0.00", 2.675, "2.68")]
    [InlineData("0.00", 1.005, "1.01")]
    [InlineData("0.00", 8.0865, "8.09")]
    [InlineData("0.00", 6.5, "6.50")]
    [InlineData("0.00", -0.004, "0.00")]
    [InlineData("0.##", 42, "42")]
    [InlineData("#.00", 0.3, "0.30")]
    [InlineData("0.000000000000000000", 0.1, "0.100000000000000000")]
    // The zeros a format puts first are shown, so they are read.
    [InlineData("00000", 42, "00042")]
    [InlineData("000000000000", 36000291452, "036000291452")]
    // A currency, separators, a colour and parentheses are not part of a number.
    [InlineData("\"$\"#,##0.00", 1234.5, "1234.50")]
    [InlineData("[$$-409]#,##0.00", 1234.5, "1234.50")]
    [InlineData("[$€-2] #,##0.00", 5.99, "5.99")]
    [InlineData("#,##0.00\\ \"zł\"", 62.36, "62.36")]
    [InlineData("_(\"$\"* #,##0.00_);_(\"$\"* \\(#,##0.00\\);_(\"$\"* \"-\"??_);_(@_)", 5.99, "5.99")]
    [InlineData("_(\"$\"* #,##0.00_);_(\"$\"* \\(#,##0.00\\);_(\"$\"* \"-\"??_);_(@_)", -5.99, "-5.99")]
    [InlineData("_(\"$\"* #,##0.00_);_(\"$\"* \\(#,##0.00\\);_(\"$\"* \"-\"??_);_(@_)", 0, "0")]
    [InlineData("$#,##0.00;[Red]$#,##0.00", -5.99, "-5.99")]
    // Any other text is part of what is shown.
    [InlineData("0.0 \"oz\"", 8, "8.0 oz")]
    [InlineData("#,##0 \"oz\"", 1200, "1,200 oz")]
    [InlineData("0.0 \"oz\"", -0.004, "0.0 oz")]
    [InlineData("\"SKU-\"0000", 42, "SKU-0042")]
    [InlineData("000-000-0000", 5551234567, "555-123-4567")]
    [InlineData("0%", 0.25, "25%")]
    [InlineData("0.0 \"ft\"", 2, "2.0 ft")]
    [InlineData("0.00;-0.00;\"free\"", 0, "free")]
    [InlineData(";;;", 5.99, "")]
    // A number of 12 digits or more, which Excel for the web shows in powers of ten.
    [InlineData("0.00E+00", 36000291452, "36000291452")]
    [InlineData("0.00E+00", 0, "0")]
    public void ANumberReadsAsItIsShown(string format, double stored, string read)
    {
        ExcelText text = ExcelNumberFormat.Of(format).Read(stored, from1904: false);

        Assert.Null(text.Problem);
        Assert.Equal(read, text.Text);
    }

    [Theory]
    [InlineData("mm/dd/yyyy", 46381, "2026-12-25")]
    [InlineData("d-mmm-yy", 46381.4375, "2026-12-25")]
    [InlineData("m/d/yy h:mm", 46381.4375, "2026-12-25 10:30")]
    [InlineData("[$-F800]dddd\\,\\ mmmm\\ dd\\,\\ yyyy", 46381, "2026-12-25")]
    [InlineData("mmm yyyy", 46381, "2026-12-25")]
    [InlineData("h:mm AM/PM", 0.4375, "10:30")]
    [InlineData("h:mm:ss", 0.43751157407407409, "10:30:01")]
    [InlineData("yyyy-mm-dd;@", 46381, "2026-12-25")]
    public void ADateReadsTheSameWhateverItsFormat(string format, double stored, string read)
    {
        Assert.Equal(read, ExcelNumberFormat.Of(format).Read(stored, from1904: false).Text);
    }

    [Fact]
    public void AWorkbookThatCountsFrom1904ReadsTheSameDates()
    {
        ExcelNumberFormat format = ExcelNumberFormat.BuiltIn(14)!;

        Assert.Equal("2026-12-25", format.Read(46381, from1904: false).Text);
        Assert.Equal("2026-12-25", format.Read(46381 - 1462, from1904: true).Text);
    }

    [Theory]
    [InlineData("General", 1234567890123456, "more than 15 digits")]
    [InlineData("0", 1E+21, "more than 15 digits")]
    // 12E4 typed as a code: Excel keeps 120000, and shows 1.20E+05.
    [InlineData("0.00E+00", 120000, "a code such as 12E4")]
    [InlineData("# ?/?", 8.5, "a format Gumption does not read, # ?/?")]
    [InlineData("0.0,", 12345, "a format Gumption does not read")]
    [InlineData("[<=9999999]###-####;(###) ###-####", 5551234567, "a format Gumption does not read")]
    [InlineData("[h]:mm", 1.5, "a format Gumption does not read")]
    // A price typed in a column of dates.
    [InlineData("mm/dd/yyyy", 5.99, "a number in a date's format that is no date")]
    [InlineData("mm/dd/yyyy", -5, "a number in a date's format that is no date")]
    public void ANumberThatCannotBeToldIsNotGuessed(string format, double stored, string why)
    {
        ExcelText text = ExcelNumberFormat.Of(format).Read(stored, from1904: false);

        Assert.Equal(TextEncodings.Unreadable.ToString(), text.Text);
        Assert.Contains(why, text.Problem, StringComparison.Ordinal);
    }

    /// <summary>The formats a workbook names by number alone, as every cell formatted from Excel's toolbar has.</summary>
    [Theory]
    [InlineData(0, "1234.5")]
    [InlineData(1, "1235")]
    [InlineData(2, "1234.50")]
    [InlineData(4, "1234.50")]
    [InlineData(7, "1234.50")]
    [InlineData(10, "123450.00%")]
    [InlineData(14, "1903-05-18")]
    [InlineData(44, "1234.50")]
    [InlineData(49, "1234.5")]
    public void ABuiltInFormatIsKnownByItsNumber(int id, string read)
    {
        Assert.Equal(read, ExcelNumberFormat.BuiltIn(id)!.Read(1234.5, from1904: false).Text);
    }

    /// <summary>Whatever a workbook has for a format, a cell reads as something or says why not: it never stops the list.</summary>
    [Fact]
    public void NoFormatStopsTheRead()
    {
        string[] pieces = ["0", "#", "?", ".", ",", ";", "%", "\"", "\\", "_", "*", "[", "]", "[$", "-409]", "[h]", "[Red]", "[<5]", "E+", "e-", "/", "@", "y", "m", "d", "h", "s", "AM/PM", "General", "g", " ", "(", ")", "-", "$", "oz", "\"kr\""];
        double[] numbers = [0, 1, -1, 0.5, -0.004, 5.99, 1234.565, 46381.4375, 999999999999999, 1E+300, double.NaN];
        var random = new Random(32);
        for (int i = 0; i < 20_000; i++)
        {
            string code = string.Concat(Enumerable.Range(0, random.Next(0, 9)).Select(_ => pieces[random.Next(pieces.Length)]));
            ExcelNumberFormat format = ExcelNumberFormat.Of(code);
            foreach (double number in numbers)
            {
                ExcelText text = format.Read(number, from1904: i % 2 == 0);
                Assert.True((text.Problem is null) != text.Text.Contains(TextEncodings.Unreadable), string.Create(CultureInfo.InvariantCulture, $"{code} {number}: {text}"));
            }
        }
    }
}
