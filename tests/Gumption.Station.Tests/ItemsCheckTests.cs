using Gumption.Configuration;
using Gumption.Data;
using Gumption.Station.Services;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A station keeps a copy of its item list as it does of its facts: a running station reads
/// the list again between prints and prints a price change without a restart, prints from
/// its copy while the list cannot be read or is not whole, and holds every label once the
/// copy is older than the site allows.
/// </summary>
public sealed class ItemsCheckTests
{
    private const string Whole = "Roasted Almonds,7.99";

    [Fact]
    public async Task ARunningStationPrintsAPriceChangeWithoutARestart()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        IReadOnlyList<Product> loaded = running.Session.Products;
        Assert.Equal(running.Station.Clock.Now, running.Session.ItemsConfirmed);

        running.Station.Clock.Now += TimeSpan.FromDays(6);
        Assert.Equal(SourceCheck.Confirmed, await running.Session.CheckItemsAsync());
        Assert.Equal(running.Station.Clock.Now, running.Session.ItemsConfirmed);
        await running.Station.View.CheckSourcesAsync();
        Assert.Same(loaded, running.Session.Products); // nothing changed, so nothing loaded

        Assert.Equal("7.99", running.Price);
        File.WriteAllText(running.Items, File.ReadAllText(running.Items).Replace(Whole, "Roasted Almonds,8.49", StringComparison.Ordinal));
        await running.Station.View.CheckSourcesAsync();
        Assert.NotSame(loaded, running.Session.Products);
        Assert.Equal("8.49", running.Price);
        Assert.False(running.Session.ItemsFromCopy);
    }

    [Fact]
    public async Task ARunningStationFollowsItsItemListAwayAndBack()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        DateTimeOffset started = running.Station.Clock.Now;

        // Away: the station loads from its copy, and says so.
        running.TakeItemsAway();
        running.Station.Clock.Now += TimeSpan.FromHours(3);
        await running.Station.View.CheckSourcesAsync();
        Assert.True(running.Session.ItemsFromCopy);
        Assert.Equal(started, running.Session.ItemsConfirmed);
        Assert.Equal("7.99", running.Price);
        Assert.Equal(5, running.Session.Products.Count);
        Assert.Contains("items from this station's copy, confirmed 3 h ago", running.Station.View.StatusMessage, StringComparison.Ordinal);
        Assert.StartsWith($"items: {running.Items} could not be read (", running.Session.DataProblems[0], StringComparison.Ordinal);
        Assert.EndsWith("); printing from this station's copy, last confirmed current 3 h ago", running.Session.DataProblems[0], StringComparison.Ordinal);
        Assert.All(running.Session.Products, p => Assert.Empty(p.Holds));

        IReadOnlyList<Product> fromCopy = running.Session.Products;
        Assert.Equal(SourceCheck.StillUnreachable, await running.Session.CheckItemsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.Same(fromCopy, running.Session.Products);
        Assert.Equal(string.Empty, running.Station.View.AgeNote);

        // Past the warning, the counter says so in a line that stays (D86). The facts are read still.
        running.Station.Clock.Now += TimeSpan.FromDays(1);
        await running.Station.View.CheckSourcesAsync();
        Assert.Equal(("The product list was last read 27 h ago, and a price or a name changed since is not on these labels. Labels are held after 7 days.", false), (running.Station.View.AgeNote, running.Station.View.AgeHolds));

        // Past the limit, every label is held.
        running.Station.Clock.Now += TimeSpan.FromDays(7);
        await running.Station.View.CheckSourcesAsync();
        Assert.Equal(("The product list was last read 8 days ago, and a price or a name changed since is not on these labels. No label prints until it is read again.", true), (running.Station.View.AgeNote, running.Station.View.AgeHolds));
        Assert.All(running.Session.Products, p => Assert.StartsWith("the copy of the item list was last confirmed current 8 days ago, more than the 7 days", Assert.Single(p.Holds), StringComparison.Ordinal));

        // Back: the station loads from the list, and the hold lifts.
        running.BringItemsBack();
        await running.Station.View.CheckSourcesAsync();
        Assert.False(running.Session.ItemsFromCopy);
        Assert.Equal(running.Station.Clock.Now, running.Session.ItemsConfirmed);
        Assert.Equal((string.Empty, false), (running.Station.View.AgeNote, running.Station.View.AgeHolds));
        Assert.All(running.Session.Products, p => Assert.Empty(p.Holds));
        Assert.DoesNotContain("items from this station's copy", running.Station.View.StatusMessage, StringComparison.Ordinal);
    }

    /// <summary>
    /// A list caught half-written, as a register writes its export, does not reach the
    /// counter: the station prints from its copy and says why, and takes the list once it is
    /// whole.
    /// </summary>
    [Fact]
    public async Task AHalfWrittenListIsNotTakenAndTheStationSaysWhy()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        string whole = File.ReadAllText(running.Items);

        File.WriteAllText(running.Items, "code,name,price,uom,net_wt,template,ingredients\n100001,Roasted Almonds,8.49,FW,7,A,\"Almonds, sea");
        Assert.Equal(SourceCheck.NotTaken, await running.Session.CheckItemsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.True(running.Session.ItemsFromCopy);
        Assert.Equal("7.99", running.Price);
        Assert.Equal(5, running.Session.Products.Count);
        Assert.Equal($"items: {running.Items} was read but not taken, since it is not a whole list; printing from this station's copy, last confirmed current 0 min ago", running.Session.DataProblems[0]);
        Assert.Equal($"{running.Items}: the file ends inside a quoted field", running.Session.DataProblems[1]);
        Assert.Contains("items from this station's copy", running.Station.View.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(SourceCheck.StillNotTaken, await running.Session.CheckItemsAsync());

        File.WriteAllText(running.Items, whole.Replace(Whole, "Roasted Almonds,8.49", StringComparison.Ordinal));
        Assert.Equal(SourceCheck.Changed, await running.Session.CheckItemsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.False(running.Session.ItemsFromCopy);
        Assert.Equal("8.49", running.Price);
        Assert.DoesNotContain(running.Session.DataProblems, p => p.StartsWith("items", StringComparison.Ordinal));
    }

    [Fact]
    public void AStationStartedWhileItsListIsAwayPrintsFromItsCopy()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();

        running.TakeItemsAway();
        running.Station.View.ReloadCommand.ExecuteAndWait();

        Assert.False(running.Station.View.HasLoadErrors, string.Join(Environment.NewLine, running.Station.View.LoadErrors));
        Assert.True(running.Session.ItemsFromCopy);
        Assert.Equal("7.99", running.Price);
    }

    [Fact]
    public void WithNoCopyAStationWhoseListIsAwaySaysSo()
    {
        using var temp = new TempFolder();
        var running = new RunningStation(temp);
        running.TakeItemsAway();
        running.Start(loads: false);

        Assert.True(running.Station.View.HasLoadErrors);
        Assert.Contains(running.Station.View.LoadErrors, e => e.Contains("and no offline copy could be used: there is no offline copy in", StringComparison.Ordinal));
        Assert.Empty(running.Session.Products);
    }

    /// <summary>A copy is of the list it was read from: pointed at another list that cannot be read, the station does not print the first one's items.</summary>
    [Fact]
    public void ACopyOfAnotherListIsNotPrinted()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        string other = Path.Combine(running.Site, "items", "elsewhere.csv");

        var settings = new LocalSettings { Station = "north", ItemsPath = other };
        running.Session.SaveLocal(settings);
        running.Station.View.Initialize();

        Assert.True(running.Station.View.HasLoadErrors);
        Assert.Contains(running.Station.View.LoadErrors, e => e.Contains($"this station's offline copy is of {running.Items}, not of {other}", StringComparison.Ordinal));
    }
}
