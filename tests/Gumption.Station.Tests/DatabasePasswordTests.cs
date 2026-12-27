using System.Text.Json;
using Gumption.Configuration;
using Gumption.Sharing;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// What a computer keeps of its station's product list: the password of the database user
/// the station's connection names. It is entered in the product list panel, in the guided
/// setup or on Stations, and kept encrypted in this computer's own settings, never in
/// the station's file, which every computer shares in plain text. Settings holds nothing of
/// the list, and keeps what the panel saved.
/// </summary>
public sealed class DatabasePasswordTests
{
    private const string Register = "DSN=Gumption Test Register;UID=reader";

    /// <summary>
    /// A station whose list cannot be read, with no copy to print from, is not ready. Its
    /// guided setup's products step says why, and Next stays there until a list is read; the
    /// list chosen there is the station's, and the station is ready once it is saved.
    /// </summary>
    [Fact]
    public async Task AStationThatCannotReadItsListIsPutRightInItsSetup()
    {
        using var temp = new TempFolder();
        var running = new RunningStation(temp);
        string moved = temp.File("north.csv");
        File.Move(running.Items, moved);
        running.Start(loads: false);
        Assert.False(running.Session.Ready);
        Assert.Contains(running.Session.Issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".products", StringComparison.Ordinal));

        SetupViewModel setup = await AtProducts(running.Station);
        Assert.True(setup.Designer.ListUnread);
        Assert.StartsWith("It cannot be read: ", setup.Designer.ListSummary, StringComparison.Ordinal);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);

        setup.Designer.ChooseList(moved);
        Assert.False(setup.Designer.ListUnread);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.NotEqual(SetupStep.Products, setup.Step);
        Assert.True(running.Session.Ready, string.Join(" ", running.Session.Issues.Select(i => i.Message)));
        Assert.Contains(running.Session.Products, p => p.Code == "100001");
    }

    /// <summary>
    /// The panel asks for a database password only for this computer's own station reading a
    /// database, keeps it encrypted on Save without touching the site, and forgets it when
    /// told to. Test reads with the password as typed; the data source here is one no
    /// computer has, which ODBC refuses at once. Settings, saved after, keeps the password,
    /// and another station's is said to be kept by its own computers.
    /// </summary>
    [Fact]
    public void TheDatabasePasswordIsEnteredInThePanelAndKeptEncrypted() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        var running = new RunningStation(temp);
        string configFile = Path.Combine(running.Site, "gumption.jsonc");
        string odbc = $"\"kind\": \"odbc\", \"odbc\": {{ \"connection\": \"{Register}\", \"query\": \"SELECT code FROM Inventory\" }},";
        Sites.Edit(configFile, "\"path\": \"items/north.csv\",", odbc);
        Sites.Edit(configFile, "\"path\": \"items/south.csv\",", odbc);
        string site = File.ReadAllText(configFile);
        running.Start(loads: false);
        string settingsFile = running.Station.SettingsPath;

        DesignerViewModel design = running.Station.Design();
        design.Start(null);
        Assert.Equal("north", design.SelectedStation!.Id);
        Assert.Equal((true, (string?)null, "None saved on this computer.", false), (design.AsksDatabasePassword, design.DatabasePasswordNote, design.DatabasePasswordHint, design.HasSavedDatabasePassword));

        design.NewDatabasePassword = "correct horse";
        Assert.True(design.HasLocalChanges);
        await design.TestListCommand.ExecuteAsync(null);
        Assert.StartsWith("Not read: ", design.ListTest, StringComparison.Ordinal);
        Assert.EndsWith("(SQLSTATE IM002)", design.ListTest, StringComparison.Ordinal); // read with it: nothing said of a password missing

        await design.SaveCommand.ExecuteAsync(null);
        Assert.Equal($"Saved this computer's own settings in {settingsFile}.", design.Status);
        Assert.DoesNotContain("correct horse", File.ReadAllText(settingsFile), StringComparison.Ordinal);
        LocalSettings kept = LocalSettings.Load(settingsFile, out _);
        Assert.Equal(("correct horse", "north"), (SecretStore.Unprotect(kept.DatabasePassword, SecretUse.Database), kept.Station));
        Assert.Equal((string.Empty, false, true, "Saved on this computer; type to replace it."), (design.NewDatabasePassword, design.HasLocalChanges, design.HasSavedDatabasePassword, design.DatabasePasswordHint));
        Assert.Equal(site, File.ReadAllText(configFile)); // the site is not this computer's to keep it in

        // Settings holds nothing of the list, and saving it keeps what the panel saved.
        var settings = new SettingsViewModel(running.Session);
        Assert.DoesNotContain("Product list", settings.Sections);
        Assert.True(settings.TrySave(), settings.Status);
        Assert.Equal(kept.DatabasePassword, LocalSettings.Load(settingsFile, out _).DatabasePassword);

        design.SelectedStation = design.Stations.Single(s => s.Id == "south");
        Assert.False(design.AsksDatabasePassword);
        Assert.Equal("If the database user needs a password, each computer at this station keeps its own, encrypted for that computer: enter it on each, in its guided setup or on Stations there.", design.DatabasePasswordNote);

        design.SelectedStation = design.Stations.Single(s => s.Id == "north");
        design.ForgetDatabasePasswordCommand.Execute(null);
        Assert.Equal(("None saved on this computer.", false, true), (design.DatabasePasswordHint, design.HasSavedDatabasePassword, design.HasLocalChanges));
        Assert.NotNull(LocalSettings.Load(settingsFile, out _).DatabasePassword); // not until Save
        await design.SaveCommand.ExecuteAsync(null);
        Assert.Null(LocalSettings.Load(settingsFile, out _).DatabasePassword);
    });

    /// <summary>
    /// A station reading a database whose user needs a password cannot read it until the
    /// password is entered: its setup's products step says so on Test, stays until the list
    /// is read, reads it with the password as typed, and once Next keeps the password the
    /// station prints from the database.
    /// </summary>
    [Fact]
    public void AStationReadsItsDatabaseOnceItsPasswordIsEnteredInItsSetup() => OneThread.Run(async () =>
    {
        using var database = new TestDatabase();
        database.Run(
            "CREATE TABLE Inventory (code varchar(10) NOT NULL, name nvarchar(60) NOT NULL, price decimal(6,2) NOT NULL, uom varchar(4) NOT NULL, net_wt varchar(10) NOT NULL, template varchar(4) NOT NULL, ingredients nvarchar(200) NOT NULL)",
            "INSERT INTO Inventory VALUES ('100001', N'Salted Almonds', 7.49, 'FW', '7', 'A', N''), ('100002', N'Honey Cashews', 8.99, 'FW', '8', 'A', N'')");
        const string password = "p}a;s=s{w'ord";
        string connection = database.Reader(password);
        using var temp = new TempFolder();
        var running = new RunningStation(temp);
        string odbc = JsonSerializer.Serialize(new { connection, query = "SELECT code, name, price, uom, net_wt, template, ingredients FROM Inventory ORDER BY code" });
        Sites.Edit(Path.Combine(running.Site, "gumption.jsonc"), "\"path\": \"items/north.csv\",", $"\"kind\": \"odbc\", \"odbc\": {odbc},");

        running.Start(loads: false);
        Assert.False(running.Session.Ready);
        Assert.Contains(running.Session.Issues, i => i.Message.Contains("Login failed", StringComparison.Ordinal));

        SetupViewModel setup = await AtProducts(running.Station);
        Assert.True(setup.Designer.AsksDatabasePassword);
        await setup.Designer.TestListCommand.ExecuteAsync(null);
        Assert.EndsWith("This computer keeps no password for its database user: type it under Database password, and Test again.", setup.Designer.ListTest, StringComparison.Ordinal);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);

        setup.Designer.NewDatabasePassword = password;
        await setup.Designer.TestListCommand.ExecuteAsync(null);
        Assert.Equal("Read 2 items, with the columns code, name, price, uom, net_wt, template, ingredients.", setup.Designer.ListTest);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.NotEqual(SetupStep.Products, setup.Step);

        Assert.Equal(password, SecretStore.Unprotect(LocalSettings.Load(running.Station.SettingsPath, out _).DatabasePassword, SecretUse.Database));
        Assert.True(running.Session.Ready, string.Join(" ", running.Session.Issues.Select(i => i.Message)));
        Assert.Equal(["Salted Almonds", "Honey Cashews"], running.Session.Products.Select(p => p.Name));
    });

    /// <summary>
    /// A computer following a shared setup is not asked for its station's products, which are
    /// changed where the setup is published (D15), except for the one thing it keeps of them:
    /// the password of the database user its station's connection names. The products step
    /// shows the shared list as it is, asks for the password and a Test, and keeps the
    /// password on Next without publishing anything.
    /// </summary>
    [Fact]
    public void AComputerFollowingASharedSetupIsAskedOnlyForItsDatabasePassword() => OneThread.Run(async () =>
    {
        using var database = new TestDatabase();
        database.Run(
            "CREATE TABLE Inventory (code varchar(10) NOT NULL, name nvarchar(60) NOT NULL)",
            "INSERT INTO Inventory VALUES ('300001', N'Spelt Flour')");
        const string password = "correct horse";
        string connection = database.Reader(password);
        using var temp = new TempFolder();
        string share = Directory.CreateDirectory(temp.File("share")).FullName;
        string desk = Sites.CopyStarter(temp.File("desk"));
        LabelConfig config = ConfigLoader.Load(Path.Combine(desk, "gumption.jsonc")).Config!;
        StationProfile shared = config.Stations.Single();
        shared.Products = new ProductSourceSpec
        {
            Kind = ProductSourceKind.Odbc,
            Odbc = new OdbcSpec { Connection = connection, Query = "SELECT code AS itemNumber, name FROM Inventory" },
        };
        StationStore.Save(config, shared);
        PublishResult published = await Sites.Publish(share, desk, null, by: "the desk");
        Assert.True(published.Outcome == PublishOutcome.Published, published.Message);

        TestStation station = TestStation.Following(temp.File("station"), Sites.Folder(share));
        station.View.Initialize();
        SetupViewModel setup = new(station.Session, station.Design());
        setup.SelectedUse = setup.Uses.Single(u => u.Use == ComputerUse.Print);
        Assert.Equal(
            ["1. What this computer is for", "2. Where the setup comes from", "3. Which station this is", "4. The station's products", "5. The printer", "6. A test label", "7. A settings PIN"],
            setup.Steps.Select(s => s.ToString()));

        await setup.NextCommand.ExecuteAsync(null);
        await setup.NextCommand.ExecuteAsync(null);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Products, setup.Step);
        Assert.False(setup.Designer.CanChangeList);
        Assert.Equal("The shared setup's list, changed where the shared setup is published. This computer keeps only the password of its database user: enter it below, then Test.", setup.Designer.FollowedListNote);
        Assert.True(setup.Designer.AsksDatabasePassword);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.StartsWith("No products could be read from the list. It cannot be read: ", setup.Problem, StringComparison.Ordinal); // read once, as the screen first shows it
        Assert.Contains("Login failed", setup.Problem, StringComparison.Ordinal);
        Assert.Equal(SetupStep.Products, setup.Step);

        setup.Designer.NewDatabasePassword = password;
        await setup.Designer.TestListCommand.ExecuteAsync(null);
        Assert.Equal(["Spelt Flour"], setup.Designer.ListProducts.Select(p => p.Name));
        await setup.NextCommand.ExecuteAsync(null);
        Assert.Equal(SetupStep.Printer, setup.Step);
        Assert.Equal($"Saved this computer's own settings in {station.SettingsPath}.", setup.Designer.Status);
        Assert.Equal(password, SecretStore.Unprotect(LocalSettings.Load(station.SettingsPath, out _).DatabasePassword, SecretUse.Database));
    });

    /// <summary>The guided setup, moved on from its first step to its products step.</summary>
    private static async Task<SetupViewModel> AtProducts(TestStation station)
    {
        SetupViewModel setup = new(station.Session, station.Design());
        while (setup.Step != SetupStep.Products)
        {
            SetupStep was = setup.Step;
            await setup.NextCommand.ExecuteAsync(null);
            Assert.True(setup.Step != was, $"stayed on {was}: {setup.Problem}");
        }

        return setup;
    }
}
