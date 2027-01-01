using Gumption.Configuration;
using Gumption.Printing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>Shelf tags whose price has changed (D29).</summary>
public sealed class TagTests
{
    private static TestStation Station(TempFolder temp)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        station.View.Initialize();
        Assert.False(station.View.HasLoadErrors, string.Join(Environment.NewLine, station.View.LoadErrors));
        return station;
    }

    private static TemplateSpec Tag(TestStation station) => Assert.Single(station.View.TagDesigns);

    private static void Price(TestStation station, TempFolder temp, string from, string to)
    {
        Sites.Edit(Path.Combine(temp.File("site"), "sample", "products.csv"), from, to);
        station.View.ReloadCommand.ExecuteAndWait();
    }

    private static string LogPath(TestStation station) => station.Session.Config!.ResolveRuntimePath(station.Session.Station!.PrintLog!);

    /// <summary>The starter's tag prints a price; its product labels print the day packed as well, so they are not tags.</summary>
    [Fact]
    public void ATagPrintsAPriceAndNoDay()
    {
        using var temp = new TempFolder();
        Assert.Equal("shelf-2x1", Tag(Station(temp)).Id);
    }

    [Fact]
    public async Task ATagWhosePriceChangedGoesInARunAndIsRightOncePrinted()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        MainViewModel view = station.View;
        TagCheck check = await view.CheckTagsAsync(Tag(station));
        Assert.Empty(check.Changed);
        Assert.Equal(4, check.Unknown.Count);

        // Two facings of one, by printing them; the rest by staff's word.
        view.Tick(view.VisibleProducts.Single(p => p.Code == "100002"));
        view.SelectedTemplate = Tag(station);
        view.Quantity = "2";
        for (int i = 0; i < 200 && !view.LabelPrintable; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        await view.PrintRunAsync(view.RunRoll);
        check = await view.CheckTagsAsync(Tag(station));
        Assert.Equal(3, check.Unknown.Count);
        view.CountTagsOnShelf(Tag(station), check.Unknown);
        check = await view.CheckTagsAsync(Tag(station));
        Assert.Empty(check.Changed);
        Assert.Empty(check.Unknown);
        Assert.Single(await view.PrintedLabelsAsync()); // Counted, not printed.

        // The same price written another way is the same price.
        Price(station, temp, ",6.49,", ",6.4900,");
        Assert.Empty((await view.CheckTagsAsync(Tag(station))).Changed);

        Price(station, temp, ",6.4900,", ",6.99,");
        Price(station, temp, ",24.99,", ",22.5,");
        check = await view.CheckTagsAsync(Tag(station));
        Assert.Equal(["Trail Mix, 10 oz: $6.49 is now $6.99", "Gift Box: $24.99 is now $22.50"], check.Changed.Select(t => $"{t.Name}: {t.Prices}"));

        view.AddTagsToRun(Tag(station), check.Changed);
        view.AddTagsToRun(Tag(station), check.Changed); // Pressed twice, added once.
        Assert.Equal(["2 x Trail Mix, 10 oz", "1 x Gift Box"], view.Run.Select(l => l.What));
        await view.PrintRunAsync(view.RunRoll);
        Assert.False(view.HasRun, view.RunNote);
        check = await view.CheckTagsAsync(Tag(station));
        Assert.Empty(check.Changed);
        Assert.Empty(check.Unknown);
    }

    /// <summary>A price changed at the register a moment ago is found, though a check begun before the change is still under way.</summary>
    [Fact]
    public async Task TheListIsReadAgainBeforePricesAreCompared()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        station.View.CountTagsOnShelf(Tag(station), station.Session.Products);
        string list = Path.Combine(temp.File("site"), "sample", "products.csv");

        // The check has read the list, and is held there while the price is changed. Changed any
        // sooner, the file may still be being read, and Windows refuses the write.
        using var goOn = new ManualResetEventSlim();
        var listRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        station.Clock.WhenNextAsked(() =>
        {
            listRead.SetResult();
            goOn.Wait(TimeSpan.FromSeconds(30));
        });
        Task check = station.View.CheckSourcesAsync();
        await listRead.Task.WaitAsync(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken);
        Sites.Edit(list, ",6.49,", ",6.99,");
        File.SetLastWriteTime(list, new DateTime(2026, 12, 3, 23, 5, 0, DateTimeKind.Local));
        Task<ListRead> asked = station.View.ReadListAsync();
        Assert.False(check.IsCompleted);
        Assert.False(asked.IsCompleted); // It waits for the check, which has the old price.
        goOn.Set();
        ListRead read = await asked;
        Assert.True(check.IsCompleted);
        Assert.True(read.Current, read.Text);
        Assert.Equal("Prices are as the product list has them now. Its file was written Thu, Dec 3, 2026 at 11:05 PM.", read.Text);
        Assert.Equal("$6.49 is now $6.99", Assert.Single((await station.View.CheckTagsAsync(Tag(station))).Changed).Prices);
    }

    [Fact]
    public async Task PricesThatAreNotOfNowSaySo()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        string list = Path.Combine(temp.File("site"), "sample", "products.csv");
        station.Clock.Now = new DateTime(2026, 12, 24, 14, 5, 0, DateTimeKind.Local);
        Assert.True((await station.View.ReadListAsync()).Current);

        // Not read in the middle of a print, which a list read again could change.
        station.Clock.Now = station.Clock.Now.AddMinutes(20);
        station.View.IsBusy = true;
        ListRead read = await station.View.ReadListAsync();
        Assert.False(read.Current);
        Assert.Equal("Labels are printing, so the product list was not read again. These are its prices from today at 2:05 PM: one changed since is not listed.", read.Text);
        station.View.IsBusy = false;

        // The register is away: its last prices, dated.
        File.Move(list, list + ".away");
        station.Clock.Now = station.Clock.Now.AddDays(2);
        read = await station.View.ReadListAsync();
        Assert.False(read.Current);
        Assert.Equal("The product list cannot be read now. These are its prices from Thu, Dec 24, 2026 at 2:05 PM: one changed since is not listed.", read.Text);
        Assert.True(station.View.IsReady);

        // Still away the next time it is opened.
        Assert.Equal(read, await station.View.ReadListAsync());

        // Past the station's limit those prices are still dated, and no tag prints from them.
        station.Clock.Now = station.Clock.Now.AddDays(8);
        read = await station.View.ReadListAsync();
        Assert.Contains("These are its prices from Thu, Dec 24, 2026", read.Text, StringComparison.Ordinal);
        station.View.AddTagsToRun(Tag(station), [new TagRow(station.View.VisibleProducts[0], new TagPrinted(station.Clock.Now.DateTime, "1", 1))]);
        await station.View.PrintRunAsync(station.View.RunRoll);
        Assert.StartsWith("NOTHING PRINTED", station.View.RunNote, StringComparison.Ordinal);

        // Back, with no Reload pressed.
        File.Move(list + ".away", list);
        Assert.True((await station.View.ReadListAsync()).Current);
        await station.View.PrintRunAsync(station.View.RunRoll);
        Assert.Empty(station.View.Run);
    }

    /// <summary>With nothing loaded there is nothing to compare, which is not the same as no tag being wrong.</summary>
    [Fact]
    public async Task AStationThatIsNotReadySaysThatInstead()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        File.WriteAllText(Path.Combine(temp.File("site"), "gumption.jsonc"), "{");
        station.View.ReloadCommand.ExecuteAndWait();
        ListRead read = await station.View.ReadListAsync();
        Assert.Equal((false, false), (read.Current, station.View.IsReady));
        Assert.StartsWith("The station is not ready to print", read.Text, StringComparison.Ordinal);
        Assert.Empty(station.View.TagDesigns);
    }

    /// <summary>Only this station's own, printed, and with a price in the log; the last one counts.</summary>
    [Fact]
    public void TheLastTagInTheLogCounts()
    {
        using var temp = new TempFolder();
        string path = temp.File("prints.csv");
        Assert.Empty(new PrintLog(path).LastTags("north", "tag"));
        IEnumerable<string> many = Enumerable.Range(0, 5000).Select(i => $"2026-12-01T09:00:00,north,{i % 3000},Name,tag,1,true,ok,,2026-12-01,,,{(i < 3000 ? 1 : 2)}");
        File.WriteAllLines(path,
        [
            "time,station,code,name,template,quantity,ok,message,site,packed,entered,bestby,price", .. many,
            "2026-12-02T09:00:00,south,1,Name,tag,1,true,ok,,2026-12-02,,,9",
            "2026-12-02T09:00:00,north,1,Name,other,1,true,ok,,2026-12-02,,,9",
            "2026-12-02T09:00:00,north,1,Name,tag,1,false,jam,,2026-12-02,,,9",
            $"2026-12-02T09:00:00,north,1,Name,tag,1,true,{PrintLog.DesignTest}: ok,,2026-12-02,,,9",
            "2026-12-02T09:00:00,north,1,Name,tag,1,true,ok",
        ]);
        IReadOnlyDictionary<string, TagPrinted> tags = new PrintLog(path).LastTags("north", "tag");
        Assert.Equal(3000, tags.Count);
        Assert.Equal(("2", "1"), (tags["1"].Price, tags["2500"].Price));
    }

    [Fact]
    public void ALogFromBeforePricesGainsTheColumn()
    {
        using var temp = new TempFolder();
        TestStation station = Station(temp);
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath(station))!);
        File.WriteAllText(LogPath(station), "time,station,code,name,template,quantity,ok,message\n2026-12-01T09:00:00,station,100001,Name,shelf-2x1,1,true,ok\n");
        station.View.CountTagsOnShelf(Tag(station), station.Session.Products);
        string[] lines = File.ReadAllLines(LogPath(station));
        Assert.EndsWith(",bestby,price,size,recipe", lines[0], StringComparison.Ordinal);
        Assert.Equal(6, lines.Length);
        Assert.EndsWith(",7.99,8 oz,", lines[2], StringComparison.Ordinal);
    }
}
