using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Printing several products in one run (D28), ticked in the list (D52).</summary>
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

    private static ProductRow Row(MainViewModel view, string code) => view.VisibleProducts.Single(p => p.Code == code);

    private static async Task Settled(MainViewModel view)
    {
        for (int i = 0; i < 200 && !view.LabelPrintable && view.Problems.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Ticks a product, or adds another label of one ticked already, and fills in the rest on the screen.</summary>
    private static async Task Add(MainViewModel view, string code, int quantity, string? design = null, string lot = "")
    {
        if (Row(view, code).IsTicked)
        {
            Assert.True(view.AddAnother(view.Run.Last(l => l.Code == code)));
        }
        else
        {
            view.Tick(Row(view, code));
        }

        if (design is not null)
        {
            view.SelectedTemplate = view.Templates.Single(t => t.Id == design);
        }

        if (view.Entries.Count > 0)
        {
            view.Entries[0].Text = lot;
        }

        foreach (char digit in quantity.ToString(System.Globalization.CultureInfo.InvariantCulture))
        {
            view.DigitCommand.Execute(digit.ToString());
        }

        await Settled(view);
        Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
    }

    [Fact]
    public async Task ARunPrintsEachRollInTurnAndEnds()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        await Add(view, "100001", 20, lot: "A17");
        await Add(view, "100002", 3, "shelf-2x1");
        await Add(view, "100002", 5, "product-4x6");
        await Add(view, "100001", 1, lot: "B2"); // Another lot is another label.
        Assert.Empty(printer.Sent);
        Assert.Equal("2 products, 29 labels", view.RunSummary);
        Assert.Equal(["x 21", "x 8", "", ""], view.VisibleProducts.Select(p => p.ToPrintText));

        // Those for one roll are together, whenever they were ticked.
        Assert.Equal(["20 x Roasted Salted Almonds, 8 oz", "1 x Roasted Salted Almonds, 8 oz", "5 x Trail Mix, 10 oz", "3 x Trail Mix, 10 oz"], view.Run.Select(l => l.What));
        Assert.Equal("Print 26 labels on 4 x 6 in label", view.RunPrintText);
        Assert.Contains("2 sizes of label", view.RunNote, StringComparison.Ordinal);

        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(["100001 x20 product-4x6 12-24", "100001 x1 product-4x6 12-24", "100002 x5 product-4x6 12-24"], printer.Sent);
        Assert.Equal("26 labels of 3 products sent to the printer. Now put in the 2 x 1 in label roll.", view.RunNote);
        Assert.Equal([false, true, false, false], view.VisibleProducts.Select(p => p.IsTicked));

        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal("100002 x3 shelf-2x1 12-24", printer.Sent[^1]);
        Assert.False(view.HasRun);
        Assert.Empty(view.Run);
        string log = station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!);
        Assert.Equal(5, File.ReadAllLines(log).Length); // The header, and a row for each product.
    }

    /// <summary>Looking at a label is not asking for it, and one ticked shows as it was left.</summary>
    [Fact]
    public async Task LookingAtOtherProductsChangesNothingTicked()
    {
        using var temp = new TempFolder();
        (TestStation station, _) = Start(temp);
        MainViewModel view = station.View;
        await Add(view, "100001", 12, lot: "A17");
        view.SelectedPackDay = view.PackDays.Single(d => d.FromToday == -1);

        view.SelectedProduct = Row(view, "100002");
        Assert.Equal(("1", string.Empty, -1), (view.Quantity, view.Entries[0].Text, view.SelectedPackDay!.FromToday)); // The batch's day stays.
        view.Quantity = "7";
        view.Entries[0].Text = "ZZ";
        view.SelectedPackDay = view.PackDays.Single(d => d.IsToday);
        Assert.Equal("12 x Roasted Salted Almonds, 8 oz. 4 x 6 in label. Packed Wed, Dec 23, 2026; Lot code: A17", Assert.Single(view.Run).ToString());
        Assert.False(Row(view, "100002").IsTicked);

        view.SelectedProduct = Row(view, "100001");
        Assert.Equal(("12", "A17", -1), (view.Quantity, view.Entries[0].Text, view.SelectedPackDay!.FromToday));
        view.SelectedProduct = Row(view, "100004");
        Assert.True(view.SelectedPackDay!.IsToday); // One label's day is not the next product's.
        view.SelectedProduct = Row(view, "100001");
        view.IncrementCommand.Execute(null);
        view.Entries[0].Text = "B2";
        Assert.Equal("13 x Roasted Salted Almonds, 8 oz. 4 x 6 in label. Packed Wed, Dec 23, 2026; Lot code: B2", Assert.Single(view.Run).ToString());
        Assert.Equal("x 13", Row(view, "100001").ToPrintText);
    }

    /// <summary>One product could be on the screen and another ticked, so Print there would print one or the other.</summary>
    [Fact]
    public async Task NothingPrintsFromTheScreenWhileAnyIsTicked()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        view.SelectedProduct = Row(view, "100002");
        await Settled(view);
        Assert.True(view.PrintCommand.CanExecute(null));
        view.Tick(Row(view, "100001"));
        view.SelectedProduct = Row(view, "100002");
        await Settled(view);
        Assert.True(view.LabelPrintable);
        Assert.False(view.PrintCommand.CanExecute(null));
        await view.PrintCommand.ExecuteAsync(null);
        Assert.Empty(printer.Sent);

        view.Untick(Row(view, "100001"));
        Assert.True(view.PrintCommand.CanExecute(null));
        await view.PrintCommand.ExecuteAsync(null);
        Assert.Equal(["100002 x1 product-4x6 12-24"], printer.Sent);
    }

    /// <summary>Entered first and ticked after is the same as ticked first.</summary>
    [Fact]
    public async Task TickingTheProductOnTheScreenKeepsWhatIsEnteredAndUntickingLeavesItThere()
    {
        using var temp = new TempFolder();
        (TestStation station, _) = Start(temp);
        MainViewModel view = station.View;
        view.SelectedProduct = Row(view, "100001");
        view.Quantity = "6";
        view.Entries[0].Text = "A17";
        view.Tick(Row(view, "100001"));
        Assert.Equal("6 x Roasted Salted Almonds, 8 oz", Assert.Single(view.Run).What);
        Assert.Contains("Lot code: A17", view.Run[0].Details, StringComparison.Ordinal);

        Assert.Null(view.UntickQuestion(Row(view, "100001")));
        view.Untick(Row(view, "100001"));
        Assert.Empty(view.Run);
        Assert.Equal(("6", "A17"), (view.Quantity, view.Entries[0].Text));
        view.Quantity = "8";
        Assert.Empty(view.Run);

        await Add(view, "100001", 2, lot: "A17");
        await Add(view, "100001", 3, lot: "B2");
        Assert.Contains("2 different labels", view.UntickQuestion(Row(view, "100001")), StringComparison.Ordinal);
        await Add(view, "100002", 1);
        Assert.Equal("Untick everything? 2 products, 6 labels will not print.", view.ClearQuestion);
        view.ClearRun();
        Assert.False(view.HasRun);
        Assert.Null(view.SelectedProduct);
        Assert.DoesNotContain(view.VisibleProducts, p => p.IsTicked);
    }

    [Fact]
    public async Task ASearchHidesWhatIsTickedAndForgetsNothing()
    {
        using var temp = new TempFolder();
        (TestStation station, _) = Start(temp);
        MainViewModel view = station.View;
        await Add(view, "100001", 12, lot: "A17");
        await Add(view, "100001", 4, lot: "B2");
        view.ChangeInRun(view.Run[0]);
        view.SearchText = "Trail";
        Assert.Null(view.SelectedProduct);
        view.Tick(Assert.Single(view.VisibleProducts));
        Assert.Equal("Trail", view.SearchText);
        Assert.Equal("2 products, 17 labels", view.RunSummary);
        view.ClearSearchCommand.Execute(null);
        Assert.Equal("100002", view.SelectedProduct!.Code);
        Assert.Equal(["Lot code: A17", "Lot code: B2"], view.Run.Take(2).Select(l => l.Entered));

        Assert.True(view.ChangeInRun(view.Run[0])); // The first lot, not the last.
        view.Quantity = "13";
        Assert.Equal([13, 4, 1], view.Run.Select(l => l.Quantity));
    }

    /// <summary>1 stands there until something is typed: typed after it, 1 and 2 would be 112 labels.</summary>
    [Fact]
    public void TheFirstDigitReplacesTheOneTheScreenPutThere()
    {
        using var temp = new TempFolder();
        (TestStation station, _) = Start(temp);
        MainViewModel view = station.View;
        view.SelectedProduct = Row(view, "100001");
        view.DigitCommand.Execute("1");
        view.DigitCommand.Execute("2");
        Assert.Equal("12", view.Quantity);
        view.BackspaceCommand.Execute(null);
        view.DigitCommand.Execute("5");
        Assert.Equal("15", view.Quantity);
    }

    /// <summary>The day turning clears what was entered for a label not in the run, and must not for one that is.</summary>
    [Fact]
    public async Task ATickedLabelOnTheScreenAsTheDayTurnsKeepsItsDayAndLot()
    {
        using var temp = new TempFolder();
        (TestStation station, _) = Start(temp);
        MainViewModel view = station.View;
        await Add(view, "100001", 12, lot: "A17");
        station.Clock.Now = new DateTime(2026, 12, 25, 0, 5, 0, DateTimeKind.Local);
        Assert.True(view.CheckDay());
        Assert.Equal(("12", "A17", -1), (view.Quantity, view.Entries[0].Text, view.SelectedPackDay!.FromToday));
        Assert.Equal("12 x Roasted Salted Almonds, 8 oz. 4 x 6 in label. Packed Thu, Dec 24, 2026; Lot code: A17", Assert.Single(view.Run).ToString());
        Assert.StartsWith("It is a new day, and Roasted Salted Almonds, 8 oz is still dated", view.StatusMessage, StringComparison.Ordinal);

        view.Tick(Row(view, "100002")); // The next is today's.
        Assert.StartsWith("Packed Fri, Dec 25, 2026", view.Run[1].Details, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HowManyLeftEmptyIsRefusedBeforeAnyPrints()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        await Add(view, "100001", 1);
        await Add(view, "100002", 1);
        view.ClearQuantityCommand.Execute(null);
        Assert.Equal("x 0", Row(view, "100002").ToPrintText);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Empty(printer.Sent);
        Assert.Equal([null, "How many to print is not entered"], view.Run.Select(l => l.Problem));
    }

    /// <summary>A label printed again joins what is ticked as a label of its own, and changes none of them.</summary>
    [Fact]
    public async Task PrintingAgainWhileOthersAreTickedAddsToThem()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        view.SelectedProduct = Row(view, "100001");
        view.Entries[0].Text = "A17";
        await Settled(view);
        await view.PrintCommand.ExecuteAsync(null);
        await Add(view, "100001", 12, lot: "B2");
        Assert.True(view.PrintAgain((await view.PrintedLabelsAsync())[0]));
        Assert.EndsWith("it is ticked with the others", view.StatusMessage, StringComparison.Ordinal);
        Assert.Equal([(12, "Lot code: B2"), (1, "Lot code: A17")], view.Run.Select(l => (l.Quantity, l.Entered)));
        printer.Sent.Clear();
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(2, printer.Sent.Count);
        Assert.Null(view.SelectedProduct); // Left there, it would look as if it were still to print.
    }

    [Fact]
    public async Task ARunThePrinterStopsKeepsTheRestAndCarriesOn()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        await Add(view, "100001", 1);
        await Add(view, "100002", 2);
        await Add(view, "100004", 3);
        printer.Refuses = "100002";
        await view.PrintRunAsync(view.RunRoll);
        Assert.Single(printer.Sent);
        Assert.Equal(["100002", "100004"], view.Run.Select(l => l.Code));
        Assert.Equal("Not printed: out of labels", view.Run[0].Problem);
        Assert.StartsWith("STOPPED at Trail Mix, 10 oz. 1 of 3 products went to the printer", view.RunNote, StringComparison.Ordinal);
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
        await Add(view, "100001", 1);
        station.Clock.Now = new DateTime(2026, 12, 25, 0, 5, 0, DateTimeKind.Local);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(prints ? ["100001 x1 product-4x6 12-24"] : [], printer.Sent);
        Assert.Equal(!prints, view.HasRun);
    }

    [Fact]
    public async Task OneProductMayPrintAloneOrGoBackToTheScreenToBeChanged()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        await Add(view, "100001", 40, lot: "A17");
        await Add(view, "100002", 2);
        await view.PrintRunAsync([view.Run[1]]);
        Assert.Equal(["100002 x2 product-4x6 12-24"], printer.Sent);

        Assert.True(view.ChangeInRun(view.Run[0]));
        Assert.Equal(("100001", "40", "A17"), (view.SelectedProduct!.Code, view.Quantity, view.Entries[0].Text));
        view.Quantity = "41";
        Assert.Equal(41, Assert.Single(view.Run).Quantity);
    }

    /// <summary>Yesterday's lot or day on today's food would be wrong, so neither is kept (D40).</summary>
    [Fact]
    public async Task ASavedRunIsOpenedAnotherDayWithThatDaysDateAndNoLot()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer) = Start(temp);
        MainViewModel view = station.View;
        await Add(view, "100001", 12, lot: "A17");
        await Add(view, "100001", 8, lot: "B2");
        await Add(view, "100002", 3, "shelf-2x1");
        view.SaveRun("  Morning ");
        Assert.StartsWith("Saved as Morning: 2 products", view.RunNote, StringComparison.Ordinal);
        await view.PrintRunAsync(view.RunRoll);
        await view.PrintRunAsync(view.RunRoll);
        Assert.False(view.HasRun);
        Assert.Empty(view.RunName);
        printer.Sent.Clear();

        station.Clock.Now = new DateTime(2026, 12, 26, 6, 0, 0, DateTimeKind.Local);
        SavedRunRow saved = Assert.Single(view.SavedRuns());
        Assert.Equal("Morning. 2 products, 23 labels: 20 x Roasted Salted Almonds, 8 oz; 3 x Trail Mix, 10 oz", saved.ToString());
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
        await Add(view, "100001", 1);
        await Add(view, "100004", 3);
        view.SaveRun("Morning");
        view.ClearRun();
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
        await Add(view, "100001", 5, lot: "A17");
        view.SaveRun("Morning");
        view.ClearRun();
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
        await Add(view, "100001", 1);
        view.SaveRun("Morning");
        view.ClearRun();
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
        Assert.Equal("Holiday. 60 products, 120 labels: 2 x Box 1; 2 x Box 2; 2 x Box 3; 2 x Box 4; 2 x Box 5 and 55 more", row.ToString());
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
