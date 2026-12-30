using Gumption.Configuration;
using Gumption.Data;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>A shop's own list chosen as the item values on Stations, and which of its columns gives what (D70).</summary>
public sealed class ItemValuesColumnsStationTests
{
    private static StationColumn Row(DesignerViewModel design, string field) => design.ItemValuesColumns.Single(c => c.Field == field);

    [Fact]
    public async Task AListOfItsOwnAsksWhichColumnGivesWhat()
    {
        using var temp = new TempFolder();
        string folder = Sites.CopyStarter(temp.File("site"));
        string site = Path.Combine(folder, "gumption.jsonc");
        string[] codes = [.. File.ReadLines(Path.Combine(folder, "sample", "products.csv")).Skip(1).Select(l => l.Split(',')[0])];
        File.WriteAllLines(Path.Combine(folder, "ours.csv"), ["code,label name,price", $"{codes[0]},Given,1.11"]);
        File.WriteAllLines(Path.Combine(folder, "ours-newer.csv"), ["price,label name,code", $"1.11,Newer,{codes[0]}"]);
        File.WriteAllLines(Path.Combine(folder, "fixes.csv"), ["itemNumber,name", $"{codes[0]},Fixed"]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), site).Design();
        design.Start(null);
        design.ProductsPath = "sample/products.csv";
        string price = design.Products.Single(p => p.Code == codes[0]).Get("price");
        Assert.False(design.HasItemValues);

        // It has no itemNumber, so which column holds it is asked, and nothing is guessed.
        design.ItemValuesPath = "ours.csv";
        Assert.Equal((DesignerViewModel.ChosenColumns, true), (design.ItemValuesReading, design.HasItemValues));
        Assert.Equal(["code", "label name", "price"], design.ItemValuesHeader);
        Assert.Equal("itemNumber", design.ItemValuesColumns[0].Field);
        Assert.All(design.ItemValuesColumns, c => Assert.Empty(c.Column));
        Assert.Equal(("Choose the column with the item number, under Which column gives what. Until then every product is held.", NoticeKind.Waiting), (design.ItemValuesNote, design.ItemValuesKind));

        StationColumn[] rows = [.. design.ItemValuesColumns];
        Row(design, "itemNumber").Column = "code";
        Row(design, "name").Column = "label name";
        Assert.Equal(rows, design.ItemValuesColumns); // The rows a person is choosing in stay.
        Assert.Equal($"It gives values for 1 item. {codes.Length - 1} products the station reads are not in it: {string.Join(", ", codes.Skip(1).Take(5))}{(codes.Length > 6 ? " and more" : string.Empty)}.", design.ItemValuesNote);
        Assert.Equal(NoticeKind.Caution, design.ItemValuesKind);
        Product given = design.Products.Single(p => p.Code == codes[0]);
        Assert.Equal(("Given", price), (given.Name, given.Get("price")));

        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.Equal(
            [("itemNumber", "code"), ("name", "label name")],
            ConfigLoader.Load(site).Config!.Stations[0].Products.ItemValuesColumns.OrderBy(c => c.Key).Select(c => (c.Key, c.Value)));

        // What is missing is said of the list as it is read now.
        string whole = design.ItemValuesNote;
        File.WriteAllLines(Path.Combine(folder, "sample", "few.csv"), ["itemNumber,name,price", $"{codes[0]},One,2.00", "7,Two,3.00"]);
        design.ProductsPath = "sample/few.csv";
        Assert.Equal("It gives values for 1 item. 1 product the station reads is not in it: 7.", design.ItemValuesNote);
        design.ProductsPath = "sample/products.csv";
        Assert.Equal(whole, design.ItemValuesNote);

        // A newer export of the same list keeps what was chosen.
        design.ItemValuesPath = "ours-newer.csv";
        Assert.Equal(("code", "label name"), (Row(design, "itemNumber").Column, Row(design, "name").Column));
        Assert.Contains(design.Products, p => p.Name == "Newer");

        // A file made for the purpose is read whole, as before.
        design.ItemValuesPath = "fixes.csv";
        Assert.Equal((DesignerViewModel.EveryColumn, false), (design.ItemValuesReading, design.ChoosesItemValuesColumns));
        Assert.Empty(design.ItemValuesColumns);
        Assert.Equal(("It gives values for 1 item.", NoticeKind.None), (design.ItemValuesNote, design.ItemValuesKind));
        Assert.Contains(design.Products, p => p.Name == "Fixed");
    }

    /// <summary>The column is offered by the numbers in it, with how many it has, and is read only once a person presses it (D71).</summary>
    [Fact]
    public void TheColumnWithTheStationsNumbersIsOffered()
    {
        using var temp = new TempFolder();
        string folder = Sites.CopyStarter(temp.File("site"));
        string[] codes = [.. File.ReadLines(Path.Combine(folder, "sample", "products.csv")).Skip(1).Select(l => l.Split(',')[0])];
        File.WriteAllLines(Path.Combine(folder, "ours.csv"), ["maker_no,shop_no,label name", .. codes.Skip(1).Select((c, i) => $"{900 + i},{c},Given {i}")]);
        File.WriteAllLines(Path.Combine(folder, "theirs.csv"), ["maker_no,label name", "901,Given", "902,Given"]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(folder, "gumption.jsonc")).Design();
        design.Start(null);

        // With no list read there is nothing to go by, and it says how there would be.
        design.ProductsPath = string.Empty;
        design.ItemValuesPath = "ours.csv";
        Assert.Empty(design.ItemNumberColumns);
        Assert.Equal("Once the station's product list is read, the column that holds its item numbers is suggested here.", design.ItemNumberFound);

        design.ProductsPath = "sample/products.csv";
        ItemNumberColumn offered = Assert.Single(design.ItemNumberColumns);
        Assert.Equal(new ItemNumberColumn("shop_no", codes.Length - 1, codes.Length), offered);
        Assert.Equal($"Found by the numbers in the file: \"shop_no\" has {codes.Length - 1} of the station's {codes.Length} item numbers.", design.ItemNumberFound);
        Assert.Empty(Row(design, "itemNumber").Column);
        Assert.Equal(NoticeKind.Waiting, design.ItemValuesKind);

        design.UseItemNumberColumnCommand.Execute(offered);
        Assert.Equal("shop_no", Row(design, "itemNumber").Column);
        Assert.Equal("shop_no", design.SelectedStation!.Products.ItemValuesColumns["itemNumber"]);
        Assert.Empty(design.ItemNumberColumns);
        Assert.Empty(design.ItemNumberFound);

        // The maker's number chosen instead: none of the station's is in it, so the other is offered again.
        Row(design, "itemNumber").Column = "maker_no";
        Assert.Equal([offered], design.ItemNumberColumns);
        Row(design, "itemNumber").Column = "maker_no|shop_no";
        Assert.Empty(design.ItemNumberColumns);

        // A file with none of them says so, and offers nothing.
        Row(design, "itemNumber").Column = string.Empty;
        design.ItemValuesPath = "theirs.csv";
        Assert.Empty(design.ItemNumberColumns);
        Assert.Equal("No column of the file looks like the station's item numbers.", design.ItemNumberFound);

        design.ItemValuesReading = DesignerViewModel.EveryColumn;
        Assert.Empty(design.ItemNumberFound);
    }

    [Fact]
    public void AFileWithAnItemNumberCanHaveItsColumnsChosenToo() => OneThread.Run(() =>
    {
        using var temp = new TempFolder();
        string folder = Sites.CopyStarter(temp.File("site"));
        string code = File.ReadLines(Path.Combine(folder, "sample", "products.csv")).Skip(1).First().Split(',')[0];
        File.WriteAllLines(Path.Combine(folder, "values.csv"), ["itemNumber,name,price", $"{code},Given,1.11"]);
        DesignerViewModel design = TestStation.Own(temp.File("station"), Path.Combine(folder, "gumption.jsonc")).Design();
        design.Start(null);
        design.ProductsPath = "sample/products.csv";
        design.ItemValuesPath = "values.csv";
        Assert.Equal("1.11", design.Products.Single(p => p.Code == code).Get("price"));

        design.ItemValuesReading = DesignerViewModel.ChosenColumns;
        Assert.Equal("itemNumber", Row(design, "itemNumber").Column);
        Row(design, "name").Column = "name";
        Product product = design.Products.Single(p => p.Code == code);
        Assert.Equal("Given", product.Name);
        Assert.NotEqual("1.11", product.Get("price"));

        Row(design, "name").Column = " ";
        Assert.NotEqual("Given", design.Products.Single(p => p.Code == code).Name);

        design.ItemValuesReading = DesignerViewModel.EveryColumn;
        Assert.Empty(design.SelectedStation!.Products.ItemValuesColumns);
        Assert.Equal("1.11", design.Products.Single(p => p.Code == code).Get("price"));
        return Task.CompletedTask;
    });
}
