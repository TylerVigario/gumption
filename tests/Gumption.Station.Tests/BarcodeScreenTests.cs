using Gumption.Configuration;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The Design screen says how wide a barcode's bars print, and what a register would not take (D34).</summary>
public sealed class BarcodeScreenTests
{
    [Fact]
    public void ABarcodeSaysWhatItPrintsAndWhatARegisterNeeds()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        TestStation station = TestStation.Own(
            temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png, Dpi = 203 } });
        DesignerViewModel design = station.Design();
        design.Start(null);
        TemplateSpec t = design.Templates.Single(t => t.Id == "product-4x6");
        design.SelectedTemplate = t;
        TemplateSpec other = design.Templates.First(o => o != t);

        design.AddElementCommand.Execute("Barcode");
        ZoneViewModel code = design.SelectedZone!;
        Assert.Equal(RegisterBarcode.StartingBar, code.Zone.NarrowBar);
        Assert.True(Look().BarcodeAdvice is null, "GS1's table has no size for a Code 39");
        Assert.Equal("Narrow bars print 2 dots wide at 203 dpi: 0.0099 in.", Look().BarSize);

        // A new barcode is short for a register, which there is a size to say of once it is a UPC-A.
        code.Symbology = BarcodeSymbology.UpcA;
        code.Text = "03600029145";
        Assert.StartsWith("A register may not scan this barcode. The bars are 0.42 in tall. GS1 asks for 0.72 in", Look().BarcodeAdvice, StringComparison.Ordinal);
        Assert.Null(Look().Problem);
        string issue = Assert.Single(design.Issues, i => i.Contains("register", StringComparison.Ordinal));
        Assert.StartsWith($"Warning: templates[product-4x6].zones[{code.Id}]: A register may not scan", issue, StringComparison.Ordinal);

        Look().HeightText = "0.72in";
        Assert.Null(Look().BarcodeAdvice);
        Assert.DoesNotContain(design.Issues, i => i.Contains("register", StringComparison.Ordinal));

        Assert.All(design.Zones.Where(z => !z.IsBarcode), z => Assert.Null(z.BarSize));

        // One for a case has a line for each of its fields, and is held to what GS1 asks of those (D35).
        Assert.False(code.IsGs1);
        code.Symbology = BarcodeSymbology.Gs1Code128;
        Assert.True(code.IsGs1);
        Assert.Contains("starts with the number GS1 gives its kind", Look().Problem, StringComparison.Ordinal);
        Assert.Null(Look().BarcodeAdvice);
        Look().XText = "0.1in";
        Look().WidthText = "3.8in";
        Look().Text = "(01)09521234543213\r\n(10){ask:Lot code}";
        Assert.Null(Look().Problem);
        Assert.StartsWith("A scanner on a conveyor may not read this barcode.", Look().BarcodeAdvice, StringComparison.Ordinal);
        Assert.EndsWith("add a text element with {gs1Text}.", Look().BarcodeAdvice, StringComparison.Ordinal);
        Assert.Contains(design.Issues, i => i.StartsWith($"Warning: templates[product-4x6].zones[{code.Id}]: A scanner on a conveyor", StringComparison.Ordinal));

        // The preview refreshes a moment after an edit; choosing the design again does it now.
        ZoneViewModel Look()
        {
            design.SelectedTemplate = other;
            design.SelectedTemplate = t;
            return design.Zones.Single(z => ReferenceEquals(z.Zone, code.Zone));
        }
    }

    [Fact]
    public void EveryKindOfBarcodeIsOfferedByTheNamePeopleCallIt()
    {
        Assert.Equal(Enum.GetValues<BarcodeSymbology>(), DesignerViewModel.Symbologies.Select(s => s.Symbology));
        Assert.Equal(
            ["Code 39", "Code 128", "UPC-A", "EAN-13", "QR Code", "Data Matrix", "GS1-128", "GS1 DataMatrix"],
            DesignerViewModel.Symbologies.Select(s => s.ToString()));
    }
}
