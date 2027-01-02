using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;

namespace Gumption.Rendering;

/// <summary>What GS1's standard asks of a GS1-128 or a GS1 DataMatrix beyond its data (D35).</summary>
/// <remarks>
/// GS1 General Specifications 26.0: table 5-47 for a case scanned on its way to a store, table
/// 5-46 for a 2-D code at a register, 4.14 for the text beside a barcode, and the pairs of
/// fields in GS1's list. Advice to whoever makes the design, as <see cref="RegisterBarcode"/>
/// is: a smaller one may scan, and a field said to be missing may be printed on the case already.
/// </remarks>
public static class CaseBarcode
{
    // Inches.
    private const double LeastBar = 0.0195;
    private const double MostBar = 0.0400;
    private const double LeastHeight = 1.250;
    private const double LeastSquare = 0.0150;

    /// <summary>As <see cref="RegisterBarcode"/>'s: whole dots may leave a height this much short.</summary>
    private const double Slack = 0.02;

    /// <summary>What is worth changing in <paramref name="zone"/> as it prints at <paramref name="dpi"/>, or null.</summary>
    public static string? Advice(TemplateSpec template, ZoneSpec zone, int dpi)
    {
        if (!Gs1Barcode.Is(zone) || Gs1Barcode.Problem(zone.Text) is not null)
        {
            return null; // Its data is refused, and that comes first.
        }

        string[] why = [.. Size(zone, dpi), .. Text(template, zone), .. Pairs(template, zone)];
        return why.Length == 0 ? null : string.Join(' ', why);
    }

    private static IEnumerable<string> Size(ZoneSpec zone, int dpi)
    {
        if (zone.NarrowBar is null)
        {
            yield break;
        }

        int dots = Barcodes.Module(zone, dpi);
        double prints = (double)dots / dpi;
        if (zone.Symbology == BarcodeSymbology.Gs1DataMatrix)
        {
            if (dots < Math.Ceiling(LeastSquare * dpi))
            {
                yield return $"A scanner may not read this barcode. Its squares print {Inches(prints)} in, and GS1 asks for {Inches(LeastSquare)} in or more at a register " +
                    $"and 0.0292 in on a case in a warehouse: set the module to {Up(Math.Ceiling(LeastSquare * dpi) / dpi)}in or more.";
            }

            yield break;
        }

        var size = new List<string>();
        if (dots < Math.Ceiling(LeastBar * dpi))
        {
            size.Add($"Its narrow bars print {Inches(prints)} in wide, and GS1 asks for {Inches(LeastBar)} in or more on a case: " +
                $"set the narrow bar to {Up(Math.Ceiling(LeastBar * dpi) / dpi)}in or more.");
        }
        else if (dots > Math.Floor(MostBar * dpi))
        {
            yield return $"A scanner may not read this barcode. Its narrow bars print {Inches(prints)} in wide, and GS1 allows no more than {Inches(MostBar)} in.";
        }

        double tall = Barcodes.Room(zone).Tall.Inches;
        if (tall < LeastHeight * (1 - Slack))
        {
            size.Add($"The bars are {tall.ToString("0.##", CultureInfo.InvariantCulture)} in tall{(Barcodes.IsTurned(zone) ? ", which is the element's width, since it is turned" : string.Empty)}, and GS1 asks for {Inches(LeastHeight)} in on a case.");
        }

        if (size.Count > 0)
        {
            yield return $"A scanner on a conveyor may not read this barcode. {string.Join(' ', size)} A case too small for that may have bars down to 0.0098 in wide and 0.5 in tall.";
        }
    }

    private static IEnumerable<string> Text(TemplateSpec template, ZoneSpec zone)
    {
        string[] unprinted = [.. Gs1Barcode.Codes(zone).Where(code => !template.Zones.Any(z => z.Type == ZoneType.Text && Gs1Barcode.Prints(z.Text, code)))];
        if (unprinted.Length > 0)
        {
            yield return $"GS1 asks for what a barcode says in text beside it, to key when it will not scan: add a text element with {{{Gs1Barcode.Field}}}" +
                (unprinted.Length == Gs1Barcode.Codes(zone).Count ? "." : $", which has {string.Join(' ', unprinted.Select(code => $"({code})"))} too.");
        }
    }

    /// <summary>Fields GS1 says go together, or never do, over every barcode of the design: a lot may be in one and its item number in another.</summary>
    private static IEnumerable<string> Pairs(TemplateSpec template, ZoneSpec zone)
    {
        string[] label = [.. template.Zones.Where(Gs1Barcode.Is).SelectMany(Gs1Barcode.Codes).Distinct()];
        foreach (Gs1Identifier identifier in Gs1Barcode.Codes(zone).Select(Gs1Identifier.Find).OfType<Gs1Identifier>())
        {
            foreach (string rule in identifier.Requires.Where(rule => !Gs1Identifier.Matches(rule, label)))
            {
                yield return $"{identifier} means nothing to a scanner without {Said(rule)}: add it here, unless another barcode on the package has it.";
            }

            foreach (string code in label.Where(code => code != identifier.Code && identifier.Excludes.Any(rule => Gs1Identifier.Matches(rule, [code]))))
            {
                yield return $"GS1 does not allow {identifier} beside ({code}) on one item.";
            }
        }
    }

    /// <summary>A rule in words: <c>01+21,02</c> is "(01) with (21), or (02)".</summary>
    private static string Said(string rule) =>
        string.Join(", or ", rule.Split(',').Select(group => string.Join(" with ", group.Split('+').Select(code => $"({code})"))));

    private static string Inches(double inches) => inches.ToString("0.####", CultureInfo.InvariantCulture);

    /// <summary>Rounded up to a thousandth, so what is asked for is enough.</summary>
    private static string Up(double inches) => Inches(Math.Ceiling((inches * 1000) - 0.0001) / 1000);
}
