using System.Diagnostics;
using System.Globalization;
using Gumption.Configuration;
using Gumption.Fields;
using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Gumption.Typography;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Labels that say which of their print they are, "Box 3 of 12" (D41).</summary>
public sealed class NumberedLabelTests
{
    /// <summary>A printer that keeps what each label said, and stops where told to.</summary>
    private sealed class Printer : ILabelSink
    {
        public List<string> Sent { get; } = [];

        public int StopsAt { get; set; } = int.MaxValue;

        public string Description => "a printer";

        public bool IsLive => true;

        public PrintOutcome Print(LabelRender label, int quantity)
        {
            if (Sent.Count + 1 >= StopsAt)
            {
                return new PrintOutcome(false, "out of labels");
            }

            Assert.Equal(1, quantity);
            Sent.Add($"{label.Product.Code} {label.Zones.Select(z => z.Text ?? string.Empty).Single(t => t.Contains("Box ", StringComparison.Ordinal)).Split('\n').Single(l => l.StartsWith("Box ", StringComparison.Ordinal))}");
            return new PrintOutcome(true, "sent");
        }
    }

    private static (MainViewModel View, Printer Printer, TestStation Station) Start(TempFolder temp)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", "Box {labelNumber} of {labelCount}");
        station.Clock.Now = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Local);
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        var printer = new Printer();
        station.Session.Sink = printer;
        return (station.View, printer, station);
    }

    private static async Task Settle(MainViewModel view)
    {
        for (int i = 0; i < 200 && !view.LabelPrintable && view.Problems.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    private static async Task Show(MainViewModel view, int quantity, string numbers = "", string code = "100001")
    {
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == code);
        view.Quantity = quantity.ToString(CultureInfo.InvariantCulture);
        view.Entries.Single(e => e.IsNumbers).Text = numbers;
        await Settle(view);
    }

    private static async Task Print(MainViewModel view)
    {
        Assert.True(view.PrintCommand.CanExecute(null), string.Join(Environment.NewLine, view.Problems));
        await view.PrintCommand.ExecuteAsync(null);
    }

    [Fact]
    public async Task EachLabelSaysWhichItIsAndEachPrintStartsAgainAtOne()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, _) = Start(temp);
        await Show(view, 3);
        await Print(view);
        Assert.Equal(["100001 Box 1 of 3", "100001 Box 2 of 3", "100001 Box 3 of 3"], printer.Sent);

        printer.Sent.Clear();
        await Show(view, 2, code: "100002");
        await Print(view);
        Assert.Equal(["100002 Box 1 of 2", "100002 Box 2 of 2"], printer.Sent);
    }

    /// <summary>A lost label is the seventh of twelve still, and which was lost only staff know.</summary>
    [Fact]
    public async Task ALostLabelIsPrintedAgainWithTheNumberItHad()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, _) = Start(temp);
        await Show(view, 12);
        await Print(view);
        printer.Sent.Clear();

        PrintedRow set = Assert.Single(await view.PrintedLabelsAsync());
        Assert.Equal(("12 x Roasted Salted Almonds, 8 oz", "Label numbers: 1-12 of 12"), (set.What, set.Details));
        Assert.True(view.PrintAgain(set));
        CounterEntry numbers = view.Entries.Single(e => e.IsNumbers);
        await Settle(view);
        Assert.False(view.PrintCommand.CanExecute(null)); // Not all twelve, nor 1 of 1.
        Assert.True(numbers.IsMissing);
        Assert.Contains("enter which of the 12", Assert.Single(view.Problems), StringComparison.Ordinal);
        Assert.Equal(NoticeKind.Waiting, view.NoteKind);

        view.TypeInto(numbers);
        view.KeyCommand.Execute("7");
        await Settle(view);
        await Print(view);
        Assert.Equal(["100001 Box 7 of 12"], printer.Sent);
        Assert.Equal(("1", string.Empty), (view.Quantity, numbers.Text)); // The next print is not another 7.

        PrintedRow one = (await view.PrintedLabelsAsync())[0];
        Assert.Equal(("1 x Roasted Salted Almonds, 8 oz", "Label numbers: 7 of 12"), (one.What, one.Details));
        Assert.True(view.PrintAgain(one));
        await Settle(view);
        await Print(view);
        Assert.Equal(["100001 Box 7 of 12", "100001 Box 7 of 12"], printer.Sent);
    }

    [Fact]
    public async Task APrinterThatStopsPartWaySaysHowFarItGotAndTheRestCanPrint()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, _) = Start(temp);
        printer.StopsAt = 3;
        await Show(view, 5);
        await Print(view);
        Assert.Equal("NOT PRINTED: out of labels. 2 of 5 had been sent: see which came out, and print the rest by Label numbers", view.StatusMessage);

        printer.StopsAt = int.MaxValue;
        await Show(view, 5, "3-5");
        await Print(view);
        Assert.Equal(["100001 Box 1 of 5", "100001 Box 2 of 5", "100001 Box 3 of 5", "100001 Box 4 of 5", "100001 Box 5 of 5"], printer.Sent);
    }

    [Theory]
    [InlineData("6", "there is no 6 of 5")]
    [InlineData("0", "say which to print")]
    [InlineData("4-2", "say which to print")]
    [InlineData("1,3", "say which to print")]
    public async Task ANumberThatIsNotInTheSetIsRefused(string typed, string why)
    {
        using var temp = new TempFolder();
        (MainViewModel view, _, _) = Start(temp);
        await Show(view, 5, typed);
        Assert.False(view.PrintCommand.CanExecute(null));
        Assert.Contains(view.Problems, p => p.Contains(why, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TwoSetsInARunStayTwoSetsAndSoDoesARunSavedOfThem()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, _) = Start(temp);
        await Show(view, 2);
        view.Tick(view.SelectedProduct!);
        view.AddAnother(view.Run[0]);
        view.Quantity = "2";
        view.AddAnother(view.Run[1]);
        view.Quantity = "9";
        view.Entries.Single(e => e.IsNumbers).Text = "4";
        Assert.Equal(["2 x Roasted Salted Almonds, 8 oz", "2 x Roasted Salted Almonds, 8 oz", "1 x Roasted Salted Almonds, 8 oz"], view.Run.Select(l => l.What));
        Assert.StartsWith("Print 5 labels", view.RunPrintText, StringComparison.Ordinal);
        view.RemoveFromRun(view.Run[2]);
        view.SaveRun("Boxes");
        await view.PrintRunAsync(view.RunRoll);
        string[] both = ["100001 Box 1 of 2", "100001 Box 2 of 2", "100001 Box 1 of 2", "100001 Box 2 of 2"];
        Assert.Equal(both, printer.Sent);

        printer.Sent.Clear();
        view.OpenRun(view.SavedRuns().Single().Run);
        Assert.DoesNotContain("Label numbers", view.Run[0].ToString(), StringComparison.Ordinal);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(both, printer.Sent);
    }

    /// <summary>Which was lost only staff can say, so with others ticked it waits in the run and does not print the whole set.</summary>
    [Fact]
    public async Task ASetPrintedAgainWithOthersTickedWaitsForWhichOfIt()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, _) = Start(temp);
        await Show(view, 3);
        await view.PrintCommand.ExecuteAsync(null);
        printer.Sent.Clear();
        view.Tick(view.VisibleProducts.Single(p => p.Code == "100002"));
        Assert.True(view.PrintAgain((await view.PrintedLabelsAsync())[0]));
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == "100002"); // Looked away from, it still waits.
        await view.PrintRunAsync(view.RunRoll);
        Assert.Empty(printer.Sent);
        Assert.Equal("Which of the set to print again is not entered", view.Run[1].Problem);

        Assert.True(view.ChangeInRun(view.Run[1]));
        view.Entries.Single(e => e.IsNumbers).Text = "2";
        await view.PrintRunAsync(view.RunRoll);
        Assert.Contains("100001 Box 2 of 3", printer.Sent);
        Assert.DoesNotContain("100001 Box 1 of 3", printer.Sent);
        Assert.False(view.HasRun, view.RunNote);
    }

    /// <summary>10 of 40 is wider than 9 of 40. All are tried first, so none prints where one would not fit.</summary>
    [Fact]
    public async Task NothingPrintsWhereALaterLabelOfTheSetWouldNotFit()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, TestStation station) = Start(temp);
        await Show(view, 40);
        LabelRenderer renderer = station.Session.Renderer!;
        TemplateSpec design = view.SelectedTemplate!;
        ZoneSpec zone = design.Zones.Single(z => z.Id == "date");
        zone.MinSize = zone.MaxSize;
        bool Fits(int number) => renderer.Render(station.Session.Station!, design, view.SelectedProduct!.Product, new DateTime(2026, 12, 26), rasterize: false, number: new LabelNumber(number, 40)).Printable;
        for (double inches = 1.6; Fits(10); inches -= 0.01)
        {
            zone.Width = Length.FromInches(inches);
        }

        Assert.True(Fits(1));
        await Print(view);
        Assert.Empty(printer.Sent);
        Assert.Contains("nothing was printed", view.StatusMessage, StringComparison.Ordinal);
    }
}
