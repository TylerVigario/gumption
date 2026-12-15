using Gumption.Configuration;
using Gumption.Data;
using Gumption.Station.Services;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The facts a running station prints from age from when it last read them, and it reads
/// them again between prints: a station left running for weeks is held as one restarted
/// would be, and prints a change at the source without a restart.
/// </summary>
public sealed class FactsCheckTests
{
    [Fact]
    public void FactsReadAtAStartAgeAsTheCopyDoes()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        DateTimeOffset started = running.Station.Clock.Now;

        Assert.False(running.Session.FactsFromCopy);
        Assert.Equal(started, running.Session.FactsConfirmed);
        Assert.Null(running.Session.HoldNow(started.AddDays(6)));

        string? hold = running.Session.HoldNow(started.AddDays(8));
        Assert.NotNull(hold);
        Assert.Contains("more than the 7 days", hold, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ARunningStationConfirmsItsFactsAndPrintsAChange()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        IReadOnlyList<Product> loaded = running.Session.Products;

        running.Station.Clock.Now += TimeSpan.FromDays(6);
        Assert.Equal(SourceCheck.Confirmed, await running.Session.CheckFactsAsync());
        Assert.Equal(running.Station.Clock.Now, running.Session.FactsConfirmed);

        await running.Station.View.CheckSourcesAsync();
        Assert.Same(loaded, running.Session.Products); // nothing changed, so nothing loaded

        running.Station.Clock.Now += TimeSpan.FromDays(3); // nine days running, three since a read
        Assert.Null(running.Session.HoldNow(running.Station.Clock.Now));

        Assert.Equal("Almonds, sea salt.", running.Ingredients);
        File.WriteAllText(running.Facts, File.ReadAllText(running.Facts).Replace("\"Almonds, sea salt.\"", "\"Almonds, olive oil, sea salt.\"", StringComparison.Ordinal));
        await running.Station.View.CheckSourcesAsync();
        Assert.NotSame(loaded, running.Session.Products);
        Assert.Equal("Almonds, olive oil, sea salt.", running.Ingredients);
        Assert.Equal(running.Station.Clock.Now, running.Session.FactsConfirmed);
    }

    [Fact]
    public async Task ARunningStationFollowsItsFactsAwayAndBack()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        DateTimeOffset started = running.Station.Clock.Now;

        // Away: the station loads from its copy, and says so.
        running.TakeFactsAway();
        await running.Station.View.CheckSourcesAsync();
        Assert.True(running.Session.FactsFromCopy);
        Assert.Equal(started, running.Session.FactsConfirmed);
        Assert.Contains("facts from this station's copy", running.Station.View.StatusMessage, StringComparison.Ordinal);
        Assert.All(running.Session.Products, p => Assert.Empty(p.Holds));

        IReadOnlyList<Product> fromCopy = running.Session.Products;
        Assert.Equal(SourceCheck.StillUnreachable, await running.Session.CheckFactsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.Same(fromCopy, running.Session.Products);

        // Past the limit, every label is held, once.
        running.Station.Clock.Now += TimeSpan.FromDays(8);
        await running.Station.View.CheckSourcesAsync();
        Assert.All(running.Session.Products, p => Assert.Contains("more than the 7 days", Assert.Single(p.Holds), StringComparison.Ordinal));
        IReadOnlyList<Product> held = running.Session.Products;
        await running.Station.View.CheckSourcesAsync();
        Assert.Same(held, running.Session.Products);

        // Back: the station loads from the source, and the hold lifts.
        running.BringFactsBack();
        await running.Station.View.CheckSourcesAsync();
        Assert.False(running.Session.FactsFromCopy);
        Assert.Equal(running.Station.Clock.Now, running.Session.FactsConfirmed);
        Assert.All(running.Session.Products, p => Assert.Empty(p.Holds));
        Assert.DoesNotContain("facts from this station's copy", running.Station.View.StatusMessage, StringComparison.Ordinal);
    }

    /// <summary>
    /// A table caught half-written does not reach the counter: the station prints from its
    /// copy and says why, says so again only when the reason changes, and takes the table
    /// once it is whole.
    /// </summary>
    [Fact]
    public async Task AHalfWrittenTableIsNotTakenAndTheStationSaysWhy()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        string whole = File.ReadAllText(running.Facts);
        Assert.Equal("Almonds, sea salt.", running.Ingredients);
        Assert.DoesNotContain(running.Session.DataProblems, p => p.StartsWith("facts", StringComparison.Ordinal));

        File.WriteAllText(running.Facts, "product,version,status,label,name,ingredients\nalmonds,1,current,house,Roasted Almonds,\"Almonds, sea");
        Assert.Equal(SourceCheck.NotTaken, await running.Session.CheckFactsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.True(running.Session.FactsFromCopy);
        Assert.Equal("Almonds, sea salt.", running.Ingredients);
        Assert.Contains(running.Session.DataProblems, p => p.Contains("products.csv was read but not taken, since it is not a whole table", StringComparison.Ordinal));
        Assert.Contains(running.Session.DataProblems, p => p.EndsWith("products.csv: the file ends inside a quoted field", StringComparison.Ordinal));
        Assert.Contains("facts from this station's copy", running.Station.View.StatusMessage, StringComparison.Ordinal);
        Assert.Equal(SourceCheck.StillNotTaken, await running.Session.CheckFactsAsync());

        // A change of reason is said anew: gone, then back and still not whole.
        running.TakeFactsAway();
        Assert.Equal(SourceCheck.Unreachable, await running.Session.CheckFactsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.Contains(running.Session.DataProblems, p => p.Contains("could not be read", StringComparison.Ordinal));
        running.BringFactsBack();
        Assert.Equal(SourceCheck.NotTaken, await running.Session.CheckFactsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.Contains(running.Session.DataProblems, p => p.Contains("was read but not taken", StringComparison.Ordinal));

        File.WriteAllText(running.Facts, whole.Replace("Almonds, sea salt.", "Almonds, salt.", StringComparison.Ordinal));
        Assert.Equal(SourceCheck.Changed, await running.Session.CheckFactsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.False(running.Session.FactsFromCopy);
        Assert.Equal("Almonds, salt.", running.Ingredients);
        Assert.DoesNotContain(running.Session.DataProblems, p => p.StartsWith("facts", StringComparison.Ordinal));
    }

    [Fact]
    public async Task WithTheSourceAwayAndNoCopyTheStationPrintsWhatItReadUntilTheLimit()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        IReadOnlyList<Product> loaded = running.Session.Products;
        DateTimeOffset started = running.Station.Clock.Now;

        running.TakeFactsAway();
        Directory.Delete(Path.Combine(running.Station.Machine, "facts"), recursive: true);
        running.Station.Clock.Now += TimeSpan.FromHours(1);
        Assert.Equal(SourceCheck.Failed, await running.Session.CheckFactsAsync());
        await running.Station.View.CheckSourcesAsync();
        Assert.Same(loaded, running.Session.Products);
        Assert.Equal(started, running.Session.FactsConfirmed); // not confirmed, so it ages

        // Past the limit the station loads again, and with nothing to read, prints nothing.
        running.Station.Clock.Now += TimeSpan.FromDays(8);
        await running.Station.View.CheckSourcesAsync();
        Assert.True(running.Station.View.HasLoadErrors);
        Assert.Empty(running.Session.Products);
    }
}
