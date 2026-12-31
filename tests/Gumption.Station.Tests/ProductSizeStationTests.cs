using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Two sizes of one product, whose names are the same, at the station (D74).</summary>
public sealed class ProductSizeStationTests
{
    private static TestStation Start(TempFolder temp)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        File.WriteAllText(Path.Combine(temp.File("site"), "sample", "products.csv"), """
            itemNumber,name,price,uom,fixedWeight,count,ingredients,allergens
            14,Trail Mix,6.49,FW,10,,Peanuts.,Contains: Peanuts.
            200001,Smoked Almonds,14.99,FW,14,,Almonds.,Contains: Tree Nuts (Almonds).
            200002,Smoked Almonds,7.99,FW,7,,Almonds.,Contains: Tree Nuts (Almonds).
            200003,Almond Bars,5.99,FW,3,6,Almonds.,Contains: Tree Nuts (Almonds).
            200004,Gift Box,24.99,EA,,,,
            """);
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return station;
    }

    [Theory]
    [InlineData("almonds", "200001,200002")]
    [InlineData("almonds 14", "200001")]
    [InlineData("almonds 7", "200002")]
    [InlineData("ALMONDS 14OZ", "200001")]
    [InlineData("14 oz almond", "200001")]
    [InlineData("smoked 7 oz", "200002")]
    [InlineData("14 ounces", "200001")]
    [InlineData("bars 6ct", "200003")]
    [InlineData("6 count", "200003")]
    [InlineData("14", "14")] // An item number, and not everything of 14 oz.
    [InlineData("2000", "200001,200002,200003,200004")]
    [InlineData("almonds 15", "")]
    [InlineData("box 14", "")]
    [InlineData("", "14,200001,200002,200003,200004")]
    public void ASearchFindsASizeWithItsProduct(string search, string found)
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp).View;
        view.SearchText = search;
        Assert.Equal(found, string.Join(',', view.VisibleProducts.Select(r => r.Code)));
    }

    [Fact]
    public async Task EveryPlaceThatNamesAProductSaysWhichSize()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp).View;
        ProductRow large = view.VisibleProducts[1], small = view.VisibleProducts[2];
        Assert.Equal((large.Name, "14 oz", "7 oz"), (small.Name, large.Size, small.Size));
        Assert.Equal("200001 Smoked Almonds, 14 oz", large.ToString()); // What a screen reader says of the row.
        Assert.Empty(view.VisibleProducts[4].Size);

        view.Tick(small);
        Assert.Equal("Ticked Smoked Almonds, 7 oz. Enter how many", view.StatusMessage);
        view.Quantity = "3";
        view.Tick(large);
        Assert.Equal(["3 x Smoked Almonds, 7 oz", "1 x Smoked Almonds, 14 oz"], view.Run.Select(l => l.What));
        view.SaveRun("Morning");
        Assert.Equal("Morning. 2 products, 4 labels: 3 x Smoked Almonds, 7 oz; 1 x Smoked Almonds, 14 oz", Assert.Single(view.SavedRuns()).ToString());

        await view.PrintRunAsync(view.RunRoll);
        IReadOnlyList<PrintedRow> printed = await view.PrintedLabelsAsync();
        Assert.Equal(["1 x Smoked Almonds, 14 oz", "3 x Smoked Almonds, 7 oz"], printed.Select(p => p.What));
        Assert.True(view.PrintAgain(printed[1]));
        Assert.Same(small, view.SelectedProduct);
        Assert.StartsWith("Smoked Almonds, 7 oz, as printed ", view.StatusMessage, StringComparison.Ordinal);

        view.Tick(large);
        view.Untick(large);
        Assert.Equal("Unticked Smoked Almonds, 14 oz", view.StatusMessage);
    }

    /// <summary>The row has the size on a wide list and on a narrow one, and the box to tick it says which it ticks.</summary>
    [Fact]
    public void TheListShowsTheSize()
    {
        string screen = File.ReadAllText(Path.Combine(Repo.Root, "src", "Gumption.Station", "MainWindow.xaml"));
        string row = screen[screen.IndexOf("<DataTemplate DataType=\"{x:Type vm:ProductRow}\">", StringComparison.Ordinal)..];
        row = row[..row.IndexOf("</DataTemplate>", StringComparison.Ordinal)];
        string under = row[row.IndexOf("x:Name=\"Under\"", StringComparison.Ordinal)..];
        string named = row[row.IndexOf("x:Name=\"Named\"", StringComparison.Ordinal)..];
        named = named[..named.IndexOf("</DockPanel>", StringComparison.Ordinal)];
        Assert.Contains("Text=\"{Binding Name}\"", named, StringComparison.Ordinal); // Side by side, at any width of list.
        Assert.Contains("x:Name=\"Size\" DockPanel.Dock=\"Right\" Text=\"{Binding Size}\"", named, StringComparison.Ordinal);
        Assert.Contains("Text=\"{Binding Size}\"", under[..under.IndexOf("</WrapPanel>", StringComparison.Ordinal)], StringComparison.Ordinal);
        Assert.Contains("{Binding NameAndSize, StringFormat='Tick {0}'}", row, StringComparison.Ordinal);

        // And no more of a row than shows is laid out: its end, cut off, would take the price with it.
        Assert.Contains("<Setter Property=\"Width\" Value=\"{Binding ActualWidth, RelativeSource={RelativeSource AncestorType=ScrollContentPresenter}}\" />", screen, StringComparison.Ordinal);
    }
}
