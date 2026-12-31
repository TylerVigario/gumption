using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What else one computer's list shows of each product, chosen beside its search (D76).</summary>
public sealed class ListColumnsTests
{
    private const string List = """
        itemNumber,name,price,uom,fixedWeight,ingredients,allergens,Dept,Color,Maker,Notes
        300001,Logo Shirt,20.00,EA,,,,Gifts,Red,Acme,"A long note of what the shop knows about the shirt, which nobody reads in a list."
        300002,Logo Shirt,20.00,EA,,,,Gifts,Blue,Acme,
        300003,Trail Mix,6.49,FW,10,Peanuts.,Contains: Peanuts.,Snacks,,Acme,
        """;

    private static TestStation Start(TempFolder temp, string? alsoShow = null)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        File.WriteAllText(Path.Combine(temp.File("site"), "sample", "products.csv"), List);
        if (alsoShow is not null)
        {
            Sites.Edit(Path.Combine(temp.File("site"), "stations", "station.json"), "\"products\": {", $"\"products\": {{ \"alsoShow\": [{alsoShow}],");
        }

        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return station;
    }

    /// <summary>The same computer, with Gumption opened again.</summary>
    private static MainViewModel Again(TempFolder temp)
    {
        MainViewModel view = TestStation.Own(temp.File("station"), Path.Combine(temp.File("site"), "gumption.jsonc"), new() { Printer = new() { Output = Gumption.Configuration.PrinterOutput.Png } }).View;
        view.Initialize();
        return view;
    }

    private static string Kept(TempFolder temp) => Path.Combine(temp.File("station"), "columns-shown", "station.json");

    private static ShownColumn Column(MainViewModel view, string field) => view.ShownColumns.Single(c => c.Field == field);

    private static string[] Rows(MainViewModel view) => [.. view.VisibleProducts.Select(r => r.Also)];

    [Fact]
    public void AColumnChosenIsInTheRowsAtOnceAndKept()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp).View;
        Assert.Equal(["", "", ""], Rows(view));
        Assert.Empty(view.ShownColumns);

        view.ToggleColumnsCommand.Execute(null);
        Assert.True(view.ShowsColumns);
        Assert.Equal(["uom", "allergens", "Dept", "Color", "Maker"], view.ShownColumns.Select(c => c.Field).Where(f => f != "ingredients"));
        Assert.Equal("Color, such as Red", Column(view, "Color").ToString());
        Assert.StartsWith("Choose up to 3 more columns to show with each product, on this computer only.", view.ColumnsHelp, StringComparison.Ordinal);
        Assert.Equal(("0 of 3 chosen", ""), (view.ColumnsCount, view.ColumnsNote));

        ProductRow row = view.VisibleProducts[0];
        int drawnAgain = 0; // Told apart from the row's status, which the check of every label sets when it gets to it.
        row.PropertyChanged += (_, e) => drawnAgain += e.PropertyName is "" ? 1 : 0;
        Column(view, "Maker").Chosen = true;
        Assert.Equal(1, drawnAgain); // All of it, which is what the list on the screen draws again for.
        Column(view, "Color").Chosen = true;
        Assert.Equal(["Acme, Red", "Acme, Blue", "Acme"], Rows(view)); // In the order they were chosen.
        Assert.Equal("300002 Logo Shirt, Acme, Blue", view.VisibleProducts[1].ToString());
        Assert.Equal("Trail Mix, 10 oz, Acme", view.VisibleProducts[2].NameInList);
        Assert.Equal("2 of 3 chosen", view.ColumnsCount);
        Assert.Same(row, view.VisibleProducts[0]); // The list keeps its place.

        view.ToggleColumnsCommand.Execute(null);
        Assert.False(view.ShowsColumns);
        Assert.Equal(["Acme, Red", "Acme, Blue", "Acme"], Rows(view));

        MainViewModel again = Again(temp);
        Assert.Equal(["Acme, Red", "Acme, Blue", "Acme"], Rows(again));
        again.ToggleColumnsCommand.Execute(null);
        Assert.Equal(["Color", "Maker"], again.ShownColumns.Where(c => c.Chosen).Select(c => c.Field));
        Column(again, "Maker").Chosen = false;
        Assert.Equal(["Red", "Blue", ""], Rows(again));
        Assert.Equal(["Red", "Blue", ""], Rows(Again(temp)));
    }

    [Fact]
    public void ThreeAreTheMost()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp).View;
        view.ToggleColumnsCommand.Execute(null);
        foreach (string field in new[] { "Color", "Dept", "Maker" })
        {
            Assert.All(view.ShownColumns, c => Assert.True(c.CanChoose));
            Column(view, field).Chosen = true;
        }

        Assert.Equal(["Dept", "Color", "Maker"], view.ShownColumns.Where(c => c.CanChoose).Select(c => c.Field));
        Assert.Equal(("3 of 3 chosen", "3 columns is the most: tap one chosen to take it out."), (view.ColumnsCount, view.ColumnsNote));
        Column(view, "Dept").Chosen = false;
        Assert.All(view.ShownColumns, c => Assert.True(c.CanChoose));
        Assert.Empty(view.ColumnsNote);
    }

    [Fact]
    public void ClearGoesBackToWhatTheStationShows()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp, "\"Color\"").View;
        Assert.False(view.ClearColumnsCommand.CanExecute(null));
        view.ToggleColumnsCommand.Execute(null);
        Assert.False(view.ClearColumnsCommand.CanExecute(null));

        // What the station has every list show is said, and is not among the choices.
        Assert.StartsWith("This station always shows Color. Choose up to 2 more columns", view.ColumnsHelp, StringComparison.Ordinal);
        Assert.DoesNotContain(view.ShownColumns, c => c.Field == "Color");
        Column(view, "Maker").Chosen = true;
        Assert.Equal(["Red, Acme", "Blue, Acme", "Acme"], Rows(view));
        Assert.True(view.ClearColumnsCommand.CanExecute(null));

        view.ClearColumnsCommand.Execute(null);
        Assert.Equal(["Red", "Blue", ""], Rows(view));
        Assert.All(view.ShownColumns, c => Assert.False(c.Chosen));
        Assert.False(view.ClearColumnsCommand.CanExecute(null));
        Assert.Equal(["Red", "Blue", ""], Rows(Again(temp)));
    }

    /// <summary>A station's list may come to show what someone had chosen, or leave no room for it.</summary>
    [Fact]
    public void WhatTheStationShowsComesFirst()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp).View;
        view.ToggleColumnsCommand.Execute(null);
        Column(view, "Color").Chosen = true;
        Column(view, "Dept").Chosen = true;

        string file = Path.Combine(temp.File("site"), "stations", "station.json");
        Sites.Edit(file, "\"products\": {", "\"products\": { \"alsoShow\": [\"color\"],");
        view.Initialize();
        Assert.Equal(["Red, Gifts", "Blue, Gifts", "Snacks"], Rows(view)); // Each once.
        Assert.Equal("1 of 2 chosen", view.ColumnsCount); // The choice, still open, follows.

        Sites.Edit(file, "[\"color\"]", "[\"Maker\", \"uom\", \"Color\"]");
        view.Initialize();
        Assert.Equal(["Acme, EA, Red", "Acme, EA, Blue", "Acme, FW"], Rows(view));
        Assert.Equal("This station always shows Maker, uom, Color, and there is no room for more.", view.ColumnsHelp);
        Assert.Empty(view.ShownColumns);
        Assert.Equal(("", ""), (view.ColumnsCount, view.ColumnsNote));

        Sites.Edit(file, "[\"Maker\", \"uom\", \"Color\"]", "[]");
        view.Initialize();
        Assert.Equal(["Red, Gifts", "Blue, Gifts", "Snacks"], Rows(view)); // As it was chosen.
    }

    [Fact]
    public void ASearchFindsWhatIsShown()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp).View;
        view.SearchText = "shirt blue";
        Assert.Empty(view.VisibleProducts);
        Assert.NotEmpty(view.NothingFound);

        view.ToggleColumnsCommand.Execute(null);
        Column(view, "Color").Chosen = true;
        Assert.Equal("300002", Assert.Single(view.VisibleProducts).Code);
        Assert.Empty(view.NothingFound);
        Assert.Equal("1 of 3 products for \"shirt blue\"", view.FoundText);

        view.ClearColumnsCommand.Execute(null);
        Assert.Empty(view.VisibleProducts);
    }

    /// <summary>What tells products apart everywhere is for the station to say (D75): this is one list's.</summary>
    [Fact]
    public void ItIsOneListsAndChangesNoNameElsewhere()
    {
        using var temp = new TempFolder();
        MainViewModel view = Start(temp).View;
        view.ToggleColumnsCommand.Execute(null);
        Column(view, "Color").Chosen = true;
        view.Tick(view.VisibleProducts[1]);
        Assert.Equal("1 x Logo Shirt", Assert.Single(view.Run).What);
        Assert.Equal("Logo Shirt", view.VisibleProducts[1].NameInFull);
        Assert.Equal("Logo Shirt, Blue", view.VisibleProducts[1].NameInList);
    }

    [Fact]
    public void TheChoiceClosesForAProductOrTheKeyboard()
    {
        using var temp = new TempFolder();
        TestStation station = Start(temp);
        MainViewModel view = station.View;
        view.ToggleColumnsCommand.Execute(null);
        view.SelectedProduct = view.VisibleProducts[2];
        Assert.False(view.ShowsColumns); // Its label is where the choice was.

        view.ShowKeyboard = true;
        view.ToggleColumnsCommand.Execute(null);
        Assert.Equal((true, false), (view.ShowsColumns, view.ShowKeyboard));
        Assert.Same(view.VisibleProducts[2], view.SelectedProduct);
        view.ToggleKeyboardCommand.Execute(null);
        Assert.Equal((false, true), (view.ShowsColumns, view.ShowKeyboard));

        // Nothing to choose from once the station does not load.
        view.ToggleColumnsCommand.Execute(null);
        File.WriteAllText(Path.Combine(temp.File("site"), "gumption.jsonc"), "{");
        view.Initialize();
        Assert.False(view.ShowsColumns);
        view.ToggleColumnsCommand.Execute(null);
        Assert.False(view.ShowsColumns);
    }

    [Fact]
    public void AColumnChosenAndGoneFromTheListCanBeTakenOut()
    {
        using var temp = new TempFolder();
        Directory.CreateDirectory(Path.GetDirectoryName(Kept(temp))!);
        File.WriteAllText(Kept(temp), """{ "format": "gumption.columns-shown/1", "columns": ["Shade", "Color"] }""");
        MainViewModel view = Start(temp).View;
        Assert.Equal(["Red", "Blue", ""], Rows(view));
        view.ToggleColumnsCommand.Execute(null);
        Assert.Equal("2 of 3 chosen", view.ColumnsCount);
        ShownColumn gone = Column(view, "Shade");
        Assert.Equal(("Shade", true, true), (gone.ToString(), gone.Chosen, gone.CanChoose));
        gone.Chosen = false;
        Assert.DoesNotContain(view.ShownColumns, c => c.Field == "Shade");
        Assert.Equal("1 of 3 chosen", view.ColumnsCount);
    }

    [Fact]
    public void AFileThatCannotBeReadStopsNothing()
    {
        using var temp = new TempFolder();
        Directory.CreateDirectory(Path.GetDirectoryName(Kept(temp))!);
        File.WriteAllText(Kept(temp), "{ \"format\": ");
        MainViewModel view = Start(temp).View;
        Assert.Equal(["", "", ""], Rows(view));
        view.ToggleColumnsCommand.Execute(null);
        Column(view, "Color").Chosen = true;
        Assert.Equal(["Red", "Blue", ""], Rows(Again(temp)));
    }

    [Fact]
    public void AChoiceThatCannotBeKeptIsSaidAndLastsWhileGumptionRuns()
    {
        using var temp = new TempFolder();
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(temp.File("station")).FullName, "columns-shown"), "in the way");
        MainViewModel view = Start(temp).View;
        view.ToggleColumnsCommand.Execute(null);
        Column(view, "Color").Chosen = true;
        Assert.StartsWith("The list shows this until Gumption closes. It could not be kept: ", view.ColumnsNote, StringComparison.Ordinal);
        view.Initialize();
        Assert.Equal(["Red", "Blue", ""], Rows(view));
    }

    /// <summary>The list read again under someone's hand, as every few minutes, keeps the choice and leaves it open.</summary>
    [Fact]
    public async Task AListReadAgainShowsItToo()
    {
        using var temp = new TempFolder();
        TestStation station = Start(temp);
        MainViewModel view = station.View;
        view.ToggleColumnsCommand.Execute(null);
        ShownColumn color = Column(view, "Color");
        color.Chosen = true;
        File.WriteAllText(Path.Combine(temp.File("site"), "sample", "products.csv"), List.Replace(",Blue,", ",Navy,", StringComparison.Ordinal) + "\r\n300004,Logo Shirt,20.00,EA,,,,Gifts,Green,Acme,\r\n");
        await view.CheckSourcesAsync();
        Assert.Equal(["Red", "Navy", "", "Green"], Rows(view));
        Assert.True(view.ShowsColumns);
        Assert.Same(color, Column(view, "Color")); // Not made again under a finger.
    }
}
