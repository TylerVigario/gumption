using System.Text.Json;
using Gumption.Configuration;
using Gumption.Data;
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
        Assert.Equal((true, (string?)null, "None kept on this computer yet.", false), (design.AsksDatabasePassword, design.DatabasePasswordNote, design.DatabasePasswordHint, design.HasSavedDatabasePassword));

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
        Assert.Equal((string.Empty, false, true, "Kept on this computer."), (design.NewDatabasePassword, design.HasLocalChanges, design.HasSavedDatabasePassword, design.DatabasePasswordHint));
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
        var asked = new List<string>();
        design.Confirm = question => { asked.Add(question); return asked.Count > 1; };
        design.ForgetDatabasePasswordCommand.Execute(null);
        Assert.True(design.HasSavedDatabasePassword); // asked first, and the answer was no
        design.ForgetDatabasePasswordCommand.Execute(null);
        Assert.Equal(("None kept on this computer yet.", false, false), (design.DatabasePasswordHint, design.HasSavedDatabasePassword, design.HasLocalChanges));
        Assert.Null(LocalSettings.Load(settingsFile, out _).DatabasePassword); // at once, with no Save
        Assert.Equal(2, asked.Count(q => q.StartsWith("Forget the database password this computer keeps?", StringComparison.Ordinal)));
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
        Assert.Equal("The password is not kept yet: press Keep password.", setup.Designer.PasswordTested);
        await setup.NextCommand.ExecuteAsync(null);
        Assert.NotEqual(SetupStep.Products, setup.Step);
        Assert.Null(setup.Designer.PasswordTested);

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

    /// <summary>
    /// A password kept on Stations with nothing else changed is what the station reads with
    /// from then on. Its own checks go on with the password it loaded with, so it has to load
    /// again, which the station screen does when Stations says something was saved.
    /// </summary>
    [Fact]
    public void AStationReadsWithThePasswordKeptOnStations() => OneThread.Run(async () =>
    {
        const string password = "correct horse";
        using var database = new TestDatabase();
        using var temp = new TempFolder();
        TestStation station = ReadingWith(database, temp, password);
        Assert.False(station.Session.ItemsFromCopy);

        Keep(station, null);
        station.View.ReloadCommand.ExecuteAndWait();
        Assert.True(station.Session.ItemsFromCopy);

        DesignerViewModel stations = station.Design();
        stations.Start(null);
        stations.NewDatabasePassword = password;
        await stations.SaveCommand.ExecuteAsync(null);
        await station.View.CheckSourcesAsync();
        Assert.True(station.Session.ItemsFromCopy); // it loaded with none, and checks with none

        Assert.True(stations.SavedAny);
        station.View.ReloadCommand.ExecuteAndWait();
        Assert.False(station.Session.ItemsFromCopy);
    });

    /// <summary>
    /// What is typed as the password is never dropped without a word: it is there after another
    /// station is looked at and after everything is read again, and closing asks about it.
    /// </summary>
    [Fact]
    public void ATypedPasswordIsNotLostWithoutAsking() => OneThread.Run(async () =>
    {
        using var temp = new TempFolder();
        TestStation station = Registers(temp);
        DesignerViewModel stations = station.Design();
        var asked = new List<string>();
        stations.Confirm = question => { asked.Add(question); return false; };
        stations.Start(null);
        Assert.True(stations.ConfirmClose());
        Assert.Null(stations.KeepsOpen);

        stations.NewDatabasePassword = "correct horse";
        stations.SelectedStation = stations.Stations.Single(s => s.Id == "south");
        stations.SelectedStation = stations.Stations.Single(s => s.Id == "north");
        Assert.Equal("correct horse", stations.NewDatabasePassword);
        await stations.ReloadAsync();
        Assert.Equal("correct horse", stations.NewDatabasePassword);
        Assert.Empty(asked);

        Assert.False(stations.ConfirmClose());
        stations.StationName = "North counter";
        Assert.False(stations.MayLeave("Open the setup"));
        Assert.Equal(
            [
                "The database password you typed is not kept yet. Close without keeping it?",
                "There are unsaved changes, and the database password you typed is not kept yet. Open the setup without saving?",
            ],
            asked);
    });

    /// <summary>
    /// Keep password keeps it at once, in this computer's settings alone, whatever else is
    /// not saved: nothing of the station is written, which on a shared setup would publish.
    /// One already kept is shown as kept, stays in use while another is typed, and is still
    /// there when that is given up.
    /// </summary>
    [Fact]
    public void KeepPasswordKeepsItAtOnceAndNothingElse() => OneThread.Run(() =>
    {
        using var temp = new TempFolder();
        TestStation station = Registers(temp);
        string Kept() => SecretStore.Unprotect(LocalSettings.Load(station.SettingsPath, out _).DatabasePassword, SecretUse.Database)!;

        DesignerViewModel stations = station.Design();
        stations.Start(null);
        stations.StationName = "North counter";
        Assert.Equal((true, false, false), (stations.TypesDatabasePassword, stations.CanLeaveDatabasePassword, stations.KeepDatabasePasswordCommand.CanExecute(null)));
        stations.NewDatabasePassword = "correct horse";
        Assert.Equal("Not kept yet: press Keep password.", stations.DatabasePasswordHint);
        stations.KeepDatabasePasswordCommand.Execute(null);
        Assert.Equal(("correct horse", "Kept on this computer.", string.Empty, false), (Kept(), stations.DatabasePasswordHint, stations.NewDatabasePassword, stations.TypesDatabasePassword));
        Assert.Equal((true, true), (stations.IsDirty, stations.SavedAny)); // the name still waits for Save
        Assert.DoesNotContain(Directory.EnumerateFiles(Path.GetDirectoryName(stations.ConfigPath)!, "*.json*", SearchOption.AllDirectories), f => File.ReadAllText(f).Contains("North counter", StringComparison.Ordinal));

        stations.ChangeDatabasePasswordCommand.Execute(null);
        Assert.Equal((true, true), (stations.TypesDatabasePassword, stations.CanLeaveDatabasePassword));
        stations.NewDatabasePassword = "battery";
        Assert.StartsWith("Not kept yet: press Keep password. Until then", stations.DatabasePasswordHint, StringComparison.Ordinal);
        stations.LeaveDatabasePasswordCommand.Execute(null);
        Assert.Equal(("correct horse", "Kept on this computer.", string.Empty, false), (Kept(), stations.DatabasePasswordHint, stations.NewDatabasePassword, stations.TypesDatabasePassword));

        // Settings that are lost, their copy too, are left as they are, and what was typed stays.
        File.WriteAllText(station.SettingsPath, "{ damaged");
        File.Delete(LocalSettings.CopyOf(station.SettingsPath));
        stations.NewDatabasePassword = "battery";
        stations.KeepDatabasePasswordCommand.Execute(null);
        Assert.StartsWith("Not done: this computer's settings cannot be read, so they were not changed", stations.DatabasePasswordHint, StringComparison.Ordinal);
        Assert.Equal(("battery", "{ damaged"), (stations.NewDatabasePassword, File.ReadAllText(station.SettingsPath)));
        return Task.CompletedTask;
    });

    /// <summary>
    /// A station that cannot sign in to its database prints from its copy, and says that the
    /// sign-in is why and where the password is entered, for as long as it is so. A database
    /// that is only out of reach is not said to be the password's doing.
    /// </summary>
    [Fact]
    public void TheStationSaysItsSignInWasRefused() => OneThread.Run(async () =>
    {
        const string password = "correct horse";
        using var database = new TestDatabase();
        using var temp = new TempFolder();
        TestStation station = ReadingWith(database, temp, password);
        Assert.Equal(string.Empty, station.View.SignInProblem);

        foreach ((string? kept, DatabaseSignIn problem, string said) in new[]
        {
            (null, DatabaseSignIn.NoPassword, "This computer keeps no database password. Products and prices are as of "),
            (SecretStore.Protect("another", SecretUse.Database), DatabaseSignIn.Refused, "The database refused this computer's user name or password. Products and prices are as of "),
            ("dpapi:AAAA", DatabaseSignIn.Unreadable, "This computer cannot read the database password it keeps. Products and prices are as of "),
        })
        {
            Keep(station, kept);
            station.View.ReloadCommand.ExecuteAndWait();
            Assert.True(station.Session.Ready);
            Assert.Equal(problem, station.Session.ItemsSignIn);
            Assert.StartsWith(said, station.View.SignInProblem, StringComparison.Ordinal);
            Assert.Equal(new LoadFix(FixScreen.Stations, station.Session.Station!.Id, StationSection.List, StationPart.ProductList, Password: true), station.View.SignInFix);
            Assert.DoesNotContain("copy", station.View.StatusMessage, StringComparison.Ordinal); // the line above it says so
        }

        // That line has the list's age, which is said again only once no label prints for it (D86).
        station.Clock.Now += TimeSpan.FromHours(30);
        await station.View.CheckSourcesAsync();
        Assert.Equal(string.Empty, station.View.AgeNote);
        station.Clock.Now += TimeSpan.FromDays(7);
        await station.View.CheckSourcesAsync();
        Assert.True(station.View.AgeHolds);
        Assert.EndsWith("No label prints until it is read again.", station.View.AgeNote, StringComparison.Ordinal);

        Keep(station, SecretStore.Protect(password, SecretUse.Database));
        station.View.ReloadCommand.ExecuteAndWait();
        Assert.Equal((string.Empty, false), (station.View.SignInProblem, station.Session.ItemsFromCopy));
        Assert.Null(station.View.SignInFix);

        // The user's password is changed at the database while the station runs: its next check finds out.
        database.ChangePassword("changed since");
        await station.View.CheckSourcesAsync();
        Assert.StartsWith("The database refused this computer's user name or password", station.View.SignInProblem, StringComparison.Ordinal);
        database.ChangePassword(password);
        await station.View.CheckSourcesAsync();
        Assert.Equal(string.Empty, station.View.SignInProblem);
    });

    /// <summary>Two stations whose lists are a register's, through a data source no computer here has; this computer is the first.</summary>
    private static TestStation Registers(TempFolder temp)
    {
        var running = new RunningStation(temp);
        string odbc = $"\"kind\": \"odbc\", \"odbc\": {{ \"connection\": \"{Register}\", \"query\": \"SELECT code FROM Inventory\" }},";
        Sites.Edit(Path.Combine(running.Site, "gumption.jsonc"), "\"path\": \"items/north.csv\",", odbc);
        Sites.Edit(Path.Combine(running.Site, "gumption.jsonc"), "\"path\": \"items/south.csv\",", odbc);
        return running.Start(loads: false).Station;
    }

    /// <summary>A station whose list is a database's, read as a user with <paramref name="password"/>, which its computer keeps: it has read it once, so it has a copy.</summary>
    private static TestStation ReadingWith(TestDatabase database, TempFolder temp, string password)
    {
        database.Run(
            "CREATE TABLE Inventory (code varchar(10) NOT NULL, name nvarchar(60) NOT NULL, price decimal(6,2) NOT NULL, uom varchar(4) NOT NULL, net_wt varchar(10) NOT NULL, template varchar(4) NOT NULL, ingredients nvarchar(200) NOT NULL)",
            "INSERT INTO Inventory VALUES ('100001', N'Salted Almonds', 7.49, 'FW', '7', 'A', N''), ('100002', N'Honey Cashews', 8.99, 'FW', '8', 'A', N'')");
        string odbc = JsonSerializer.Serialize(new { connection = database.Reader(password), query = "SELECT code, name, price, uom, net_wt, template, ingredients FROM Inventory ORDER BY code" });
        var running = new RunningStation(temp);
        Sites.Edit(Path.Combine(running.Site, "gumption.jsonc"), "\"path\": \"items/north.csv\",", $"\"kind\": \"odbc\", \"odbc\": {odbc},");
        running.Start(loads: false);
        Keep(running.Station, SecretStore.Protect(password, SecretUse.Database));
        running.Station.View.ReloadCommand.ExecuteAndWait();
        Assert.True(running.Session.Ready, string.Join(" ", running.Session.Issues.Select(i => i.Message)));
        return running.Station;
    }

    /// <summary>What the computer's settings keep as its database password, put there as another screen would.</summary>
    private static void Keep(TestStation station, string? stored)
    {
        LocalSettings settings = LocalSettings.Load(station.SettingsPath, out _);
        settings.DatabasePassword = stored;
        settings.Save(station.SettingsPath);
    }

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
