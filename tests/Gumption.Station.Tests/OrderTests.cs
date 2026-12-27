using Gumption.Printing;
using Gumption.Rendering;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Orders left by another program, opened into the run (D42).</summary>
public sealed class OrderTests
{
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

            Sent.Add($"{label.Product.Code} x{quantity} {label.Template.Id}");
            return new PrintOutcome(true, "sent");
        }
    }

    private static (TestStation Station, Printer Printer, string Orders) Start(TempFolder temp)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", "{packDate:MM/dd/yy} {ask:Lot code (optional)}");
        Sites.Edit(Path.Combine(temp.File("site"), "stations", "station.json"), "\"template\": \"product-4x6\",", "\"template\": \"product-4x6\", \"orders\": { \"folder\": \"orders\" },");
        string orders = temp.File("site/orders");
        Directory.CreateDirectory(orders);
        station.Clock.Now = new DateTime(2026, 12, 26, 12, 0, 0, DateTimeKind.Local);
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        var printer = new Printer();
        station.Session.Sink = printer;
        return (station, printer, orders);
    }

    [Fact]
    public async Task AnOrderWaitsUntilItIsOpenedAndLeavesOnceItHasPrinted()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer, string orders) = Start(temp);
        MainViewModel view = station.View;
        await view.CheckOrdersAsync();
        Assert.True(view.TakesOrders);
        File.WriteAllText(Path.Combine(orders, "monday.csv"), "item,quantity,design,lot code\n100001,12,,A17\n100002,3,shelf-2x1,\n");
        for (int i = 0; i < 200 && !view.HasOrders; i++)
        {
            await view.CheckOrdersAsync();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Equal("Orders: 1", view.OrdersText);
        OrderListRow row = Assert.Single(await view.OrdersAsync());
        Assert.StartsWith("monday.csv. 2 products, 15 labels. Written ", row.ToString(), StringComparison.Ordinal);

        Assert.Null(await view.OpenOrderAsync(row.Name));
        Assert.Empty(printer.Sent);
        Assert.Contains("Lot code: A17; Order monday.csv", view.Run[0].Details, StringComparison.Ordinal);
        Assert.Equal("monday.csv is in the run already.", await view.OpenOrderAsync(row.Name));

        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal("1 product of it printed already", Assert.Single(await view.OrdersAsync()).Details.Split("; ")[1]);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(["100001 x12 product-4x6", "100002 x3 shelf-2x1"], printer.Sent);
        Assert.Empty(await view.OrdersAsync());
        Assert.False(view.HasOrders);
        Assert.True(File.Exists(Path.Combine(orders, "done", "monday.csv")));
    }

    /// <summary>A run that stopped, and Gumption closed: what printed does not print again.</summary>
    [Fact]
    public async Task WhatPrintedOfAnOrderIsNotOpenedAgain()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer, string orders) = Start(temp);
        MainViewModel view = station.View;
        File.WriteAllText(Path.Combine(orders, "a.csv"), "item,quantity\n100001,1\n100002,2\n");
        Assert.Null(await view.OpenOrderAsync("a.csv"));
        printer.Refuses = "100002";
        await view.PrintRunAsync(view.RunRoll);
        view.EndRun();

        Assert.Null(await view.OpenOrderAsync("a.csv"));
        Assert.Equal("100002", Assert.Single(view.Run).Code);
    }

    /// <summary>Changing a label is how a lot is entered, so it is still the order's when it is added again.</summary>
    [Fact]
    public async Task ALabelChangedIsStillTheOrders()
    {
        using var temp = new TempFolder();
        (TestStation station, Printer printer, string orders) = Start(temp);
        MainViewModel view = station.View;
        File.WriteAllText(Path.Combine(orders, "a.csv"), "item,quantity\n100001,4\n");
        Assert.Null(await view.OpenOrderAsync("a.csv"));
        Assert.True(view.ChangeInRun(view.Run[0]));
        Assert.StartsWith("a.csv is in the run already", await view.OpenOrderAsync("a.csv"), StringComparison.Ordinal);
        view.Entries[0].Text = "B2";
        for (int i = 0; i < 200 && !view.LabelPrintable; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        view.AddToRunCommand.Execute(null);
        Assert.Contains("Lot code: B2", Assert.Single(view.Run).Details, StringComparison.Ordinal);
        await view.PrintRunAsync(view.RunRoll);
        Assert.Equal(["100001 x4 product-4x6"], printer.Sent);
        Assert.Empty(await view.OrdersAsync());
    }

    [Fact]
    public async Task WhatCannotBeMadeIsSaidAndKeepsTheOrderUntilItIsPutAway()
    {
        using var temp = new TempFolder();
        (TestStation station, _, string orders) = Start(temp);
        MainViewModel view = station.View;
        File.WriteAllText(Path.Combine(orders, "a.csv"), "item,quantity,design\n100001,1,\n999,2,\n100002,1,Nope\n100002,many,\n");
        Assert.Null(await view.OpenOrderAsync("a.csv"));
        Assert.StartsWith("LEFT OUT of a.csv: 999 (not in the product list), Trail Mix (no design is called \"Nope\"), Trail Mix (\"many\" is not a number of labels). ", view.RunNote, StringComparison.Ordinal);
        await view.PrintRunAsync(view.RunRoll);

        OrderListRow row = Assert.Single(await view.OrdersAsync());
        Assert.StartsWith("Nothing in it can print. LEFT OUT", await view.OpenOrderAsync("a.csv"), StringComparison.Ordinal);
        await view.PutAwayOrderAsync(row);
        Assert.Empty(await view.OrdersAsync());
    }

    [Fact]
    public async Task AFolderThatCannotBeReadIsSaidInTheHeader()
    {
        using var temp = new TempFolder();
        (TestStation station, _, string orders) = Start(temp);
        MainViewModel view = station.View;
        Directory.Delete(orders);
        for (int i = 0; i < 200 && !view.HasOrders; i++)
        {
            await view.CheckOrdersAsync();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Equal("Orders: not read", view.OrdersText);
    }
}
