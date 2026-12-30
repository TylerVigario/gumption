using System.Text.Json;
using Gumption.Configuration;
using Gumption.Data;
using Gumption.Station.Services;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;
using static Gumption.Station.Tests.Waiting;

namespace Gumption.Station.Tests;

/// <summary>
/// A list in a database, or on another computer, is read away from the screen (D46): what
/// asked for it goes on at once, and the screen says what it waits for and what came of it.
/// The database here is a pipe no server listens on, which the driver takes seconds to give
/// up on, as it does on a server that is switched off.
/// </summary>
public sealed class FarOffListTests
{
    private const string Nowhere = @"Driver={SQL Server};Server=np:\\.\pipe\gumption-test-nowhere\sql\query;Trusted_Connection=Yes";

    /// <summary>Long enough for a slow computer to do what does not wait, and shorter than the driver waits.</summary>
    private static readonly TimeSpan AtOnce = TimeSpan.FromSeconds(1);

    /// <summary>The two stores, north's list in a database.</summary>
    private static RunningStation NorthReads(TempFolder temp, string connection, string query = "SELECT code, name FROM Inventory")
    {
        var running = new RunningStation(temp);
        string odbc = JsonSerializer.Serialize(new { connection, query, timeoutSeconds = 3 });
        Sites.Edit(Path.Combine(running.Site, "gumption.jsonc"), "\"path\": \"items/north.csv\",", $"\"kind\": \"odbc\", \"odbc\": {odbc},");
        return running;
    }

    private static DesignerViewModel Design(TempFolder temp, RunningStation running, string station)
    {
        DesignerViewModel design = TestStation.Own(temp.File("desk"), Path.Combine(running.Site, "gumption.jsonc"), new LocalSettings { Station = station }).Design();
        design.Start(null);
        return design;
    }

    private static StationProfile Named(DesignerViewModel design, string id) => design.Stations.Single(s => s.Id == id);

    private static bool Reading(DesignerViewModel design) => design.ProductsNote?.StartsWith("Reading ", StringComparison.Ordinal) == true;

    [Fact]
    public void ChoosingAStationWhoseDatabaseDoesNotAnswerDoesNotWaitForIt() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp, NorthReads(temp, Nowhere), "south");
        Assert.Null(design.ProductsNote);
        string[] south = [.. design.Products.Select(p => p.Code)];

        DateTime before = DateTime.UtcNow;
        design.SelectedStation = Named(design, "north");
        Assert.True(DateTime.UtcNow - before < AtOnce, "choosing the station waited for its database");
        Assert.Equal("000000", Assert.Single(design.Products).Code);
        Assert.True(Reading(design), design.ProductsNote);
        Assert.Equal(("Reading the list...", true), (design.ListSummary, design.ListUnread));

        // Waiting is not something to do, so its part says so and stays folded (D72).
        PartEntry list = design.Part[nameof(StationPart.ProductList)];
        Assert.Equal(("A database: being read.", string.Empty, false), (list.Summary, list.Note, list.IsOpen));

        // Another station chosen meanwhile keeps its own products when the answer comes.
        design.SelectedStation = Named(design, "south");
        Assert.Null(design.ProductsNote);
        design.SelectedStation = Named(design, "north");
        Assert.True(Reading(design), design.ProductsNote);
        design.SelectedStation = Named(design, "south");
        await Task.Delay(100);
        Assert.Equal(south, design.Products.Select(p => p.Code));

        design.SelectedStation = Named(design, "north");
        await Until(() => !Reading(design));
        Assert.StartsWith("A made-up product is shown, since the station's product list could not be read: ", design.ProductsNote, StringComparison.Ordinal);
        Assert.StartsWith("It cannot be read: ", design.ListSummary, StringComparison.Ordinal);
        Assert.True(design.ListUnread);
        Assert.Equal(("A database: not read here.", "1 to check"), (list.Summary, list.Note));

        // Waited for once: come back to, it is not read again, until Reload.
        design.SelectedStation = Named(design, "south");
        design.SelectedStation = Named(design, "north");
        Assert.StartsWith("A made-up product is shown", design.ProductsNote, StringComparison.Ordinal);
        design.Reload();
        Assert.True(Reading(design), design.ProductsNote);
    });

    [Fact]
    public void AnAnswerThatComesAfterAReloadIsOfNoUse() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        RunningStation running = NorthReads(temp, Nowhere);
        DesignerViewModel design = Design(temp, running, "north");
        Assert.True(Reading(design), design.ProductsNote);

        // The list is a file again, and the station on screen is loaded again with it.
        string odbc = JsonSerializer.Serialize(new { connection = Nowhere, query = "SELECT code, name FROM Inventory", timeoutSeconds = 3 });
        Sites.Edit(Path.Combine(running.Site, "gumption.jsonc"), $"\"kind\": \"odbc\", \"odbc\": {odbc},", "\"path\": \"items/north.csv\",");
        design.Reload();
        Assert.Null(design.ProductsNote);
        design.SelectedProduct = design.Products.Single(p => p.Code == "100002");

        await Task.Delay(TimeSpan.FromSeconds(6), TestContext.Current.CancellationToken);
        Assert.Null(design.ProductsNote);
        Assert.Equal("100002", design.SelectedProduct?.Code);
    });

    [Fact]
    public void ADatabasesProductsAreShownOnceRead() => OneThread.Run(async () =>
    {
        using var database = new TestDatabase();
        database.Run(
            "CREATE TABLE Inventory (code varchar(10) NOT NULL, name nvarchar(60) NOT NULL)",
            "INSERT INTO Inventory VALUES ('100001', N'Salted Almonds'), ('100002', N'Honey Cashews')");
        using var temp = new TempFolder();
        DesignerViewModel design = Design(temp, NorthReads(temp, database.Connection), "north");
        await Until(() => !Reading(design));
        Assert.Null(design.ProductsNote);
        Assert.Equal(["100001", "100002"], design.Products.Select(p => p.Code));
        Assert.Contains("name", design.ListColumns);
        Assert.StartsWith("2 products read", design.ListSummary, StringComparison.Ordinal);

        // Read again, it comes back to the product that was on screen.
        design.SelectedProduct = design.Products[1];
        design.Reload();
        Assert.Equal("000000", design.SelectedProduct?.Code);

        // And every product is the station's own, though asked for before they are here.
        Task checking = design.RunPreflightCommand.ExecuteAsync(null);
        Assert.Equal("Reading the product list...", design.PreflightSummary);
        await checking;
        Assert.EndsWith("of 2", design.PreflightSummary, StringComparison.Ordinal);
        Assert.Equal("100002", design.SelectedProduct?.Code);
    });

    [Fact]
    public void AStationSaysItIsReadingAndPrintsNothingUntilItHas() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        MainViewModel view = running.Station.View;
        view.SelectedProduct = view.VisibleProducts.First(r => r.Code == "100001");
        await Until(() => view.PrintCommand.CanExecute(null));

        string odbc = JsonSerializer.Serialize(new { connection = Nowhere, query = "SELECT code FROM Inventory", timeoutSeconds = 3 });
        Sites.Edit(Path.Combine(running.Site, "gumption.jsonc"), "\"path\": \"items/north.csv\",", $"\"kind\": \"odbc\", \"odbc\": {odbc},");
        DateTime before = DateTime.UtcNow;
        Task load = view.ReloadCommand.ExecuteAsync(null);
        Assert.True(DateTime.UtcNow - before < AtOnce, "Reload waited for the database");
        Assert.True(view.IsLoading);
        Assert.False(view.PrintCommand.CanExecute(null));
        Assert.True(running.Session.Ready); // what it had, until the load is over

        await Until(() => view.ShowsLoading);
        Assert.False(load.IsCompleted);
        await load;
        Assert.Equal((false, false, true), (view.IsLoading, view.ShowsLoading, view.HasLoadErrors));
    });

    [Fact]
    public void TheSetupsNextWaitsForTheListBeingRead() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        RunningStation running = NorthReads(temp, Nowhere);
        running.Start(loads: false);
        var setup = new SetupViewModel(running.Session, running.Station.Design());
        setup.SelectedUse = setup.Uses.Single(u => u.Use == ComputerUse.Print);
        while (setup.Step != SetupStep.Products)
        {
            SetupStep was = setup.Step;
            await setup.NextCommand.ExecuteAsync(null);
            Assert.True(setup.Step != was, $"stayed on {was}: {setup.Problem}");
        }

        setup.Designer.Reload();
        Assert.Equal("Reading the list...", setup.Designer.ListSummary);
        await setup.NextCommand.ExecuteAsync(null);

        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.StartsWith("No products could be read from the list. It cannot be read: ", setup.Problem, StringComparison.Ordinal);
        Assert.Null(setup.Waiting);
    });

    [Fact]
    public void TheLastLoadAskedForIsTheOneShown() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        RunningStation running = NorthReads(temp, Nowhere);
        running.Start(loads: false);
        LabelSession session = running.Session;

        Task first = session.LoadAsync(); // north, which waits for its database
        session.SaveLocal(new LocalSettings { Station = "south" });
        Task second = session.LoadAsync();
        await second;
        Assert.Equal("south", session.Station?.Id);
        await first;
        Assert.Equal("south", session.Station?.Id);
        Assert.False(session.IsLoading);
    });

    [Fact]
    public void ALoadNobodyAskedForGivesWayToAPrint() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        LabelSession session = new RunningStation(temp).Start().Session;
        IReadOnlyList<Product> before = session.Products;

        Assert.False(await session.LoadUnlessAsync(() => true));
        Assert.Same(before, session.Products);

        Task asked = session.LoadAsync();
        Assert.False(await session.LoadUnlessAsync(() => false));
        await asked;

        before = session.Products;
        Assert.True(await session.LoadUnlessAsync(() => false));
        Assert.NotSame(before, session.Products);
    });

    /// <summary>A share by its name is another computer's, asked of its path alone: the server here is an address set aside for examples, and is never tried.</summary>
    [Theory]
    [InlineData(@"\\192.0.2.10\lists\items.csv", true)]
    [InlineData(@"\\?\UNC\192.0.2.10\lists\items.csv", true)]
    [InlineData(@"\\?\C:\lists\items.csv", false)]
    [InlineData(@"C:\lists\items.csv", false)]
    [InlineData("items.csv", false)]
    public void AShareIsAnotherComputers(string path, bool elsewhere) => Assert.Equal(elsewhere, ProductSources.IsElsewhere(path));
}
