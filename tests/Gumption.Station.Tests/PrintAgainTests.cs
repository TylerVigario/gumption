using Gumption.Fields;
using Gumption.Printing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Printing a label again from the print log (D27).</summary>
public sealed class PrintAgainTests
{
    private const string Header = "time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price";

    private static TestStation Station(TempFolder temp, string text = "{packDate:MM/dd/yy} Lot {ask:Lot code}", int back = 2, string? shelfLifeDays = null)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        Sites.Edit(Path.Combine(temp.File("site"), "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", text);
        Sites.Edit(Path.Combine(temp.File("site"), "stations", "station.json"), "\"template\": \"product-4x6\",", $"\"template\": \"product-4x6\", \"packDaysBack\": {back},");
        if (shelfLifeDays is not null)
        {
            string products = Path.Combine(temp.File("site"), "sample", "products.csv");
            string[] lines = File.ReadAllLines(products);
            File.WriteAllLines(products, [lines[0] + ",shelfLifeDays", .. lines.Skip(1).Select(l => $"{l},{shelfLifeDays}")]);
        }

        station.Clock.Now = new DateTime(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return station;
    }

    private static string LogPath(TestStation station) => station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!);

    private static void Write(TestStation station, params string[] rows)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath(station))!);
        File.WriteAllLines(LogPath(station), [Header, .. rows]);
    }

    private static async Task Settled(MainViewModel view)
    {
        for (int i = 0; i < 200 && !view.LabelPrintable && view.Problems.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task YesterdaysLabelIsFilledInWithItsDayAndLotAndPrintsTheSame()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        MainViewModel view = station.View;
        view.SelectedProduct = view.VisibleProducts[1];
        view.SelectedPackDay = view.PackDays.Single(d => d.FromToday == -1);
        view.Entries[0].Text = "A17";
        view.Quantity = "3";
        await Settled(view);
        await view.PrintCommand.ExecuteAsync(null);
        string first = File.ReadAllLines(LogPath(station))[^1];

        // On to other work, and a search that leaves the product out.
        view.SelectedProduct = view.VisibleProducts[0];
        view.SelectedPackDay = view.PackDays.Single(d => d.IsToday);
        view.SearchText = view.VisibleProducts[0].Code;

        PrintedRow row = Assert.Single(await view.PrintedLabelsAsync());
        Assert.True(row.CanPrintAgain, row.Problem);
        Assert.StartsWith("3 x ", row.What, StringComparison.Ordinal);
        Assert.Equal("Packed Wed, Dec 23, 2026; Lot code: A17", row.Details);
        Assert.True(view.PrintAgain(row));
        Assert.Equal((row.Label.Code, -1, "A17", "1"), (view.SelectedProduct!.Code, view.SelectedPackDay!.FromToday, view.Entries[0].Text, view.Quantity));
        Assert.Contains("then press Print", view.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(2, File.ReadAllLines(LogPath(station)).Length); // Nothing printed by choosing it.

        await Settled(view);
        await view.PrintCommand.ExecuteAsync(null);
        string again = File.ReadAllLines(LogPath(station))[^1];
        Assert.Equal(first.Split(',')[^4..], again.Split(',')[^4..]);
        Assert.Equal(first.Split(',')[1..5], again.Split(',')[1..5]);
    }

    [Fact]
    public async Task ALabelThatWouldNotBeTheSameIsListedAndNotOffered()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        string code = station.View.VisibleProducts[0].Code;
        Write(station,
            $"2026-12-20T09:00:00,station,{code},Old,product-4x6,1,true,ok,,2026-12-20,Lot code: A",
            $"2026-12-23T09:00:00,station,{code},Gone design,no-such,1,true,ok,,2026-12-23,",
            "2026-12-24T09:00:00,station,999999,Gone product,product-4x6,1,true,ok,,2026-12-24,");
        IReadOnlyList<PrintedRow> rows = await station.View.PrintedLabelsAsync();
        Assert.Equal(["Gone product", "Gone design", "Old"], rows.Select(r => r.Label.Name));
        Assert.Equal(
            ["No longer in the product list", "Its design is no longer here", "That day is outside the pack dates Stations lets staff choose"],
            rows.Select(r => r.Problem));
        Assert.False(station.View.PrintAgain(rows[2]));
        Assert.Null(station.View.SelectedProduct);
    }

    /// <summary>
    /// The best-by date is worked out from today's shelf life. A longer one since would put a
    /// later date on the same food; a shorter one, or the same, may print.
    /// </summary>
    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(1, true)]
    public async Task ABestByDateLaterThanTheFirstLabelsIsNotOffered(int firstLaterByDays, bool offered)
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "BEST if Used by {bestBy:MM/dd/yy}", shelfLifeDays: "30");
        DateOnly now = new(2027, 1, 22); // 30 days from Dec 23.
        Write(station, $"2026-12-23T09:00:00,station,{station.View.VisibleProducts[0].Code},Food,product-4x6,1,true,ok,,2026-12-23,,{now.AddDays(firstLaterByDays):yyyy-MM-dd}");
        PrintedRow row = Assert.Single(await station.View.PrintedLabelsAsync());
        Assert.Equal(offered, row.CanPrintAgain);
        Assert.Equal(offered, station.View.PrintAgain(row));
        Assert.Equal(!offered, row.Problem?.StartsWith("Its best-by date would now be ", StringComparison.Ordinal) ?? false);
    }

    /// <summary>A design that prints no day has none to keep.</summary>
    [Fact]
    public async Task AnOldLabelWithNoDayOnItMayBePrintedAgain()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, "Fresh", back: 0);
        Write(station, $"2026-11-02T09:00:00,station,{station.View.VisibleProducts[0].Code},Old,product-4x6,1,true,ok,,2026-11-02,");
        PrintedRow row = Assert.Single(await station.View.PrintedLabelsAsync());
        Assert.Equal((true, string.Empty), (row.CanPrintAgain, row.Details));
        Assert.True(station.View.PrintAgain(row));
        Assert.True(station.View.SelectedPackDay!.IsToday);
    }

    [Fact]
    public async Task ALogFromBeforeEnteredValuesLeavesTheLabelWaitingForThem()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath(station))!);
        File.WriteAllLines(LogPath(station), ["time,station,code,name,template,quantity,ok,message", $"2026-12-23T09:00:00,station,{station.View.VisibleProducts[0].Code},Old,product-4x6,1,true,ok"]);
        PrintedRow row = Assert.Single(await station.View.PrintedLabelsAsync());
        Assert.True(station.View.PrintAgain(row));
        Assert.Equal(-1, station.View.SelectedPackDay!.FromToday);
        await Settled(station.View);
        Assert.False(station.View.LabelPrintable);
        Assert.True(station.View.Entries[0].IsMissing);
    }

    [Fact]
    public void TheLogsEndIsReadForThisStationsOwnLabels()
    {
        using var temp = new TempFolder();
        string path = temp.File("prints.csv");
        Assert.Empty(new PrintLog(path).Recent("north", 10));
        IEnumerable<string> rows = Enumerable.Range(0, 3000).Select(i => $"2026-12-01T09:00:00,{(i % 2 == 0 ? "north" : "south")},{i},\"Name, {i}\",t,1,true,ok,,2026-12-01,");
        File.WriteAllLines(path,
        [
            Header, .. rows,
            "2026-12-02T09:00:00,north,1,Failed,t,1,false,jam,,2026-12-02,",
            $"2026-12-02T09:00:00,north,1,Test,t,1,true,{PrintLog.DesignTest}: ok,,2026-12-02,",
            "not a row",
        ]);

        // From the middle of a row: the part of one is passed over, and the header still names the columns.
        IReadOnlyList<PrintedLabel> few = new PrintLog(path).Recent("NORTH", 200, tail: 1000);
        Assert.InRange(few.Count, 5, 15);
        Assert.Equal(("2998", "Name, 2998"), (few[0].Code, few[0].Name));
        Assert.Equal(200, new PrintLog(path).Recent("north", 200).Count);
    }

    [Theory]
    [InlineData("A17", "2")]
    [InlineData("A; B: C, \"D\"", "")]
    [InlineData("", "2")]
    public void WhatWasEnteredIsReadBackAsItWas(string lot, string shift)
    {
        CounterQuestion[] questions = [new("Lot code", true), new("Shift", false)];
        string written = CounterQuestions.Written(new Dictionary<string, string> { ["Lot code"] = lot, ["Shift"] = shift });
        IReadOnlyDictionary<string, string> read = CounterQuestions.Read(written, questions);
        Assert.Equal((lot, shift), (read.GetValueOrDefault("lot code", ""), read.GetValueOrDefault("Shift", "")));
    }
}
