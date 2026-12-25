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
        station.View.ReloadCommand.Execute(null);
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
        view.StartRun();
        view.SelectedProduct = view.VisibleProducts.Single(p => p.Code == "100002");
        view.SelectedTemplate = Tag(station);
        view.Quantity = "2";
        for (int i = 0; i < 200 && !view.LabelPrintable; i++)
        {
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }

        view.AddToRunCommand.Execute(null);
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
        Assert.Equal(["Trail Mix: $6.49 is now $6.99", "Gift Box: $24.99 is now $22.50"], check.Changed.Select(t => $"{t.Name}: {t.Prices}"));

        view.AddTagsToRun(Tag(station), check.Changed);
        view.AddTagsToRun(Tag(station), check.Changed); // Pressed twice, added once.
        Assert.Equal(["2 x Trail Mix", "1 x Gift Box"], view.Run.Select(l => l.What));
        await view.PrintRunAsync(view.RunRoll);
        Assert.False(view.IsMakingRun, view.RunNote);
        check = await view.CheckTagsAsync(Tag(station));
        Assert.Empty(check.Changed);
        Assert.Empty(check.Unknown);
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
        Assert.EndsWith(",bestby,price", lines[0], StringComparison.Ordinal);
        Assert.Equal(6, lines.Length);
        Assert.EndsWith(",7.99", lines[2], StringComparison.Ordinal);
    }
}
