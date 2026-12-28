using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// The guided setup (D15): a station not ready to print its own labels says so, and the
/// setup asks its questions one step at a time, saving each as it is left and checking it
/// against the files.
/// </summary>
public sealed class SetupTests
{
    private const string NoPrinter = "This computer has no printer, and has not chosen to write pictures of the labels instead.";

    private const string NoPacker = "\"Label station\" has no packedBy, which the design \"Product label 4 x 6\" prints in its regulated line \"packer\".";

    private const string PackerLine = $"\"packedBy\": \"{Repo.TestPacker}\"";

    private static string TwoStores => Path.Combine(Repo.Root, "tests", "Gumption.Core.Tests", "Fixtures", "two-stores");

    [Fact]
    public void TheStarterJustCopiedIsNotSetUpAndPrintsNothing()
    {
        using var temp = new TempFolder();
        TestStation station = Starter(temp);

        MainViewModel view = station.View;
        view.Initialize();

        Assert.True(view.NeedsSetup);
        Assert.False(view.HasLoadErrors);
        Assert.Equal([NoPrinter], view.SetupGaps);
        Assert.Equal("Gumption: not set up yet", view.StationTitle);
        Assert.Equal("Nothing prints until the station is set up", view.StatusMessage);
        Assert.Empty(view.VisibleProducts);
        Assert.False(view.PrintCommand.CanExecute(null));
        Assert.False(station.Session.Ready);
    }

    [Fact]
    public async Task EveryStepIsAskedInTurnAndTheStationIsReadyAfter()
    {
        using var temp = new TempFolder();
        TestStation station = Starter(temp);
        station.View.Initialize();
        SetupViewModel setup = Setup(station);
        int finished = 0;
        setup.Finished += (_, _) => finished++;

        Assert.Equal(
            ["1. What this computer is for", "2. Where the setup comes from", "3. Which station this is", "4. The station's products", "5. What the labels say", "6. The printer", "7. A test label", "8. A settings PIN"],
            setup.Steps.Select(s => s.ToString()));
        Assert.Equal(SetupStep.Source, setup.Step);
        Assert.Equal("Step 2 of 8: Where the setup comes from", setup.StepHeading);
        Assert.True(setup.CanGoBack);
        Assert.Equal("Next", setup.NextText);
        Assert.Single(setup.Steps, s => s.IsCurrent);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Station, setup.Step);
        Assert.Equal("station", setup.Designer.SelectedStation?.Id);
        Assert.True(setup.Steps[2].IsCurrent);
        Assert.False(setup.Steps[1].IsCurrent);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.Equal(4, setup.Designer.ListProducts.Count);
        Assert.Equal("4 products read; the first 4 are below.", setup.Designer.ListSummary);
        Assert.False(setup.Designer.ListUnread);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Values, setup.Step);
        StationValue packer = Assert.Single(setup.Designer.StationValues);
        Assert.Equal("packedBy", packer.Key);
        Assert.True(packer.Regulated);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Printer, setup.Step);
        Assert.NotNull(setup.Settings);

        // No printer chosen: Next stays, and says why.
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Printer, setup.Step);
        Assert.Equal(NoPrinter, setup.Problem);

        setup.Settings.Output = PrinterOutput.Png;
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.TestLabel, setup.Step);
        Assert.Null(setup.Problem);
        Assert.Equal(PrinterOutput.Png, LocalSettings.Load(station.SettingsPath, out _).Printer?.Output);
        Assert.Equal(string.Empty, setup.Settings!.Status);
        setup.Settings.PrintTestLabelCommand.ExecuteAndWait();
        Assert.StartsWith("Test label: ", setup.Settings.Status, StringComparison.Ordinal);

        // The test label can be left for later.
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Pin, setup.Step);
        Assert.True(setup.IsLast);
        Assert.Equal("Finish", setup.NextText);

        Assert.Equal(0, finished);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(1, finished);
        Assert.True(setup.IsFinished);
        Assert.True(station.Session.Ready, string.Join(" ", station.Session.SetupGaps));

        station.View.ReloadCommand.ExecuteAndWait();
        Assert.False(station.View.NeedsSetup);
        Assert.Empty(station.View.SetupGaps);
        Assert.Equal(4, station.View.VisibleProducts.Count);
    }

    [Fact]
    public async Task NextStaysOnAStepItsFilesDoNotAnswerAndSavesWhatIsTyped()
    {
        using var temp = new TempFolder();
        TestStation station = Starter(temp, printer: true);
        string stationFile = Path.Combine(temp.File("site"), "stations", "station.json");
        Sites.Edit(stationFile, PackerLine, string.Empty);
        station.View.Initialize();
        Assert.Equal([NoPacker], station.View.SetupGaps);

        SetupViewModel setup = Setup(station);
        await Through(setup, SetupStep.Values);
        var said = new List<string>();
        setup.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SetupViewModel.Problem) && setup.Problem is { } problem)
            {
                said.Add(problem);
            }
        };

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Values, setup.Step);
        Assert.Equal(NoPacker, setup.Problem);

        // Spaces alone print a blank line: still no statement.
        setup.Designer.StationValues.Single().Value = "   ";
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Values, setup.Step);
        Assert.Equal(NoPacker, setup.Problem);
        Assert.Equal([NoPacker, NoPacker], said); // Pressed again, a screen reader says it again (D60).

        setup.Designer.StationValues.Single().Value = "Packed by the Test Kitchen, Testville, ST 00000";
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Printer, setup.Step);
        Assert.Null(setup.Problem);
        Assert.Contains("Packed by the Test Kitchen", File.ReadAllText(stationFile), StringComparison.Ordinal);
        Assert.Empty(station.Session.SetupGaps);
    }

    [Fact]
    public async Task BackAndLeavingKeepWhatWasTypedWithoutAskingForTheRest()
    {
        using var temp = new TempFolder();
        TestStation station = Starter(temp);
        string stationFile = Path.Combine(temp.File("site"), "stations", "station.json");
        station.View.Initialize();
        SetupViewModel setup = Setup(station);
        await Through(setup, SetupStep.Values);

        setup.Designer.StationValues.Single().Value = string.Empty;
        await setup.BackCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.Null(setup.Problem);
        Assert.DoesNotContain("packedBy", File.ReadAllText(stationFile), StringComparison.Ordinal);

        await setup.NextCommand.ExecuteAsync(null);
        setup.Designer.StationValues.Single().Value = "Packed half way";
        Assert.True(await setup.LeaveAsync());
        Assert.Contains("Packed half way", File.ReadAllText(stationFile), StringComparison.Ordinal);

        // Opened again, the setup has the answers as they are.
        SetupViewModel again = Setup(station);
        await Through(again, SetupStep.Values);
        Assert.Equal("Packed half way", again.Designer.StationValues.Single().Value);
    }

    [Fact]
    public async Task TheProductListIsReadAsItIsChosen()
    {
        using var temp = new TempFolder();
        TestStation station = Starter(temp, printer: true);
        string site = temp.File("site");
        station.View.Initialize();
        SetupViewModel setup = Setup(station);
        await Through(setup, SetupStep.Products);

        setup.Designer.ProductsPath = string.Empty;
        Assert.Empty(setup.Designer.ListProducts);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.Equal("\"Label station\" has no product list.", setup.Problem);

        string empty = Path.Combine(site, "sample", "empty.csv");
        File.WriteAllText(empty, "itemNumber,name\n");
        setup.Designer.ChooseList(empty);
        Assert.Equal("sample/empty.csv", setup.Designer.ProductsPath);
        Assert.True(setup.Designer.ListUnread);
        Assert.StartsWith("No products were read from it.", setup.Designer.ListSummary, StringComparison.Ordinal);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.StartsWith("No products could be read from the list.", setup.Problem, StringComparison.Ordinal);

        string other = Path.Combine(site, "sample", "other.csv");
        File.WriteAllText(other, "itemNumber,name,price,uom,fixedWeight\n200001,Plain Oats,3.49,FW,16\n200002,Rolled Oats,3.99,FW,32\n");
        setup.Designer.ChooseList(other);
        Assert.False(setup.Designer.ListUnread);
        Assert.Equal(["Plain Oats", "Rolled Oats"], setup.Designer.ListProducts.Select(p => p.Name));
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Values, setup.Step);
    }

    /// <summary>
    /// The products step is Stations' panel, so it offers a database as Stations does:
    /// nothing is read as the connection and query are typed, Next stays until Test has read
    /// products, and the station's file then names the database.
    /// </summary>
    [Fact]
    public void ADatabaseListIsChosenInTheSetupAndReadOnTest() => OneThread.Run(async () =>
    {
        using var database = new TestDatabase();
        database.Run(
            "CREATE TABLE Inventory (code varchar(10) NOT NULL, name nvarchar(60) NOT NULL, price decimal(6,2) NOT NULL, uom varchar(4) NOT NULL, net_wt varchar(10) NOT NULL)",
            "INSERT INTO Inventory VALUES ('300001', N'Spelt Flour', 6.49, 'FW', '32'), ('300002', N'Rye Flour', 5.99, 'FW', '32')");
        using var temp = new TempFolder();
        TestStation station = Starter(temp, printer: true);
        station.View.Initialize();
        SetupViewModel setup = Setup(station);
        await Through(setup, SetupStep.Products);

        setup.Designer.ProductsSource = "A database";
        setup.Designer.ProductsConnection = database.Connection;
        setup.Designer.ProductsQuery = "SELECT code AS itemNumber, name, price, uom, net_wt AS fixedWeight FROM Inventory ORDER BY code";
        Assert.True(setup.Designer.ListUnread);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.Equal("No products could be read from the list. Not read with these settings yet: press Test.", setup.Problem);

        await setup.Designer.TestListCommand.ExecuteAsync(null);
        Assert.Equal("Read 2 items, with the columns itemNumber, name, price, uom, fixedWeight.", setup.Designer.ListTest);
        Assert.Equal(["Spelt Flour", "Rye Flour"], setup.Designer.ListProducts.Select(p => p.Name));
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Values, setup.Step);

        ProductSourceSpec saved = ConfigLoader.Load(Path.Combine(temp.File("site"), "gumption.jsonc")).Config!.Stations.Single().Products;
        Assert.Equal((ProductSourceKind.Odbc, database.Connection), (saved.Kind, saved.Odbc!.Connection));
    });

    /// <summary>
    /// A computer whose settings name a product file of its own, as an earlier Settings could
    /// set, prints from that, whatever list its station names. The products step says so
    /// where the list is chosen, or a list chosen there would be read and shown while the
    /// computer printed from the other; and it drops the file on request, kept on Next, so
    /// the computer reads the station's list as its others do. The rest of its settings stay.
    /// </summary>
    [Fact]
    public async Task TheProductsStepSaysWhenThisComputerReadsAFileOfItsOwnAndDropsIt()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"));
        string own = Path.Combine(site, "sample", "products.csv");

        TestStation plain = TestStation.Own(temp.File("plain"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png } });
        plain.View.Initialize();
        SetupViewModel setup = Setup(plain);
        await Through(setup, SetupStep.Products);
        Assert.Null(setup.Designer.ItemsNote);

        TestStation mine = TestStation.Own(temp.File("mine"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png }, ItemsPath = own });
        mine.View.Initialize();
        setup = Setup(mine);
        await Through(setup, SetupStep.Products);
        Assert.Equal(
            $"This computer reads a product file of its own in place of the list here, {own}, as an earlier Gumption's Settings set it: its labels and its preview show that file's products. The station's other computers read the list here.",
            setup.Designer.ItemsNote);
        Assert.Equal(own, mine.Session.Station!.Products.Path); // as the note says
        Assert.Contains(
            System.Xml.Linq.XDocument.Load(Path.Combine(Repo.Root, "src", "Gumption.Station", "ProductListPanel.xaml")).Descendants(),
            e => e.Name.LocalName == "TextBlock" && (string?)e.Attribute("Text") == "{Binding ItemsNote}");

        setup.Designer.UseStationListCommand.Execute(null);
        Assert.Null(setup.Designer.ItemsNote);
        Assert.True(setup.Designer.HasLocalChanges);
        Assert.Equal(own, LocalSettings.Load(mine.SettingsPath, out _).ItemsPath); // not until Next

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Values, setup.Step);
        LocalSettings kept = LocalSettings.Load(mine.SettingsPath, out _);
        Assert.Equal((null, PrinterOutput.Png), (kept.ItemsPath, kept.Printer!.Output));
        Assert.Equal(SampleProducts.ListPath, mine.Session.Station!.Products.Path);
    }

    [Fact]
    public async Task TheStarterAsShippedIsAskedForItsListOrTheSampleAndItsPackerLine()
    {
        using var temp = new TempFolder();
        string site = Sites.CopyStarter(temp.File("site"), setUp: false);
        string stationFile = Path.Combine(site, "stations", "station.json");
        var station = TestStation.Own(temp.File("station"), Path.Combine(site, "gumption.jsonc"), new LocalSettings { Printer = new PrinterProfile { Output = PrinterOutput.Png } });
        station.View.Initialize();
        Assert.Equal(["\"Label station\" has no product list.", NoPacker], station.View.SetupGaps);

        SetupViewModel setup = Setup(station);
        await Through(setup, SetupStep.Products);
        Assert.True(setup.Designer.CanUseSample);
        Assert.Empty(setup.Designer.ListProducts);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal("\"Label station\" has no product list.", setup.Problem);

        // A column named for another list is let go: the sample's are named for the fields.
        setup.Designer.StationColumns.Single(c => c.Field == "name").Column = "title";
        int remade = 0;
        setup.Designer.Encodings.CollectionChanged += (_, _) => remade++;
        setup.Designer.UseSampleCommand.Execute(null);
        Assert.Equal(0, remade); // made again, the encoding chosen in it is lost on screen
        Assert.Equal("utf-8", setup.Designer.ProductsEncoding);
        Assert.Equal(SampleProducts.ListPath, setup.Designer.ProductsPath);
        Assert.All(setup.Designer.StationColumns, c => Assert.Equal(string.Empty, c.Column));
        Assert.Equal(["Roasted Salted Almonds", "Trail Mix", "Dark Chocolate Pretzels", "Gift Box"], setup.Designer.ListProducts.Select(p => p.Name));

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Values, setup.Step);
        Assert.Equal(string.Empty, setup.Designer.StationValues.Single().Value);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(NoPacker, setup.Problem);

        setup.Designer.StationValues.Single().Value = Repo.TestPacker;
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Printer, setup.Step);
        Assert.True(station.Session.Ready, string.Join(" ", station.Session.SetupGaps));
        string saved = File.ReadAllText(stationFile);
        Assert.Contains("\"path\": \"sample/products.csv\"", saved, StringComparison.Ordinal);
        Assert.Contains(PackerLine, saved, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASiteWithoutTheSampleDoesNotOfferIt()
    {
        using var temp = new TempFolder();
        TestStation station = Starter(temp, printer: true);
        Directory.Delete(Path.Combine(temp.File("site"), "sample"), recursive: true);
        Sites.Edit(Path.Combine(temp.File("site"), "stations", "station.json"), "\"path\": \"sample/products.csv\"", "\"path\": \"\"");
        station.View.Initialize();
        SetupViewModel setup = Setup(station);

        await Through(setup, SetupStep.Products);

        Assert.False(setup.Designer.CanUseSample);
    }

    [Fact]
    public async Task ANewStationIsNamedFirstAndThisComputerBecomesIt()
    {
        using var temp = new TempFolder();
        TestStation station = Starter(temp, printer: true);
        station.View.Initialize();
        SetupViewModel setup = Setup(station);
        await Through(setup, SetupStep.Station);
        Assert.True(setup.CanAddStation);

        setup.AddStationCommand.Execute(null);
        Assert.Equal("Type the new station's name first: its id is made from it, and never changes.", setup.Problem);
        Assert.Single(setup.Designer.Stations);

        setup.NewStationName = "  Back Counter ";
        setup.AddStationCommand.Execute(null);
        Assert.Null(setup.Problem);
        Assert.Equal(string.Empty, setup.NewStationName);
        Assert.Equal("back-counter", setup.Designer.SelectedStation?.Id);
        Assert.Equal("Back Counter", setup.Designer.SelectedStation?.Name);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.Equal("back-counter", LocalSettings.Load(station.SettingsPath, out _).Station);
        Assert.Equal("back-counter", station.Session.Station?.Id);
        Assert.True(File.Exists(Path.Combine(temp.File("site"), "stations", "back-counter.json")));

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal("\"Back Counter\" has no product list.", setup.Problem);
    }

    [Fact]
    public async Task OfSeveralStationsAComputerThatDidNotChooseIsAskedWhich()
    {
        using var temp = new TempFolder();
        string site = Copy(TwoStores, temp.File("site"));
        string config = Path.Combine(site, "gumption.jsonc");
        Sites.Edit(config, "\"defaultStation\": \"north\",", string.Empty);
        string own = Path.Combine(site, "items", "south.csv");
        var station = TestStation.Own(temp.File("station"), config, new LocalSettings { ItemsPath = own });
        station.View.Initialize();
        Assert.Equal(["This computer has not chosen which of the site's 2 stations it is."], station.View.SetupGaps);
        Assert.Null(station.Session.Station);

        SetupViewModel setup = Setup(station);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Station, setup.Step);
        setup.Designer.SelectedStation = setup.Designer.Stations.Single(s => s.Id == "south");

        await setup.NextCommand.ExecuteAsync(null);

        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.Equal("south", LocalSettings.Load(station.SettingsPath, out _).Station);
        Assert.True(station.Session.Ready, string.Join(" ", station.Session.SetupGaps));

        // The products step reads this computer's settings as just saved: south is its
        // station now, so the panel says it prints from the file of its own.
        Assert.Contains(own, setup.Designer.ItemsNote, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AComputerFollowingASharedSetupIsNotAskedForWhatThatSetupHolds()
    {
        using var temp = new TempFolder();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string desk = Sites.CopyStarter(temp.File("desk"));
        Sites.Edit(Path.Combine(desk, "stations", "station.json"), PackerLine, string.Empty);
        PublishResult published = await Sites.Publish(share, desk, null, by: "the desk");
        Assert.True(published.Outcome == PublishOutcome.Published, published.Message);

        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(share));
        station.View.Initialize();
        Assert.Equal([NoPacker, NoPrinter], station.View.SetupGaps);
        SetupViewModel setup = Setup(station);

        Assert.True(setup.IsFollowing);
        Assert.False(setup.CanAddStation);
        Assert.Equal(
            ["1. What this computer is for", "2. Where the setup comes from", "3. Which station this is", "4. The printer", "5. A test label", "6. A settings PIN"],
            setup.Steps.Select(s => s.ToString()));
        Assert.Contains(share, setup.SourceText, StringComparison.Ordinal);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Station, setup.Step);
        Assert.Equal([$"{NoPacker} It is set where the shared setup is published, on a Design screen that publishes it."], setup.SharedGaps);

        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Printer, setup.Step);
        Assert.Equal("Step 4 of 6: The printer", setup.StepHeading);
        setup.Settings!.Output = PrinterOutput.Png;
        await setup.NextCommand.ExecuteAsync(null);
        await setup.NextCommand.ExecuteAsync(null);
        await setup.NextCommand.ExecuteAsync(null);

        Assert.True(setup.IsFinished);
        Assert.Equal([NoPacker], station.Session.SetupGaps.Select(g => g.Message));
    }

    /// <summary>A computer that has just copied the starter, with pictures chosen for its printer when <paramref name="printer"/>.</summary>
    private static TestStation Starter(TempFolder temp, bool printer = false) =>
        printer
            ? TestStation.Starter(temp.File("station"), temp.File("site"))
            : TestStation.Own(temp.File("station"), Path.Combine(Sites.CopyStarter(temp.File("site")), "gumption.jsonc"));

    /// <summary>The setup of a computer that prints, past the first step, which asks what it is for (D45).</summary>
    private static SetupViewModel Setup(TestStation station)
    {
        var setup = new SetupViewModel(station.Session, station.Design());
        setup.SelectedUse = setup.Uses.Single(u => u.Use == ComputerUse.Print);
        setup.NextCommand.ExecuteAndWait();
        return setup;
    }

    /// <summary>Next from the start until <paramref name="step"/>, each step answered as the files have it.</summary>
    private static async Task Through(SetupViewModel setup, SetupStep step)
    {
        while (setup.Step != step)
        {
            SetupStep was = setup.Step;
            await setup.NextCommand.ExecuteAsync(null);
            Assert.True(setup.Step != was, $"stayed on {was}: {setup.Problem}");
        }
    }

    private static string Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        return to;
    }
}
