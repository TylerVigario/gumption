using System.Text.Json;
using Gumption.Configuration;
using Gumption.Station.ViewModels;
using Gumption.Tests;
using Xunit;

namespace Gumption.Station.Tests;

/// <summary>
/// A database user's password is this computer's: entered in Settings, under Product list, kept
/// encrypted for this computer, and tested there before it is saved. A station that cannot
/// read its list still opens Settings, where what reads it is corrected.
/// </summary>
public sealed class DatabasePasswordTests
{
    private const string Register = "DSN=Gumption Test Register;UID=reader";

    /// <summary>A station whose list cannot be read, with no copy to print from, is not ready, and its Settings open to say where the list is.</summary>
    [Fact]
    public void AStationThatCannotReadItsListStillOpensSettings()
    {
        using var temp = new TempFolder();
        var running = new RunningStation(temp);
        string moved = temp.File("north.csv");
        File.Move(running.Items, moved);
        running.Start(loads: false);
        Assert.False(running.Session.Ready);
        Assert.Contains(running.Session.Issues, i => i.Severity == IssueSeverity.Error && i.Where.EndsWith(".products", StringComparison.Ordinal));

        var settings = new SettingsViewModel(running.Session) { ItemsPath = moved };
        Assert.True(settings.TrySave(), settings.Status);

        Assert.True(running.Session.Ready);
        Assert.Contains(running.Session.Products, p => p.Code == "100001");
    }

    /// <summary>
    /// Settings asks for a database password only for a station reading a database, says which
    /// database, keeps the password encrypted on Save, and forgets it when told to. Test reads
    /// with the password as typed; the data source here is one no computer has, which ODBC
    /// refuses at once.
    /// </summary>
    [Fact]
    public async Task TheDatabasePasswordIsEnteredInSettingsAndKeptEncrypted()
    {
        using var temp = new TempFolder();
        var running = new RunningStation(temp);
        string configFile = Path.Combine(running.Site, "gumption.jsonc");
        Sites.Edit(configFile, "\"path\": \"items/south.csv\",", $"\"kind\": \"odbc\", \"odbc\": {{ \"connection\": \"{Register}\", \"query\": \"SELECT code FROM Inventory\" }},");
        running.Start();

        var settings = new SettingsViewModel(running.Session);
        Assert.Equal("north", settings.SelectedStation!.Id);
        Assert.False(settings.ReadsDatabase);

        settings.SelectedStation = settings.Stations.Single(s => s.Id == "south");
        Assert.True(settings.ReadsDatabase);
        Assert.Equal($"South Store reads its products from a database: {Register}", settings.StationListNote);
        Assert.StartsWith("Only to print from a file in place of the database, on this computer alone", settings.OwnFileHelp, StringComparison.Ordinal);
        Assert.Equal(("None saved", false), (settings.DatabasePasswordHint, settings.HasSavedDatabasePassword));
        settings.ItemsPath = @"C:\Lists\south.csv";
        Assert.False(settings.ReadsDatabase);
        Assert.Equal($"South Store reads its products from a database: {Register}", settings.StationListNote);
        settings.ItemsPath = string.Empty;

        settings.NewDatabasePassword = "correct horse";
        await settings.TestListCommand.ExecuteAsync(null);
        Assert.StartsWith("Not read: ", settings.ListTest, StringComparison.Ordinal);
        Assert.EndsWith("(SQLSTATE IM002)", settings.ListTest, StringComparison.Ordinal);

        Assert.True(settings.TrySave(), settings.Status);
        string file = File.ReadAllText(running.Station.SettingsPath);
        Assert.DoesNotContain("correct horse", file, StringComparison.Ordinal);
        string saved = LocalSettings.Load(running.Station.SettingsPath, out _).DatabasePassword!;
        Assert.Equal("correct horse", SecretStore.Unprotect(saved, SecretUse.Database));

        // The station is now the one reading the database, which it cannot: Settings still opens.
        Assert.False(running.Session.Ready);
        settings = new SettingsViewModel(running.Session);
        Assert.Equal(("south", "Saved; type to replace it", true), (settings.SelectedStation!.Id, settings.DatabasePasswordHint, settings.HasSavedDatabasePassword));
        Assert.True(settings.TrySave(), settings.Status);
        Assert.Equal(saved, LocalSettings.Load(running.Station.SettingsPath, out _).DatabasePassword);

        settings.ForgetDatabasePassword();
        Assert.Equal(("None saved", false), (settings.DatabasePasswordHint, settings.HasSavedDatabasePassword));
        Assert.True(settings.TrySave(), settings.Status);
        Assert.Null(LocalSettings.Load(running.Station.SettingsPath, out _).DatabasePassword);
    }

    /// <summary>
    /// Settings says where the chosen station's products come from, which the Design screen
    /// sets for every computer at it, and that a file chosen here is this computer's alone: a
    /// file of its own does not change what the station reads.
    /// </summary>
    [Fact]
    public void SettingsSaysWhereTheStationsProductsComeFrom()
    {
        using var temp = new TempFolder();
        var running = new RunningStation(temp);
        Sites.Edit(Path.Combine(running.Site, "gumption.jsonc"), "\"path\": \"items/south.csv\",", "\"path\": \"\",");
        running.Start();

        var settings = new SettingsViewModel(running.Session);
        Assert.Equal($"North Store reads its products from the file {running.Items}", settings.StationListNote);
        Assert.Equal("Only when the station's file arrives somewhere else on this machine. Its columns are matched as the station's are.", settings.OwnFileHelp);
        settings.ItemsPath = @"C:\Lists\north.csv";
        Assert.Equal($"North Store reads its products from the file {running.Items}", settings.StationListNote);

        settings.SelectedStation = settings.Stations.Single(s => s.Id == "south");
        Assert.Equal("South Store has no product list yet.", settings.StationListNote);
    }

    /// <summary>
    /// A station reading a database whose user needs a password cannot read it until the
    /// password is entered: Settings opens, Test reads the list with the password as typed,
    /// and once saved the station prints from the database.
    /// </summary>
    [Fact]
    public async Task AStationReadsItsDatabaseOnceItsPasswordIsEnteredInSettings()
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

        var settings = new SettingsViewModel(running.Session);
        Assert.True(settings.ReadsDatabase);
        settings.NewDatabasePassword = password;
        await settings.TestListCommand.ExecuteAsync(null);
        Assert.Equal("Read 2 item(s), with the columns code, name, price, uom, net_wt, template, ingredients.", settings.ListTest);

        Assert.True(settings.TrySave(), settings.Status);
        Assert.True(running.Session.Ready, string.Join(" ", running.Session.Issues.Select(i => i.Message)));
        Assert.Equal(["Salted Almonds", "Honey Cashews"], running.Session.Products.Select(p => p.Name));
    }
}
