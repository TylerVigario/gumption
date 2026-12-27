using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Printing several products in one run (D28).</summary>
public sealed class PrintRunTests
{
    /// <summary>A printer that keeps what it was sent, and refuses one product when told to.</summary>
    private sealed class Printer : ILabelSink
    {
        public List<string> Sent { get; } = [];

        public string? Refuses { get; set; }

        public string Description => "a printer";

        public bool IsLive => true;

        public PrintOutcome Print(LabelRender label, int quantity)
        {
            if (label.Product.Code == Refuses)
            {
                return new PrintOutcome(false, "out of labels");
            }

            Sent.Add($"{label.Product.Code} x{quantity} {label.Template.Id} {label.PackDate:MM-dd}");
            return new PrintOutcome(true, "sent");
        }
    }

    private static (TestStation Station, Printer Printer) Start(TempFolder temp, int back = 1)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", "{packDate:MM/dd/yy} {ask:Lot code (optional)}");
        Sites.Edit(Path.Combine(temp.File("site"), "stations", "station.json"), "\"template\": \"product-4x6\",", $"\"template\": \"product-4x6\", \"packDaysBack\": {back},");
        station.Clock.Now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        var printer = new Printer();
        station.Session.Sink = printer;
        return (station, printer);
    }

    private static async Task Add(MainViewModel view, string code, int quantity, string? design = null, string lot = "")
    {
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == code);
        if (design is not null)
        {
            view.SelectedTemplate = view.Templates.Single(t => t.Id == design);
        }

        if (view.Entries.Count > 0)
        {
            view.Entries[0].Text = lot;
        }

        view.Quantity = quantity.ToString(System.Globalization.CultureInfo.InvariantCulture);
        for (int i = 0; i < 200 && !view.LabelPrintable && view.Problems.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.True(view.AddToRunCommand.CanExecute(null), string.Join(Environment.NewLine, view.Problems));
        view.AddToRunCommand.Execute(null);
    }

    [Fact]
    public async Task ARunPrintsEachRollInTurnAndEnds()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 12, lot: "A17");
        await Add(view, "100002", 3, "shelf-2x1");
        await Add(view, "100002", 5);
        await Add(view, "100001", 8, lot: "A17"); // More of the same label.
        await Add(view, "100001", 1, lot: "B2"); // Another lot is another label.
        Assert.Empty(printer.Sent);
        Assert.Null(view.SelectedProduct);

        // Those for one roll are together, whenever they were added.
        Assert.Equal(["20 x Roasted Salted Almonds", "5 x Trail Mix", "1 x Roasted Salted Almonds", "3 x Trail Mix"], view.Run.Select(l => l.What));
        Assert.Equal("Print 26 labels on 4 x 6 in label", view.RunPrintText);
        Assert.Contains("2 sizes of label", view.RunNote, StringComparison.Ordinal);

        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(["100001 x20 product-4x6 12-24", "100002 x5 product-4x6 12-24", "100001 x1 product-4x6 12-24"], printer.Sent);
        Assert.Equal("26 labels of 3 products sent to the printer. Now put in the 2 x 1 in label roll.", view.RunNote);
        Assert.True(view.IsMakingRun);

        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal("100002 x3 shelf-2x1 12-24", printer.Sent[^1]);
        Assert.False(view.IsMakingRun);
        Assert.Empty(view.Run);
        string log = station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!);
        Assert.Equal(5, File.ReadAllLines(log).Length); // The header, and a row for each product.
    }

    [Fact]
    public async Task ARunThePrinterStopsKeepsTheRestAndCarriesOn()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 1);
        await Add(view, "100002", 2);
        await Add(view, "100004", 3);
        printer.Refuses = "100002";
        await view.PrintRunAsync(view.RunRoll);
        Assert.Single(printer.Sent);
        Assert.Equal(["100002", "100004"], view.Run.Select(l => l.Code));
        Assert.Equal("Not printed: out of labels", view.Run[0].Problem);
        Assert.StartsWith("STOPPED at Trail Mix. 1 of 3 products went to the printer", view.RunNote, StringComparison.Ordinal);
        Assert.False(view.IsBusy);

        printer.Refuses = null;
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(["100001 x1 product-4x6 12-24", "100002 x2 product-4x6 12-24", "100004 x3 product-4x6 12-24"], printer.Sent);
    }

    /// <summary>A product gone from the list since is found before the first label, not in the middle.</summary>
    [Fact]
    public async Task NothingPrintsWhileOneOfThemCannot()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 1);
        await Add(view, "100004", 3);
        string products = Path.Combine(temp.File("site"), "sample", "products.csv");
        File.WriteAllLines(products, File.ReadAllLines(products).Where(l => !l.StartsWith("100004", StringComparison.Ordinal)));
        view.ReloadCommand.ExecuteAndWait();
        station.Session.Sink = printer;
        Assert.Equal(2, view.Run.Count); // A list read again does not lose the run.

        await view.PrintRunAsync(view.RunRoll);
        Assert.Empty(printer.Sent);
        Assert.StartsWith("NOTHING PRINTED: 1 product cannot print", view.RunNote, StringComparison.Ordinal);
        Assert.Equal([null, "No longer in the product list"], view.Run.Select(l => l.Problem));
        Assert.False(view.ChangeInRun(view.Run[1]));

        view.RemoveFromRun(view.Run[1]);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Single(printer.Sent);
    }

    /// <summary>Its labels say the day they were looked at with, or do not print.</summary>
    [Theory]
    [InlineData(1, true)]
    [InlineData(0, false)]
    public async Task ARunLeftOvernightKeepsItsDayWhereTheStationAllowsIt(int back, bool prints)
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp, back);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 1);
        station.Clock.Now = new DateTime(2026, 12, 25, 0, 5, 0, DateTimeKind.Local);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(prints ? ["100001 x1 product-4x6 12-24"] : [], printer.Sent);
        Assert.Equal(!prints, view.IsMakingRun);
    }

    [Fact]
    public async Task OneProductMayPrintAloneOrGoBackToTheScreenToBeChanged()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 40, lot: "A17");
        await Add(view, "100002", 2);
        await view.PrintRunAsync([view.Run[1]]);
        Assert.Equal(["100002 x2 product-4x6 12-24"], printer.Sent);

        Assert.True(view.ChangeInRun(view.Run[0]));
        Assert.Empty(view.Run);
        Assert.True(view.IsMakingRun);
        Assert.Equal(("100001", "40", "A17"), (view.SelectedProduct!.Code, view.Quantity, view.Entries[0].Text));
    }

    [Fact]
    public async Task TheMostOfOneLabelHoldsInARunToo()
    {
        using var temp = new TempFolder();
        (TestStation station, _) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 999);
        await Add(view, "100001", 1);
        Assert.StartsWith("NOT ADDED", view.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(999, Assert.Single(view.Run).Quantity);
    }

    /// <summary>Yesterday's lot or day on today's food would be wrong, so neither is kept (D40).</summary>
    [Fact]
    public async Task ASavedRunIsOpenedAnotherDayWithThatDaysDateAndNoLot()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 12, lot: "A17");
        await Add(view, "100001", 8, lot: "B2");
        await Add(view, "100002", 3, "shelf-2x1");
        view.SaveRun("  Morning ");
        Assert.StartsWith("Saved as Morning: 2 products", view.RunNote, StringComparison.Ordinal);
        await view.PrintRunAsync(view.RunRoll);
        await view.PrintRunAsync(view.RunRoll);
        Assert.False(view.IsMakingRun);
        Assert.Empty(view.RunName);
        printer.Sent.Clear();

        station.Clock.Now = new DateTime(2026, 12, 26, 6, 0, 0, DateTimeKind.Local);
        SavedRunRow saved = Assert.Single(view.SavedRuns());
        Assert.Equal("Morning. 2 products, 23 labels: 20 x Roasted Salted Almonds, 3 x Trail Mix", saved.ToString());
        view.OpenRun(saved.Run);
        Assert.Empty(printer.Sent);
        Assert.Equal("Morning", view.RunName);
        Assert.EndsWith("Lot code not entered (optional)", view.Run[0].Details, StringComparison.Ordinal);
        Assert.DoesNotContain("A17", view.Run[0].ToString(), StringComparison.Ordinal);

        view.OpenRun(saved.Run); // Twice prints nothing twice.
        Assert.Equal([20, 3], view.Run.Select(l => l.Quantity));
        await view.PrintRunAsync(view.RunRoll);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(["100001 x20 product-4x6 12-26", "100002 x3 shelf-2x1 12-26"], printer.Sent);
        Assert.Single(view.SavedRuns()); // Printing it does not use it up.
    }

    [Fact]
    public async Task ASavedRunSaysWhatIsGoneAndOpensTheRest()
    {
        using var temp = new TempFolder();
        (TestStation station, _) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 1);
        await Add(view, "100004", 3);
        view.SaveRun("Morning");
        view.EndRun();
        string products = Path.Combine(temp.File("site"), "sample", "products.csv");
        File.WriteAllLines(products, File.ReadAllLines(products).Where(l => !l.StartsWith("100004", StringComparison.Ordinal)));
        view.ReloadCommand.ExecuteAndWait();

        view.OpenRun(view.SavedRuns().Single().Run);
        Assert.Equal("100001", Assert.Single(view.Run).Code);
        Assert.Matches("^LEFT OUT of Morning: .+ \\(no longer in the product list\\)\\. ", view.RunNote);
        Assert.EndsWith("1 left out", view.StatusMessage, StringComparison.Ordinal);
    }

    /// <summary>A label that must have a lot is refused until it is given one, a saved run's as any other.</summary>
    [Fact]
    public async Task ASavedRunsLabelWaitsForWhatItMustBeGiven()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 5, lot: "A17");
        view.SaveRun("Morning");
        view.EndRun();
        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json"), "Lot code (optional)", "Lot code");
        view.ReloadCommand.ExecuteAndWait();
        station.Session.Sink = printer;

        view.OpenRun(view.SavedRuns().Single().Run);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Empty(printer.Sent);
        Assert.Contains("Lot code is not entered", view.Run[0].Problem, StringComparison.Ordinal);
        Assert.True(view.ChangeInRun(view.Run[0]));
        Assert.Equal(("100001", "5"), (view.SelectedProduct!.Code, view.Quantity));
    }

    [Fact]
    public async Task ASavedRunOpenedIntoAnotherIsNoLongerSavedUnderItsName()
    {
        using var temp = new TempFolder();
        (TestStation station, _) = Start(temp);
        MainViewModel view = station.View;
        view.StartRun();
        await Add(view, "100001", 1);
        view.SaveRun("Morning");
        view.EndRun();
        view.StartRun();
        await Add(view, "100002", 2);
        view.OpenRun(view.SavedRuns().Single().Run);
        Assert.Equal(2, view.Run.Count);
        Assert.Empty(view.RunName);

        view.SaveRun("MORNING"); // The same name, whatever its case.
        Assert.Equal("MORNING", Assert.Single(view.SavedRuns()).Name);
        view.DeleteSavedRun("morning");
        Assert.Empty(view.SavedRuns());
    }

    /// <summary>Axe.Windows fails a name over 512 characters, which a long run's products would pass.</summary>
    [Fact]
    public void ALongSavedRunNamesItsFirstProducts()
    {
        var row = new SavedRunRow(new SavedRun("Holiday", [.. Enumerable.Range(1, 60).Select(i => new SavedRunLine($"{i}", $"Box {i}", "product-4x6", 2))]));
        Assert.Equal("Holiday. 60 products, 120 labels: 2 x Box 1, 2 x Box 2, 2 x Box 3, 2 x Box 4, 2 x Box 5 and 55 more", row.ToString());
    }

    /// <summary>What a damaged file holds may still be recovered, so saving does not write over it.</summary>
    [Theory]
    [InlineData("{ \"format\": \"gumption.saved-runs/1\", \"runs\": [ {")]
    [InlineData("{ \"format\": \"gumption.saved-runs/2\", \"runs\": [] }")]
    [InlineData("{ \"format\": \"gumption.saved-runs/1\", \"runs\": [ { \"name\": \"Morning\" } ] }")]
    [InlineData("[]")]
    public void AFileOfSavedRunsThatCannotBeReadIsLeftAsItIs(string text)
    {
        using var temp = new TempFolder();
        string path = temp.File("station.json");
        File.WriteAllText(path, text);
        var store = new SavedRunStore(path);
        Assert.Throws<InvalidDataException>(store.Load);
        Assert.Throws<InvalidDataException>(() => store.Save(new SavedRun("Evening", [])));
        Assert.Equal(text, File.ReadAllText(path));
    }
}
