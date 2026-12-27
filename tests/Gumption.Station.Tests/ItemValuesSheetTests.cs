using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The item values' workbook and its sheet, chosen on Stations' Rules (D50).</summary>
public sealed class ItemValuesSheetTests
{
    [Fact]
    public async Task AWorkbooksSheetIsAskedWhenThereAreSeveralAndForgottenWithTheFile()
    {
        using var temp = new TempFolder();
        string folder = Sites.CopyStarter(temp.File("site"));
        string site = Path.Combine(folder, "gumption.jsonc");
        string code = File.ReadLines(Path.Combine(folder, "sample", "products.csv")).Skip(1).First().Split(',')[0];
        XCell[][] values = [["itemNumber", "name"], [code, "Given"]];
        new TestWorkbook().Sheet("Notes", ["Ask Sam"]).Sheet("Values", values).Save(Path.Combine(folder, "two.xlsx"));
        new TestWorkbook().Sheet("Only", values).Save(Path.Combine(folder, "one.xlsx"));
        DesignerViewModel design = TestStation.Own(temp.File("station"), site).Design();
        design.Start(null);
        design.ProductsPath = "sample/products.csv";
        Assert.False(design.ItemValuesIsWorkbook);

        design.ItemValuesPath = "two.xlsx";
        Assert.True(design.ItemValuesIsWorkbook);
        Assert.Equal(["Notes", "Values"], design.ItemValuesSheets);
        Assert.Null(design.ItemValuesSheet);
        Assert.Equal("Choose the sheet with the item values. Until then every product is held.", design.ItemValuesNote);

        design.ItemValuesSheet = "Values";
        Assert.Equal("It gives values for 1 item.", design.ItemValuesNote);
        Assert.Contains(design.Products, p => p.Name == "Given");
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.Equal("Values", ConfigLoader.Load(site).Config!.Stations[0].Products.ItemValuesSheet);

        design.ItemValuesPath = "one.xlsx";
        Assert.Null(design.SelectedStation!.Products.ItemValuesSheet);
        Assert.Equal("Only", design.ItemValuesSheet);
        Assert.Equal("It gives values for 1 item.", design.ItemValuesNote);
    }
}
