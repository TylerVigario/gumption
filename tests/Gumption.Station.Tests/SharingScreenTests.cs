using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>What the Sharing screen says when an action cannot be done: marked as a failure, as every screen marks one (D63).</summary>
public sealed class SharingScreenTests
{
    private const string NoAddress = "ftp:/nowhere";

    private static SharedSiteViewModel Screen(TempFolder temp)
    {
        TestStation station = TestStation.Starter(temp.File("station"), temp.File("site"));
        station.View.Initialize();
        return new SharedSiteViewModel(station.Session) { Follow = true };
    }

    [Theory]
    [InlineData("", "set where the setup is first.")]
    [InlineData(NoAddress, $"\"{NoAddress}\" is not ")]
    public async Task ALocationThatWillNotDoIsAFailureOnlyWhenItIsUsed(string location, string why)
    {
        using var temp = new TempFolder();
        SharedSiteViewModel screen = Screen(temp);
        screen.Read.Location = location;
        Assert.False(OutcomeMark.Failed(screen.Status)); // Typed, and nothing done with it yet.

        await screen.TryCommand.ExecuteAsync(null);
        Assert.StartsWith($"Not tried: {why}", screen.Status, StringComparison.Ordinal);
        await screen.PublishOwnCommand.ExecuteAsync(null);
        Assert.StartsWith($"Not published: {why}", screen.Status, StringComparison.Ordinal);
        Assert.All([$"Not tried: {why}", $"Not published: {why}"], said => Assert.True(OutcomeMark.Failed(said)));
    }

    /// <summary>With two locations, the one that failed is said first, where the mark is.</summary>
    [Fact]
    public async Task OfTwoLocationsTheOneThatFailedIsSaidFirst()
    {
        using var temp = new TempFolder();
        SharedSiteViewModel screen = Screen(temp);
        screen.Read.Location = Directory.CreateDirectory(temp.File("shared")).FullName;
        await screen.TryCommand.ExecuteAsync(null);
        Assert.Contains("answered: nothing is published there yet", screen.Status, StringComparison.Ordinal);
        Assert.False(OutcomeMark.Failed(screen.Status));

        screen.PublishElsewhere = true;
        screen.Publish.Location = NoAddress;
        await screen.TryCommand.ExecuteAsync(null);
        Assert.StartsWith("Not tried: ", screen.Status, StringComparison.Ordinal);
        Assert.Contains("\nReading: ", screen.Status, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AFolderThatIsNotThereIsNotReached()
    {
        using var temp = new TempFolder();
        SharedSiteViewModel screen = Screen(temp);
        screen.Read.Location = temp.File("missing");
        await screen.TryCommand.ExecuteAsync(null);
        Assert.StartsWith("Not reached: ", screen.Status, StringComparison.Ordinal);
        Assert.Contains(screen.Read.Location, screen.Status, StringComparison.Ordinal);
    }
}
