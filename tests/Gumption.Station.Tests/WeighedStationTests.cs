using System.Globalization;
using Gumption.Configuration;
using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Labelling packages weighed as they are packed, at the station (D30).</summary>
public sealed class WeighedStationTests
{
    /// <summary>A printer that keeps what it was sent, and refuses when told to.</summary>
    private sealed class Printer : ILabelSink
    {
        public List<string> Sent { get; } = [];

        public List<string> Barcodes { get; } = [];

        public bool Refuses { get; set; }

        public string Description => "a printer";

        public bool IsLive => true;

        public PrintOutcome Print(LabelRender label, int quantity)
        {
            if (Refuses)
            {
                return new PrintOutcome(false, "out of labels");
            }

            Barcodes.AddRange(label.Zones.Where(z => z.Type == ZoneType.Barcode).Select(z => z.Text!));
            Sent.Add($"{label.Product.Code} x{quantity} {label.Answers!["Net weight (lb)"]}");
            return new PrintOutcome(true, "sent");
        }
    }

    private static (MainViewModel View, Printer Printer, TestStation Station) Start(TempFolder temp)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        string site = temp.File("site");
        File.WriteAllText(Path.Combine(site, "sample", "products.csv"), """
            itemNumber,name,price,uom,fixedWeight,ingredients,allergens,weighed,pricePer
            200001,Sample Cheddar,5.99,FW,,"Milk, salt.",Contains: Milk.,yes,lb
            200002,Sample Almonds,7.99,FW,8,Almonds.,Contains: Tree Nuts (Almonds).,,
            """);
        string design = Path.Combine(site, "designs", "templates", "product-4x6.json");
        Sites.Edit(design, "{netQuantity:upper grams}", "{netQuantity:upper lb-decimal no-man-wt grams}");
        Sites.Edit(design, "\"${price:0.00}\"", "\"${totalPrice}\"");
        Sites.Edit(design, "Packed {packDate:MM/dd/yyyy}", "{packDate:MM/dd/yy} {ask:Lot code (optional)}");
        station.Clock.Now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        var printer = new Printer();
        station.Session.Sink = printer;
        return (station.View, printer, station);
    }

    private static async Task Weigh(MainViewModel view, string weight)
    {
        view.Entries[0].Text = weight;
        await Settled(view);
    }

    private static async Task Settled(MainViewModel view)
    {
        for (int i = 0; i < 200 && !view.LabelPrintable && view.Problems.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task EachPackageIsWeighedForItsOwnLabel()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, TestStation station) = Start(temp);
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == "200001");
        await Settled(view);
        Assert.Equal(["Net weight (lb)", "Lot code (optional)"], view.Entries.Select(e => e.Label));
        Assert.True(view.Entries[0].IsMissing);
        Assert.False(view.PrintCommand.CanExecute(null));

        // Said once, though the weight, the total and the barcode all wait for it, and not as a fault (D63).
        Assert.Equal((NoticeKind.Waiting, "Not ready to print: Net weight (lb) is not entered"), (view.NoteKind, view.NoteText));

        // Not yet as the scale shows it: still marked, and nothing prints.
        await Weigh(view, "153");
        Assert.True(view.Entries[0].IsMissing);
        Assert.False(view.PrintCommand.CanExecute(null));
        for (int i = 0; i < 200 && !view.NoteText.Contains("\"153\"", StringComparison.Ordinal); i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        Assert.Equal(NoticeKind.Waiting, view.NoteKind);
        Assert.StartsWith("Not ready to print: Net weight (lb): enter \"153\" as the scale shows it", view.NoteText, StringComparison.Ordinal);

        view.Entries[1].Text = "A17";
        await Weigh(view, "1.53");
        Assert.False(view.Entries[0].IsMissing);
        Assert.True(view.PrintCommand.CanExecute(null), string.Join(Environment.NewLine, view.Problems));

        // One label for one package, whatever is keyed.
        view.IncrementCommand.Execute(null);
        Assert.Equal("1", view.Quantity);

        // One that did not print keeps its weight, to try again.
        printer.Refuses = true;
        await view.PrintCommand.ExecuteAsync(null);
        Assert.Equal("1.53", view.Entries[0].Text);
        printer.Refuses = false;
        await Settled(view);
        await view.PrintCommand.ExecuteAsync(null);
        Assert.Equal(["200001 x1 1.53"], printer.Sent);
        Assert.Equal("Sample Cheddar, by weight: sent. Weigh the next package", view.StatusMessage);

        // The next package has a weight of its own, and the same lot.
        await Settled(view);
        Assert.Equal(["", "A17"], view.Entries.Select(e => e.Text));
        Assert.False(view.PrintCommand.CanExecute(null));
        string log = station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!);
        Assert.Contains("Net weight (lb): 1.53; Lot code: A17", File.ReadAllLines(log)[^1], StringComparison.Ordinal);

        // Printed again, it is that package's label.
        PrintedRow last = (await view.PrintedLabelsAsync())[0];
        Assert.True(view.PrintAgain(last), view.StatusMessage);
        await Settled(view);
        Assert.Equal(["1.53", "A17"], view.Entries.Select(e => e.Text));
        Assert.True(view.LabelPrintable);
    }

    [Fact]
    public void TheNumberPadTypesTheWeight()
    {
        using var temp = new TempFolder();
        (MainViewModel view, _, _) = Start(temp);
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == "200001");
        CounterEntry weight = view.Entries[0];
        string Press(params string[] digits)
        {
            foreach (string digit in digits)
            {
                view.DigitCommand.Execute(digit);
            }

            return weight.Text;
        }

        Assert.Empty(Press("0"));
        Assert.Equal("0.05", Press("5"));
        Assert.Equal("0.53", Press("3"));
        Assert.Equal("5.30", Press("0"));
        view.BackspaceCommand.Execute(null);
        Assert.Equal("0.53", weight.Text);
        Assert.Equal("531.23", Press("1", "2", "3"));
        Assert.Equal("531.23", Press("4")); // More than any weight it takes.
        view.ClearQuantityCommand.Execute(null);
        Assert.Empty(weight.Text);
        Assert.Equal("1", view.Quantity);

        // Any other product's pad types its quantity.
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == "200002");
        view.DigitCommand.Execute("2");
        Assert.Equal("2", view.Quantity);
    }

    [Fact]
    public async Task ThePriceInTheBarcodeIsThePackages()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, TestStation station) = Start(temp);
        string design = Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json");
        Sites.Edit(design, "\"text\": \"{itemNumber}\",\r\n      \"symbology\": \"code128\"", "\"text\": \"{itemNumber}{barcodePrice:check 4}\", \"symbology\": \"upcA\"");
        view.Initialize();
        Assert.False(view.HasLoadErrors, string.Join(Environment.NewLine, view.LoadErrors));
        station.Session.Sink = printer;
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == "200001");

        await Weigh(view, "1.53");
        Assert.True(view.LabelPrintable, string.Join("; ", view.Problems));
        await view.PrintCommand.ExecuteAsync(null);
        Assert.Equal(["20000110916"], printer.Barcodes); // 200001, the check digit of 0916, and $9.16

        // 17.00 lb at $5.99 is $101.83, a digit more than the barcode has.
        await Weigh(view, "17.00");
        Assert.False(view.LabelPrintable);
        Assert.Contains(view.Problems, p => p.Contains("$101.83 does not fit the 4 digits", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AProductNotWeighedIsAskedForNone()
    {
        using var temp = new TempFolder();
        (MainViewModel view, _, _) = Start(temp);
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == "200002");
        await Settled(view);
        Assert.Equal(["Lot code (optional)"], view.Entries.Select(e => e.Label));
        view.Quantity = 12.ToString(CultureInfo.InvariantCulture);
        Assert.True(view.PrintCommand.CanExecute(null), string.Join(Environment.NewLine, view.Problems));

        // Its twelve do not carry to a package that prints one at a time.
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == "200001");
        Assert.Equal("1", view.Quantity);
    }

    [Fact]
    public async Task InARunTwoOfOneWeightAreTwoPackages()
    {
        using var temp = new TempFolder();
        (MainViewModel view, Printer printer, _) = Start(temp);
        view.Tick(view.VisibleProducts.Single(p => p.Code == "200001"));
        foreach (string weight in new[] { "1.53", "1.53", "0.98" })
        {
            if (view.Run[^1].Entered.Length > 0)
            {
                Assert.True(view.AddAnother(view.Run[^1]));
                Assert.Empty(view.Entries.Single(e => e.IsWeight).Text);
            }

            await Weigh(view, weight);
            Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
        }

        Assert.Equal(3, view.Run.Count);
        Assert.All(view.Run, l => Assert.Equal(1, l.Quantity));
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(["200001 x1 1.53", "200001 x1 1.53", "200001 x1 0.98"], printer.Sent);
        Assert.Empty(view.Run);
    }
}
