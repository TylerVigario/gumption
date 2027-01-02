using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The Design screen turns text and barcodes, each with its box (D89).</summary>
public sealed class TurnedElementTests
{
    private static DesignerViewModel Open(TempFolder temp)
    {
        string site = Sites.CopyStarter(temp.File("site"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc")).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        return design;
    }

    private static string Place(ZoneViewModel z) => $"{z.XText} {z.YText} {z.WidthText} {z.HeightText}";

    private static ZoneViewModel Put(DesignerViewModel design, string type, string x, string y, string width, string height)
    {
        design.AddElementCommand.Execute(type);
        ZoneViewModel zone = design.SelectedZone!;
        (zone.XText, zone.YText, zone.WidthText, zone.HeightText) = (x, y, width, height);
        return zone;
    }

    /// <summary>About its own middle, in the units it was written in, and exactly back again.</summary>
    [Theory]
    [InlineData("Barcode")]
    [InlineData("Text")]
    public void ItTurnsWithItsBox(string type)
    {
        using var temp = new TempFolder();
        ZoneViewModel zone = Put(Open(temp), type, "1in", "96diu", "1.6in", "0.4in");
        var told = new List<string?>();
        zone.PropertyChanged += (_, e) => told.Add(e.PropertyName);

        zone.Rotate = 90;
        Assert.Equal("1.6in 38.4diu 0.4in 1.6in", Place(zone));
        Assert.Equal([153.6, 38.4, 38.4, 153.6], new[] { zone.X, zone.Y, zone.W, zone.H }.Select(at => Math.Round(at, 6)));
        foreach (string p in new[]
        {
            nameof(zone.Rotate), nameof(zone.TurnNote), nameof(zone.X), nameof(zone.Y), nameof(zone.W), nameof(zone.H),
            nameof(zone.XText), nameof(zone.YText), nameof(zone.WidthText), nameof(zone.HeightText),
        })
        {
            Assert.Contains(p, told);
        }

        zone.Rotate = 270; // Over, in the same box.
        Assert.Equal("1.6in 38.4diu 0.4in 1.6in", Place(zone));

        zone.Rotate = 0;
        Assert.Equal("1in 96diu 1.6in 0.4in", Place(zone));
    }

    /// <summary>One by the edge is moved in, and not left sticking out where no station would load it.</summary>
    [Theory]
    [InlineData("0.1in", "5.5in", "1.6in", "0.4in", "0.7in 4.4in 0.4in 1.6in")] // the bottom, of a label 4 x 6 in
    [InlineData("0.1in", "0.1in", "1.6in", "0.4in", "0.7in 0in 0.4in 1.6in")] // the top
    [InlineData("0.1in", "2in", "0.4in", "1.6in", "0in 2.6in 1.6in 0.4in")] // the left
    [InlineData("3.5in", "2in", "0.4in", "1.6in", "2.4in 2.6in 1.6in 0.4in")] // the right
    [InlineData("1in", "0.5in", "0.4in", "5in", "0in 2.8in 5in 0.4in")] // longer than the label is wide, which is then said
    public void ItStaysOnTheLabel(string x, string y, string width, string height, string turned)
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        ZoneViewModel zone = Put(design, "Barcode", x, y, width, height);
        zone.Rotate = 90;
        Assert.Equal(turned, Place(zone));
    }

    /// <summary>On a design whose stock is gone there is no label to keep it on, only one made up to stand in.</summary>
    [Fact]
    public void WithNoStockItTurnsWhereItIs()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        ZoneViewModel zone = Put(design, "Barcode", "2in", "2in", "1.6in", "0.4in");
        design.TemplateStockId = "gone";
        Assert.True(design.SelectedTemplate!.Stock.IsMissing);
        zone = design.Zones.Single(z => z.Id == zone.Id);
        zone.Rotate = 90;
        Assert.Equal("2.6in 1.4in 0.4in 1.6in", Place(zone));
    }

    /// <summary>A barcode turned where it fitted upright still prints, and Undo puts back the turn and the box in one step.</summary>
    [Fact]
    public void OneThatPrintsStillPrintsTurned()
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Open(temp);
        TemplateSpec t = design.SelectedTemplate!;
        ZoneSpec spec = Put(design, "Barcode", "1in", "1in", "1.6in", "0.4in").Zone;
        string id = spec.Id;
        string before = DesignStore.Serialize(t);
        Assert.Null(Look().Problem);

        Look().Rotate = 90;
        Assert.Null(Look().Problem);
        Assert.Equal($"Undo: turn \"{id}\" in {t.Name} (Ctrl+Z)", design.UndoHint);

        // Each choice is a step of its own, however soon after the last.
        string once = DesignStore.Serialize(t);
        Look().Rotate = 270;
        Assert.Null(Look().Problem);
        design.UndoCommand.Execute(null);
        Assert.Equal(once, DesignStore.Serialize(t));
        design.UndoCommand.Execute(null);
        Assert.Equal(before, DesignStore.Serialize(t));

        ZoneViewModel Look()
        {
            design.SelectedTemplate = design.Templates.First(o => o != t);
            design.SelectedTemplate = t;
            return design.Zones.Single(z => z.Id == id);
        }
    }

    /// <summary>When to turn one, and what comes of it; nothing of a 2-D code, which reads the same any way up, or of text.</summary>
    [Fact]
    public void ABarcodeSaysWhenToTurnIt()
    {
        using var temp = new TempFolder();
        ZoneViewModel zone = Put(Open(temp), "Barcode", "1in", "1in", "1.6in", "0.4in");
        Assert.StartsWith("Turn it for a narrow jar or tube", zone.TurnNote, StringComparison.Ordinal);
        zone.Rotate = 90;
        Assert.StartsWith("A label printer prints bars less sharply this way", zone.TurnNote, StringComparison.Ordinal);

        var told = new List<string?>();
        zone.PropertyChanged += (_, e) => told.Add(e.PropertyName);
        foreach (BarcodeSymbology square in new[] { BarcodeSymbology.QrCode, BarcodeSymbology.DataMatrix, BarcodeSymbology.Gs1DataMatrix })
        {
            zone.Symbology = square;
            Assert.Empty(zone.TurnNote);
        }

        Assert.Contains(nameof(zone.TurnNote), told);
        zone.Symbology = BarcodeSymbology.Gs1Code128; // For a case, which GS1 has a rule of its own for.
        Assert.StartsWith("GS1 wants the bars on a case to stand upright", zone.TurnNote, StringComparison.Ordinal);
        zone.Rotate = 0;
        Assert.Empty(zone.TurnNote);
        zone.Symbology = BarcodeSymbology.UpcA;
        Assert.NotEmpty(zone.TurnNote);
        told.Clear();
        zone.Type = ZoneType.Text;
        Assert.Empty(zone.TurnNote);
        Assert.Contains(nameof(zone.TurnNote), told);
    }

    /// <summary>A picture, a box or a panel has nowhere to turn it back, so it is not left turned by what it was before.</summary>
    [Theory]
    [InlineData(ZoneType.Barcode, 90)]
    [InlineData(ZoneType.Image, 0)]
    [InlineData(ZoneType.Box, 0)]
    [InlineData(ZoneType.NutritionFacts, 0)]
    public void OnlyWhatTurnsStaysTurned(ZoneType to, int degrees)
    {
        using var temp = new TempFolder();
        ZoneViewModel zone = Put(Open(temp), "Text", "1in", "1in", "1.6in", "0.4in");
        zone.Rotate = 90;
        zone.Type = to;
        Assert.Equal(degrees, zone.Zone.Rotate);
    }
}
