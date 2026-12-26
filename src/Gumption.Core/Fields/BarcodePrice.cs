using System.Globalization;
using Gumption.Configuration;
using Gumption.Rendering;

namespace Gumption.Fields;

/// <summary>
/// A price in a barcode, for a register to charge (D31): <c>2{itemNumber:D5}{barcodePrice:check 4}</c>
/// is the item's code and what this package costs, in a UPC-A.
/// </summary>
/// <remarks>
/// The digits around the price are the design's, because registers differ in how they read
/// them. One set for another layout reads another price from the same bars, so what the
/// data comes to is held to its length, and nothing is assumed where a design does not say.
/// </remarks>
public static class BarcodePrice
{
    /// <summary>The price's digits, in cents: <c>4</c>, <c>5</c> or <c>6</c>, or <c>check 4</c> or <c>check 5</c> for its check digit first.</summary>
    public const string Field = "barcodePrice";

    /// <summary>Every digit of the label's UPC-A or EAN-13, its check digit too, to print under the bars.</summary>
    public const string DigitsField = "barcodeDigits";

    // GS1 General Specifications 26.0, tables 7-10 to 7-13: each digit's weighted product.
    private const string TwoMinus = "0246891357";
    private const string Three = "0369258147";
    private const string FivePlus = "0516273849";
    private const string FiveMinus = "0594837261";

    /// <summary>Why <paramref name="format"/> does not say how the price is written, or null when it does.</summary>
    public static string? FormatProblem(string? format) => Parse(format) is null
        ? $"{{{Field}{(format is null ? string.Empty : ":" + format)}}} does not say how many digits the register reads the price from: " +
          "4, 5 or 6, or check 4 or check 5 where it reads a price check digit before them, such as {barcodePrice:check 4}"
        : null;

    /// <summary>Whether <paramref name="text"/> holds the price's digits.</summary>
    public static bool In(string? text) =>
        FieldFormatter.Placeholders(text ?? string.Empty).Any(p => p.Name.Equals(Field, StringComparison.OrdinalIgnoreCase));

    /// <summary>What the package costs, in cents, in the digits <paramref name="format"/> says.</summary>
    internal static string Write(string? format, FieldContext context)
    {
        if (Parse(format) is not { } form)
        {
            throw new FieldFormatException(FormatProblem(format)!);
        }

        decimal price = WeighedPackage.Cost(context);
        string digits = (price * 100).ToString("0", CultureInfo.InvariantCulture).PadLeft(form.Digits, '0');
        if (digits.Length > form.Digits)
        {
            throw new FieldFormatException(string.Create(CultureInfo.InvariantCulture,
                $"${price:0.00} does not fit the {form.Digits} digits this barcode has for a price. Use a design with more, or with no price in its barcode"));
        }

        return form.Check ? CheckDigit(digits) + digits : digits;
    }

    /// <summary>
    /// Why a barcode holding a price cannot be drawn, or null. Twelve digits are a UPC-A with
    /// its check digit, which one time in ten a code a digit too long would pass for.
    /// </summary>
    public static string? Refusal(ZoneSpec zone, string data)
    {
        if (!In(zone.Text))
        {
            return null;
        }

        if (Takes(zone.Symbology) is not { } takes)
        {
            return $"a barcode with a price in it is a UPC-A or an EAN-13, and this is {BarcodeNames.Of(zone.Symbology)}";
        }

        if (data.Length != takes || !data.All(char.IsAsciiDigit))
        {
            return $"\"{data}\" is not the {takes} digits {BarcodeNames.Of(zone.Symbology)} takes before its check digit, which is added: " +
                "check this item's code, and the digits the design puts around it";
        }

        return data[0] == '2' || (zone.Symbology == BarcodeSymbology.Ean13 && data.StartsWith("02", StringComparison.Ordinal))
            ? null
            : $"\"{data}\" could be another company's product: a barcode with a price in it begins with 2{(zone.Symbology == BarcodeSymbology.Ean13 ? " or 02" : string.Empty)}";
    }

    /// <summary>
    /// The digits the label's first UPC-A or EAN-13 encodes; empty where it prints none, and
    /// under one that is refused, which says why itself.
    /// </summary>
    internal static string Digits(FieldContext context)
    {
        if (context.WritingBarcodeDigits)
        {
            throw new FieldFormatException($"a barcode cannot hold {{{DigitsField}}}: they are its own");
        }

        ZoneSpec[] zones = [.. context.Template.Zones.Where(z => z.Type == ZoneType.Barcode && Takes(z.Symbology) is not null)];
        if (zones.Length == 0)
        {
            throw new FieldFormatException($"{{{DigitsField}}} is the digits of a UPC-A or an EAN-13, and this design has neither");
        }

        try
        {
            FieldContext within = context with { AsLabelText = false, WritingBarcodeDigits = true };
            if (zones.FirstOrDefault(z => FieldFormatter.IsTruthy(z.When, within)) is not { } zone
                || (context.Answers is null && CounterQuestions.In(zone.Text).Any()))
            {
                return string.Empty;
            }

            string data = FieldFormatter.Expand(zone.Text ?? string.Empty, within);
            return data.Length == Takes(zone.Symbology) && data.All(char.IsAsciiDigit) ? data + Gs1CheckDigit(data) : data;
        }
        catch (FieldFormatException) when (context.AsLabelText)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The price check digit: GS1 General Specifications 26.0, 7.9.3 for four digits and
    /// 7.9.4 for five.
    /// </summary>
    internal static char CheckDigit(string price)
    {
        int Sum(params string[] weights) => weights.Select((w, i) => w[price[i] - '0'] - '0').Sum();
        return price.Length == 4
            ? (char)('0' + (Sum(TwoMinus, TwoMinus, Three, FiveMinus) * 3 % 10))
            : (char)('0' + FiveMinus.IndexOf((char)('0' + ((10 - (Sum(FivePlus, TwoMinus, FiveMinus, FivePlus, TwoMinus) % 10)) % 10)), StringComparison.Ordinal));
    }

    /// <summary>The last digit of a UPC-A, an EAN-13 or any of GS1's item numbers: 7.9.1, threes and ones from the right.</summary>
    internal static char Gs1CheckDigit(string data)
    {
        int sum = data.Reverse().Select((c, i) => (c - '0') * (i % 2 == 0 ? 3 : 1)).Sum();
        return (char)('0' + ((10 - (sum % 10)) % 10));
    }

    private static int? Takes(BarcodeSymbology symbology) => symbology switch
    {
        BarcodeSymbology.UpcA => 11,
        BarcodeSymbology.Ean13 => 12,
        _ => null,
    };

    private static (int Digits, bool Check)? Parse(string? format) =>
        string.Join(' ', (format ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant() switch
        {
            "4" => (4, false),
            "5" => (5, false),
            "6" => (6, false),
            "check 4" => (4, true),
            "check 5" => (5, true),
            _ => null,
        };
}
