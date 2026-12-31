using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What else a station's list shows of each product: chosen on Stations, and at the station (D75).</summary>
public sealed class AlsoShownStationTests
{
    private const string List = """
        itemNumber,name,price,uom,fixedWeight,ingredients,allergens,Dept,Color,Maker,Notes
        300001,Logo Shirt,20.00,EA,,,,Gifts,Red,Acme,"A long note of what the shop knows about the shirt, which nobody reads in a list."
        300002,Logo Shirt,20.00,EA,,,,Gifts,Blue,Acme,
        300003,Trail Mix,6.49,FW,10,Peanuts.,Contains: Peanuts.,Snacks,,Acme,
        """;

    private static TestStation Start(TempFolder temp)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        File.WriteAllText(Path.Combine(temp.File("site"), "sample", "products.csv"), List);
        return station;
    }

    private static ShownColumn Column(DesignerViewModel design, string field) => design.ShownColumns.Single(c => c.Field == field);

    [Fact]
    public void ColumnsAreChosenFromTheListsOwn()
    {
        using var temp = new TempFolder();
        TestStation station = Start(temp);
        DesignerViewModel design = station.Design();
        design.Start(null);
        PartEntry part = design.Part[nameof(StationPart.AlsoShown)];
        Assert.Equal(("What else the list shows", "Nothing else."), (part.Name, part.Summary));

        // Not what each row has already, nor a note, nor a statement.
        Assert.Equal(["uom, such as EA", "Dept, such as Gifts", "Color, such as Red", "Maker, such as Acme"], design.ShownColumns.Where(c => c.Field is not ("ingredients" or "allergens")).Select(c => c.Label));
        Assert.DoesNotContain(design.ShownColumns, c => c.Field is "Notes" or "name" or "price" or "fixedWeightGrams");
        Assert.Equal("2 products look the same in the list as another. Showing \"Color\" would tell them all apart.", design.AlikeNote);
        Assert.Equal(["Logo Shirt", "Logo Shirt"], design.ShownExamples);
        Assert.Equal(("to check", NoticeKind.Caution, false), (part.Note, part.NoteKind, part.IsOpen)); // Worth a look, and stops nothing.

        Column(design, "Color").Chosen = true;
        Assert.Empty(design.AlikeNote);
        Assert.Empty(part.Note);
        Assert.Equal(["Logo Shirt, Red", "Logo Shirt, Blue"], design.ShownExamples);
        Assert.Equal(("Color.", true), (part.Summary, part.Changed));

        Column(design, "Maker").Chosen = true;
        Assert.Equal("Color, Maker.", part.Summary);
        Assert.All(design.ShownColumns, c => Assert.True(c.CanChoose));
        Column(design, "Dept").Chosen = true;
        Assert.Equal(["Color", "Maker", "Dept"], design.SelectedStation!.Products.AlsoShow); // In the order they were chosen.
        Assert.Equal("3 columns is the most: tap one chosen to take it out.", design.ShownNote);
        Assert.Equal(["Dept", "Color", "Maker"], design.ShownColumns.Where(c => c.CanChoose).Select(c => c.Field));

        Column(design, "Maker").Chosen = false;
        Assert.Equal(["Color", "Dept"], design.SelectedStation.Products.AlsoShow);
        Assert.Empty(design.ShownNote);
        Assert.All(design.ShownColumns, c => Assert.True(c.CanChoose));
    }

    [Fact]
    public void AColumnChosenAndGoneFromTheListCanBeTakenOut()
    {
        using var temp = new TempFolder();
        TestStation station = Start(temp);
        Sites.Edit(Path.Combine(temp.File("site"), "stations", "station.json"), "\"products\": {", "\"products\": { \"alsoShow\": [\"Shade\"],");
        DesignerViewModel design = station.Design();
        design.Start(null);
        ShownColumn gone = Column(design, "Shade");
        Assert.Equal(("Shade", true, true), (gone.ToString(), gone.Chosen, gone.CanChoose));
        gone.Chosen = false;
        Assert.Empty(design.SelectedStation!.Products.AlsoShow);
        Assert.DoesNotContain(design.ShownColumns, c => c.Field == "Shade");
    }

    [Fact]
    public void TheStationShowsFindsAndNamesWhatWasSaved()
    {
        using var temp = new TempFolder();
        TestStation station = Start(temp);
        DesignerViewModel design = station.Design();
        design.Start(null);
        Column(design, "Color").Chosen = true;
        design.SaveCommand.Execute(null);

        MainViewModel view = station.View;
        view.Initialize();
        Assert.False(view.HasLoadErrors, string.Join(Environment.NewLine, view.LoadErrors));
        Assert.Equal(["Red", "Blue", ""], view.VisibleProducts.Select(r => r.Also));
        Assert.Equal("300002 Logo Shirt, Blue", view.VisibleProducts[1].ToString());

        view.SearchText = "shirt blue";
        Assert.Equal("300002", Assert.Single(view.VisibleProducts).Code);
        view.Tick(view.VisibleProducts[0]);
        Assert.Equal("1 x Logo Shirt, Blue", Assert.Single(view.Run).What);
    }

    /// <summary>The row has it on a wide list and on a narrow one.</summary>
    [Fact]
    public void TheListHasALineForIt()
    {
        string screen = File.ReadAllText(Path.Combine(Repo.Root, "src", "Gumption.Station", "MainWindow.xaml"));
        Assert.Equal(3, screen.Split("Text=\"{Binding Also}\"").Length);
        Assert.Contains("<Setter TargetName=\"Also\" Property=\"Visibility\" Value=\"Collapsed\" />", screen, StringComparison.Ordinal);
    }
}
