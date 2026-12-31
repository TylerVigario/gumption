using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>The day the labels say their food was packed, chosen at the counter where the station allows it (D25).</summary>
public sealed class PackDayTests
{
    /// <summary>Noon, here, on Thursday 24 December 2026.</summary>
    private static readonly DateTime Thursday = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Local);

    /// <summary>The starter's station with its product label printing a best-by date, each product keeping 3 days.</summary>
    private static TestStation Station(TempFolder temp, int back, int ahead, string shelfLifeDays = "3")
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        string site = temp.File("site");
        Sites.Edit(Path.Combine(site, "designs", "templates", "product-4x6.json"), "Packed {packDate:MM/dd/yyyy}", "{packDate:MM/dd/yy} {bestBy:MM/dd/yy}");
        string products = Path.Combine(site, "sample", "products.csv");
        string[] lines = File.ReadAllLines(products);
        File.WriteAllLines(products, [lines[0] + ",shelfLifeDays", .. lines.Skip(1).Select(l => $"{l},{shelfLifeDays}")]);

        string file = Path.Combine(site, "stations", "station.json");
        Allow(file, "\"template\": \"product-4x6\",", back, ahead);
        station.Clock.Now = Thursday;
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        Assert.False(station.View.NeedsSetup, string.Join(Environment.NewLine, station.View.SetupGaps));
        return station;
    }

    private static void Allow(string file, string after, int back, int ahead) =>
        Sites.Edit(file, after, $"{after} \"packDaysBack\": {back}, \"packDaysAhead\": {ahead},");

    private static async Task Settled(MainViewModel view)
    {
        // The preview is drawn away from the screen; Print waits for it.
        for (int i = 0; i < 200 && !view.LabelPrintable && view.Problems.Count == 0; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
    }

    private static async Task Choose(MainViewModel view, int fromToday)
    {
        view.SelectedPackDay = view.PackDays.Single(d => d.FromToday == fromToday);
        await Settled(view);
    }

    private static string[] Log(TestStation station) =>
        File.ReadAllLines(station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!));

    [Fact]
    public async Task ALabelIsDatedTodayWhereTheStationAllowsNoOther()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, 0, 0);
        MainViewModel view = station.View;
        Assert.False(view.AsksPackDay);
        Assert.Equal("Packed today, Dec 24", Assert.Single(view.PackDays).ToString());
        Assert.False(view.PackDayIsNotToday);

        view.SelectedProduct = view.VisibleProducts[0];
        await Settled(view);
        await view.PrintCommand.ExecuteAsync(null);
        Assert.DoesNotContain("packed", view.StatusMessage, StringComparison.Ordinal);
        Assert.EndsWith(",site,packed,entered,bestby,price,size", Log(station)[0], StringComparison.Ordinal);
        Assert.EndsWith(",2026-12-24,,2026-12-27,7.99,8 oz", Log(station)[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADayChosenStaysForTheBatchAndIsSaidAndLogged()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, 3, 1);
        MainViewModel view = station.View;
        Assert.True(view.AsksPackDay);
        Assert.Equal(
            ["Packed Mon, Dec 21", "Packed Tue, Dec 22", "Packed yesterday, Dec 23", "Packed today, Dec 24", "Packed tomorrow, Dec 25"],
            view.PackDays.Select(d => d.ToString()));

        view.SelectedProduct = view.VisibleProducts[0];
        await Choose(view, -1);
        Assert.True(view.PackDayIsNotToday);
        Assert.Equal("Packed yesterday, Dec 23", view.PackDayNote);
        await view.PrintCommand.ExecuteAsync(null);
        Assert.StartsWith($"{view.SelectedProduct!.NameAndSize}, packed Wed, Dec 23: ", view.StatusMessage, StringComparison.Ordinal);
        Assert.EndsWith(",2026-12-23,,2026-12-26,7.99,8 oz", Log(station)[^1], StringComparison.Ordinal);

        // The next product of the batch, and a list read again in the middle of it.
        view.SelectedProduct = view.VisibleProducts[1];
        Assert.Equal(-1, view.SelectedPackDay!.FromToday);
        view.ReloadCommand.ExecuteAndWait();
        Assert.Equal(-1, view.SelectedPackDay!.FromToday);
        Assert.True(view.PackDayIsNotToday);

        await Choose(view, 0);
        Assert.False(view.PackDayIsNotToday);
        Assert.Empty(view.PackDayNote);
    }

    /// <summary>A day chosen for last night's batch is not on the first labels of the morning, and nothing prints unlike what is shown.</summary>
    [Fact]
    public async Task TheDayTurningDatesLabelsTodayAgainAndSaysSo()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, 2, 1);
        MainViewModel view = station.View;
        view.SelectedProduct = view.VisibleProducts[0];
        await Choose(view, -1);

        station.Clock.Now = station.Clock.Now.AddDays(1);
        await view.PrintCommand.ExecuteAsync(null);
        Assert.Equal(
            "NOT PRINTED: it is a new day, so labels are dated today, Fri, Dec 25, and no longer Wed, Dec 23. Check the label, and press Print again",
            view.StatusMessage);
        Assert.False(File.Exists(station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!)));
        Assert.Equal("Packed today, Dec 25", view.SelectedPackDay!.ToString());
        Assert.False(view.PackDayIsNotToday);

        await Settled(view);
        await view.PrintCommand.ExecuteAsync(null);
        Assert.EndsWith(",2026-12-25,,2026-12-28,7.99,8 oz", Log(station)[^1], StringComparison.Ordinal);

        // Tomorrow, once it comes, is the same day the labels said: nothing to stop for.
        await Choose(view, 1);
        station.Clock.Now = station.Clock.Now.AddDays(1);
        Assert.True(view.CheckDay());
        Assert.Equal("Packed today, Dec 26", view.SelectedPackDay!.ToString());
    }

    /// <summary>With no day chosen, a station left on overnight shows the new day, and prints it without a second press.</summary>
    [Fact]
    public async Task AStationLeftOnOvernightShowsTheNewDay()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, 0, 0);
        MainViewModel view = station.View;
        view.SelectedProduct = view.VisibleProducts[0];
        await Settled(view);
        object? before = view.Preview;

        station.Clock.Now = station.Clock.Now.AddDays(1);
        Assert.True(view.CheckDay());
        Assert.Equal("Packed today, Dec 25", view.SelectedPackDay!.ToString());
        await Settled(view);
        Assert.NotSame(before, view.Preview);
        await view.PrintCommand.ExecuteAsync(null);
        Assert.EndsWith(",2026-12-25,,2026-12-28,7.99,8 oz", Log(station)[^1], StringComparison.Ordinal);
    }

    [Fact]
    public async Task ALabelWhoseBestByDateHasPassedIsNotPrinted()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, 5, 0);
        MainViewModel view = station.View;
        view.SelectedProduct = view.VisibleProducts[0];

        // Three days' keeping: packed the 21st, it is best by today; packed the 20th, by yesterday.
        await Choose(view, -3);
        Assert.True(view.LabelPrintable, string.Join(Environment.NewLine, view.Problems));
        view.SelectedPackDay = view.PackDays.Single(d => d.FromToday == -4);
        await Settled(view);
        Assert.False(view.LabelPrintable);
        Assert.Equal("date: packed that day, its best-by date, Dec 23, 2026, has passed", Assert.Single(view.Problems));
        Assert.Equal(NoticeKind.Problem, view.NoteKind);
        Assert.False(view.PrintCommand.CanExecute(null));
    }

    [Fact]
    public void DaysAcrossANewYearSayTheirYear()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, 0, 8);
        Assert.Equal("Packed today, Dec 24, 2026", station.View.PackDays[0].ToString());
        Assert.Equal("Packed Fri, Jan 1, 2027", station.View.PackDays[^1].ToString());
    }

    [Fact]
    public async Task StationsSetsTheDaysOnLabelsAndRefusesWhatIsNotANumberOfThem()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp, 0, 0);
        DesignerViewModel design = station.Design();
        design.Start(null);
        Assert.Equal(("0", "0"), (design.PackDaysBack, design.PackDaysAhead));

        design.PackDaysBack = "two";
        Assert.Equal("\"two\" is not a number of days from 0 to 365.", design.PackDaysNote);
        Assert.Equal("0", design.PackDaysBack);
        design.PackDaysBack = "2";
        design.PackDaysAhead = "1";
        Assert.Empty(design.PackDaysNote);
        Assert.EndsWith(", changed", design.Sections[(int)StationSection.Labels].ToString(), StringComparison.Ordinal);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);

        station.View.ReloadCommand.ExecuteAndWait();
        Assert.Equal(4, station.View.PackDays.Count);
        Assert.True(station.View.AsksPackDay);

        // None is what a station has unless set, so none is not written: a Gumption from
        // before the setting would warn of it.
        design.PackDaysBack = "";
        design.PackDaysAhead = "0";
        Assert.Equal("0", design.PackDaysBack);
        await design.SaveCommand.ExecuteAsync(null);
        Assert.False(design.IsDirty, design.Status);
        Assert.DoesNotContain("packDays", File.ReadAllText(Path.Combine(temp.File("site"), "stations", "station.json")), StringComparison.Ordinal);
    }
}
