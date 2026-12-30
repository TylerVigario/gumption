using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;
using static Gumption.Station.Tests.Waiting;

namespace Gumption.Station.Tests;

/// <summary>
/// The Design screen on a design that no station would load as it is: which element, and what
/// it needs, with the rest of the label still shown (D68).
/// </summary>
public sealed class UnfinishedElementTests
{
    private static async Task<DesignerViewModel> Start(TempFolder temp)
    {
        DesignerViewModel design = TestStation.Starter(temp.File("station"), temp.File("site")).Design();
        design.Start(null);
        design.SelectedTemplate = design.Templates.Single(t => t.Id == "product-4x6");
        await Until(() => design.RenderOk);
        return design;
    }

    private static ZoneViewModel Zone(DesignerViewModel design, string id) => design.Zones.Single(z => z.Zone.Id == id);

    private static void Change(DesignerViewModel design, string what)
    {
        ZoneViewModel name = Zone(design, "name");
        switch (what)
        {
            case "font": name.Zone.Face = null; break;
            case "regulated font": Zone(design, "ingredients").Zone.Face = null; break;
            case "size": name.MinSizeText = string.Empty; break; // As a field on the screen is cleared.
            case "picture": name.Zone.Type = ZoneType.Image; break;
            case "bar": Zone(design, "barcode").NarrowBarText = string.Empty; break;
            case "data": Zone(design, "barcode").Zone.Text = null; break;
            case "words": name.Zone.Text = null; break;
            case "turn": name.Zone.Rotate = 45; break;
            case "width": name.WidthText = "0in"; break;
            case "off the label": name.XText = "3in"; break;
            default: throw new ArgumentOutOfRangeException(nameof(what), what, null);
        }

        design.SelectedProduct = design.Products[1]; // As any change does, this draws the preview again.
    }

    /// <summary>The first five once lost the whole preview, as to "Value cannot be null", and the rest were said to print.</summary>
    [Theory]
    [InlineData("font", "name", "no font: choose the one it prints in")]
    [InlineData("regulated font", "ingredients", "no font: choose the one it prints in")]
    [InlineData("size", "name", "no type size: give a fixed size, or the smallest it may be fitted at")]
    [InlineData("picture", "name", "no picture: choose the image file")]
    [InlineData("bar", "barcode", "no narrow bar width: give one, such as 0.01in")]
    [InlineData("data", "barcode", "a barcode zone needs the data to encode, e.g. \"{upc}\"")]
    [InlineData("words", "name", "a text zone needs text")]
    [InlineData("turn", "name", "45 is not supported; use 0, 90 or 270")]
    [InlineData("width", "name", "width and height must both be positive")]
    [InlineData("off the label", "name", "zone extends past the 4in x 6in stock")]
    public void TheElementIsNamedAndTheRestIsShown(string what, string element, string problem) => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = await Start(temp);
        Change(design, what);
        await Until(() => !design.RenderOk);

        Assert.Equal("Will not print for Trail Mix: 1 element refused -- see the element list", design.RenderSummary);
        ZoneViewModel wrong = Assert.Single(design.Zones, z => z.Problem is not null);
        Assert.Equal((element, problem), (wrong.Zone.Id, wrong.Problem));
        Assert.NotNull(design.Preview);

        await design.TestPrintCommand.ExecuteAsync(null);
        Assert.StartsWith("Not printed", design.Status, StringComparison.Ordinal);
        Assert.EndsWith($": {element}: {problem}", design.Status, StringComparison.Ordinal);
    });

    [Fact]
    public void PutRightItPrintsAgain() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = await Start(temp);
        string was = Zone(design, "name").MinSizeText;
        Change(design, "size");
        await Until(() => !design.RenderOk);

        Zone(design, "name").MinSizeText = was;
        await Until(() => design.RenderOk);

        Assert.Null(Zone(design, "name").Problem);
        Assert.StartsWith("Prints for Trail Mix", design.RenderSummary, StringComparison.Ordinal);
    });

    /// <summary>What is wrong with the design itself, and with no element of it, is said over the label, which points to Checks: its words can be long.</summary>
    [Fact]
    public void AnErrorOfTheDesignItselfIsSaid() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = await Start(temp);
        design.SelectedTemplate!.WeightFormats["ZZ"] = "{netQuantity:nonsense}";
        design.SelectedProduct = design.Products[1];
        await Until(() => !design.RenderOk);

        Assert.Equal("Will not print: 1 error in the design itself -- see Checks", design.RenderSummary);
        Assert.Contains(design.Issues, i => i.Contains("nonsense", StringComparison.Ordinal));
        Assert.All(design.Zones, z => Assert.Null(z.Problem));
    });
}
