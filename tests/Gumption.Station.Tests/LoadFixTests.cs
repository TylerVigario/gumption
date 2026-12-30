using System.Text.Json;
using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// What stops a station is said with a button for the screen that can put it right, opened
/// on it, and with none for a screen that cannot (D65).
/// </summary>
public sealed class LoadFixTests
{
    private const string Nowhere = @"Driver={SQL Server};Server=np:\\.\pipe\gumption-test-nowhere\sql\query;Trusted_Connection=Yes";

    private static string Site(TempFolder temp) => Sites.CopyStarter(temp.File("site"));

    private static string StationFile(string site) => Assert.Single(Directory.GetFiles(Path.Combine(site, "stations"), "*.json"));

    private static TestStation Open(TempFolder temp)
    {
        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(temp.File("site"), "gumption.jsonc"), new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png } });
        station.View.Initialize();
        return station;
    }

    [Fact]
    public void ADatabaseOutOfReachLeadsToItsConnection() => OneThread.Run(() =>
    {
        using var temp = new TempFolder();
        string site = Site(temp);
        string odbc = JsonSerializer.Serialize(new { connection = Nowhere, query = "SELECT code, name FROM Inventory", timeoutSeconds = 3 });
        Sites.Edit(StationFile(site), "\"path\": \"sample/products.csv\"", $"\"kind\": \"odbc\", \"odbc\": {odbc}");
        MainViewModel view = Open(temp).View;

        Assert.True(view.HasLoadErrors);
        Assert.Equal("The product list cannot be read. Nothing can print until it can.", view.LoadErrorTitle);
        Assert.Equal(("Gumption: product list not read", string.Empty), (view.StationTitle, view.SinkDescription));
        LoadFix fix = Assert.Single(view.LoadFixes); // Not Sharing: the setup it brings is not what is wrong.
        Assert.Equal(new LoadFix(FixScreen.Stations, "station", StationSection.List, StationPart.ProductList), fix);
        Assert.Equal(("Stations...", "Stations..."), (fix.Name, fix.ToString()));
        return Task.CompletedTask;
    });

    /// <summary>With no copy to print from, a sign-in that fails stops the station, and the password is what to enter.</summary>
    [Fact]
    public void APasswordThatCannotBeReadLeadsToWhereItIsEntered()
    {
        using var temp = new TempFolder();
        string site = Site(temp);
        string odbc = JsonSerializer.Serialize(new { connection = Nowhere.Replace("Trusted_Connection=Yes", "UID=reader", StringComparison.Ordinal), query = "SELECT code FROM Inventory" });
        Sites.Edit(StationFile(site), "\"path\": \"sample/products.csv\"", $"\"kind\": \"odbc\", \"odbc\": {odbc}");
        TestStation station = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { DatabasePassword = "dpapi:AAAA", Printer = new PrinterProfile { Output = PrinterOutput.Png } });
        station.View.Initialize();
        Assert.True(station.View.HasLoadErrors);
        LoadFix fix = Assert.Single(station.View.LoadFixes);
        Assert.Equal(("Password...", "station", StationSection.List), (fix.Name, fix.Id, fix.Section));
    }

    [Fact]
    public void AListThatIsAwayLeadsToItAndIsGoneOnceItIsBack()
    {
        using var temp = new TempFolder();
        RunningStation running = new(temp);
        running.TakeItemsAway();
        running.Start(loads: false);
        MainViewModel view = running.Station.View;
        Assert.Equal([new LoadFix(FixScreen.Stations, "north", StationSection.List, StationPart.ProductList)], view.LoadFixes);

        DesignerViewModel stations = running.Station.Design();
        stations.Start(null);
        stations.SelectedStation = stations.Stations.Single(s => s.Id == "south");
        stations.OpenAt(view.LoadFixes[0]);
        Assert.Equal(("north", StationSection.List), (stations.SelectedStation?.Id, stations.Section));

        running.BringItemsBack();
        view.ReloadCommand.ExecuteAndWait();
        Assert.False(view.HasLoadErrors);
        Assert.Empty(view.LoadFixes);
    }

    [Fact]
    public void AFactsTableThatIsAwayIsNotCalledTheProductList()
    {
        using var temp = new TempFolder();
        RunningStation running = new(temp);
        running.TakeFactsAway();
        running.Start(loads: false);
        Assert.Equal("The facts table cannot be read. Nothing can print until it can.", running.Station.View.LoadErrorTitle);
        Assert.Equal([new LoadFix(FixScreen.Stations, "north", StationSection.List, StationPart.ProductList)], running.Station.View.LoadFixes);
    }

    /// <summary>An error at any station stops them all, so the one that has it is opened, on the part it is in.</summary>
    [Fact]
    public void AStationsErrorLeadsToThatPartOfIt()
    {
        using var temp = new TempFolder();
        string site = Site(temp);
        string other = Path.Combine(site, "stations", "other.json");
        File.Copy(StationFile(site), other);
        Sites.Edit(other, "\"id\": \"station\"", "\"id\": \"other\"");
        Sites.Edit(other, "\"products\": {", "\"products\": { \"rules\": [{ \"step\": \"replace\", \"pattern\": \"(\" }],");
        TestStation station = Open(temp);

        Assert.StartsWith("The configuration has errors.", station.View.LoadErrorTitle, StringComparison.Ordinal);
        Assert.Equal([new LoadFix(FixScreen.Stations, "other", StationSection.Rules, StationPart.Rules)], station.View.LoadFixes);
        DesignerViewModel stations = station.Design();
        stations.Start(null);
        stations.OpenAt(station.View.LoadFixes[0]);
        Assert.Equal(("other", StationSection.Rules), (stations.SelectedStation?.Id, stations.Section));
        Assert.True(stations.Part[nameof(StationPart.Rules)].IsOpen);
    }

    [Theory]
    [InlineData("templates", "shelf-2x1", "\"zones\": [", "\"zones\": [{ \"id\": \"wide\", \"text\": \"x\", \"x\": \"0in\", \"y\": \"0in\", \"width\": \"9in\", \"height\": \"1in\" },", "shelf-2x1")]
    [InlineData("stocks", "label-4x6", "\"width\": \"4in\"", "\"width\": \"0in\"", null)]
    public void ADesignsErrorLeadsToIt(string folder, string file, string old, string now, string? design)
    {
        using var temp = new TempFolder();
        string site = Site(temp);
        Sites.Edit(Path.Combine(site, "designs", folder, file + ".json"), old, now);
        TestStation station = Open(temp);
        Assert.True(station.View.HasLoadErrors);
        Assert.Equal([new LoadFix(FixScreen.Design, design)], station.View.LoadFixes);
        DesignerViewModel designs = station.Design();
        designs.Start(null);
        designs.OpenAt(station.View.LoadFixes[0]);
        Assert.Equal(design ?? "product-4x6", designs.SelectedTemplate?.Id);
    }

    /// <summary>What no screen can open is not offered one: the file, which the message names, is put right by hand.</summary>
    [Fact]
    public void AFileThatCannotBeReadLeadsNowhere()
    {
        using var temp = new TempFolder();
        File.WriteAllText(Path.Combine(Site(temp), "stations", "other.json"), "{ \"id\": ");
        TestStation station = Open(temp);
        Assert.True(station.View.HasLoadErrors);
        Assert.Contains("other.json", Assert.Single(station.View.LoadErrors), StringComparison.Ordinal);
        Assert.Empty(station.View.LoadFixes);
    }

    /// <summary>While no configuration has loaded, Settings does not open, so Sharing is offered beside what is likelier.</summary>
    [Fact]
    public async Task ASharedSetupWithAnErrorLeadsToItAndThenToSharing()
    {
        using var temp = new TempFolder();
        PublishedSite site = await PublishedSite.Make(temp);
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(site.Share));
        station.View.Initialize();
        Assert.DoesNotContain(station.View.LoadFixes, f => f.Screen == FixScreen.Sharing);

        // As when a newer Gumption finds fault with a setup an older one took.
        Sites.Edit(StationFile(Path.GetDirectoryName(station.Session.ConfigPath)!), "\"products\": {", "\"products\": { \"rules\": [{ \"step\": \"replace\", \"pattern\": \"(\" }],");
        await station.View.LoadAsync(refresh: false);
        Assert.Equal([new LoadFix(FixScreen.Stations, "station", StationSection.Rules, StationPart.Rules), new LoadFix(FixScreen.Sharing)], station.View.LoadFixes);
    }

    [Fact]
    public void AStationTheSetupLacksIsChosenInSettings()
    {
        using var temp = new TempFolder();
        string config = Path.Combine(new RunningStation(temp).Site, "gumption.jsonc");
        TestStation computer = TestStation.Own(temp.File("station"), config, new LocalSettings { Station = "gone" });
        computer.View.Initialize();
        Assert.Equal([new LoadFix(FixScreen.Settings)], computer.View.LoadFixes);
    }

    [Fact]
    public void ASharedSetupThatNeverCameLeadsToSharing()
    {
        using var temp = new TempFolder();
        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(temp.File("nowhere")));
        station.View.Initialize();
        Assert.True(station.View.HasLoadErrors);
        Assert.Equal([new LoadFix(FixScreen.Sharing)], station.View.LoadFixes);
    }

    [Fact]
    public void AStationThatPrintsIsOfferedNone()
    {
        using var temp = new TempFolder();
        RunningStation running = new RunningStation(temp).Start();
        Assert.Empty(running.Station.View.LoadFixes);
    }
}
