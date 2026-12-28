using System.Data;
using System.Data.Odbc;
using Gumption.Configuration;
using Gumption.Data;
using Xunit;

namespace Gumption.Tests;

/// <summary>
/// An item list read from a database through ODBC: the site's one SELECT, checked to be
/// one statement that reads; a connection that holds no password; the result read as a
/// list whose columns map as a file's do; and a database that cannot be reached printed
/// from the station's copy, as a file that cannot be is.
/// </summary>
public sealed class OdbcTests
{
    /// <summary>An address no SQL Server answers at, through the driver every Windows has.</summary>
    private const string Nowhere = @"Driver={SQL Server};Server=np:\\.\pipe\gumption-test-nowhere\sql\query;Trusted_Connection=Yes";

    [Theory]
    [InlineData("SELECT ItemNum, ItemName, Price FROM Inventory")]
    [InlineData("select ItemNum from Inventory where Dept = 'Nuts';")]
    [InlineData("  -- the counter's items\nSELECT ItemNum FROM Inventory /* not deleted ones */ WHERE Deleted = 0")]
    [InlineData("SELECT ItemNum, 'update; drop' AS Note FROM Inventory")]
    [InlineData("SELECT [Update], \"Delete\", `Insert` FROM Inventory")]
    [InlineData("SELECT ItemNum FROM Inventory WHERE Name = 'it''s'")]
    [InlineData("SELECT [a]]b] FROM Inventory")]
    [InlineData("WITH Current AS (SELECT * FROM Inventory WHERE Active = 1) SELECT ItemNum FROM Current")]
    [InlineData("SELECT {fn UCASE(ItemName)} AS Name FROM Inventory WHERE Added > {d '2026-01-01'}")]
    [InlineData("SELECT price_update, LastUpdated, REPLACE(ItemName, '  ', ' ') AS Name FROM Inventory")]
    public void AQueryThatOnlyReadsIsTaken(string query)
    {
        Assert.Null(OdbcChecks.Query(query));
    }

    [Theory]
    [InlineData("", "there is no query")]
    [InlineData("UPDATE Inventory SET Price = 0", "must begin with SELECT")]
    [InlineData("-- SELECT\nDELETE FROM Inventory", "must begin with SELECT")]
    [InlineData("SELECT * FROM Inventory; DELETE FROM Inventory", "more than one statement")]
    [InlineData("SELECT * FROM Inventory DROP TABLE Inventory", "names DROP")]
    [InlineData("SELECT * INTO Backup FROM Inventory", "names INTO")]
    [InlineData("SELECT * FROM Inventory FOR UPDATE", "names UPDATE")]
    [InlineData("WITH Gone AS (SELECT 1 AS x) DELETE FROM Inventory", "names DELETE")]
    [InlineData("SELECT 1 EXEC xp_cmdshell 'dir'", "names EXEC")]
    [InlineData("SELECT {call ResetPrices}", "names CALL")]
    [InlineData("SELECT * FROM OPENQUERY(Back, 'DELETE FROM Inventory')", "names OPENQUERY")]
    [InlineData("SELECT Update FROM Inventory", "If it is a column's name, quote it")]
    [InlineData("SELECT 'unclosed FROM Inventory", "not closed")]
    [InlineData("SELECT ItemNum FROM Inventory /* unclosed", "not closed")]
    public void AQueryThatIsNotOneSelectIsRefusedAndSaysWhy(string query, string why)
    {
        Assert.Contains(why, OdbcChecks.Query(query), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("DSN=Register")]
    [InlineData("Driver={SQL Server};Server=BACKOFFICE;Database=Register;Trusted_Connection=Yes")]
    [InlineData("FILEDSN=C:\\Gumption\\register.dsn")]
    public void AConnectionWithNoPasswordIsTaken(string connection)
    {
        Assert.Null(OdbcChecks.Connection(connection));
    }

    [Theory]
    [InlineData("", "there is no connection")]
    [InlineData("DSN=Register;UID=labels;PWD=secret", "holds a password (PWD)")]
    [InlineData("Driver={SQL Server};Server=BACKOFFICE;Password=secret", "holds a password (PASSWORD)")]
    [InlineData("Server=BACKOFFICE;Database=Register", "names neither a data source")]
    [InlineData("Driver={SQL Server;Server=BACKOFFICE", "ODBC cannot read it")]
    public void AConnectionThatCannotBeKeptOrUsedIsRefusedAndSaysWhy(string connection, string why)
    {
        Assert.Contains(why, OdbcChecks.Connection(connection), StringComparison.Ordinal);
    }

    /// <summary>The SQL Server driver comes with every Windows, for programs of either kind; the others are made up.</summary>
    [Fact]
    public void ADriverOrDataSourceThisComputerLacksIsNamed()
    {
        Assert.Null(OdbcChecks.Missing("Driver={SQL Server};Server=BACKOFFICE"));
        Assert.StartsWith("the ODBC driver \"Gumption Test Driver\" is not installed on this computer, for ", OdbcChecks.Missing("Driver={Gumption Test Driver};Server=x"), StringComparison.Ordinal);
        Assert.StartsWith("there is no ODBC data source \"Gumption Test Register\" on this computer", OdbcChecks.Missing("DSN=Gumption Test Register"), StringComparison.Ordinal);
    }

    [Fact]
    public void AResultIsReadAsTextTheSameOnEveryComputer()
    {
        var table = new DataTable();
        table.Columns.Add("ItemNum", typeof(string));
        table.Columns.Add(" ItemName ", typeof(string));
        table.Columns.Add("Price", typeof(decimal));
        table.Columns.Add("Weight", typeof(double));
        table.Columns.Add("Active", typeof(bool));
        table.Columns.Add("Added", typeof(DateTime));
        table.Columns.Add("Changed", typeof(DateTime));
        table.Columns.Add("Tare", typeof(decimal));
        table.Rows.Add("100001    ", "Crème Brûlée  ", 8.4900m, 0.5, true, new DateTime(2026, 12, 15), new DateTime(2026, 12, 15, 8, 30, 5), DBNull.Value);

        ItemList list;
        using (new Culture("de-DE"))
        {
            list = OdbcItemSource.Read("DSN=Register", table.CreateDataReader());
        }

        Assert.Equal(["ItemNum", "ItemName", "Price", "Weight", "Active", "Added", "Changed", "Tare"], list.Header);
        Assert.Equal(["100001", "Crème Brûlée", "8.4900", "0.5", "true", "2026-12-15", "2026-12-15 08:30:05", ""], Assert.Single(list.Rows));
        Assert.Empty(list.Faults);
        Assert.Equal("DSN=Register", list.Source);
    }

    /// <summary>What a whole list never is, so that it does not replace a copy that is.</summary>
    [Fact]
    public void AResultThatIsNotAWholeListIsAFault()
    {
        var empty = new DataTable();
        empty.Columns.Add("ItemNum", typeof(string));
        Assert.Equal(["DSN=Register: the query returned no items"], OdbcItemSource.Read("DSN=Register", empty.CreateDataReader()).Faults);

        var unnamed = new DataTable();
        unnamed.Columns.Add("ItemNum", typeof(string));
        unnamed.Columns.Add(" ", typeof(string));
        unnamed.Columns.Add("itemnum", typeof(string));
        unnamed.Rows.Add("100001", "x", "y");
        Assert.Equal(
            [
                "DSN=Register: the query's column 2 has no name; name it with AS so it can be mapped",
                "DSN=Register: the query has more than one column named \"ItemNum\"; name each once with AS",
            ],
            OdbcItemSource.Read("DSN=Register", unnamed.CreateDataReader()).Faults);
    }

    /// <summary>
    /// A database that does not answer is a list that cannot be read: the station prints
    /// from its copy, and says why in the driver's words. This needs no server: nothing
    /// answers at <see cref="Nowhere"/>.
    /// </summary>
    [Fact]
    public void ADatabaseThatCannotBeReachedIsPrintedFromTheCopy()
    {
        using TempFolder dir = Fixture.Temp();
        var spec = new ProductSourceSpec
        {
            Kind = ProductSourceKind.Odbc,
            Odbc = new OdbcSpec { Connection = Nowhere, Query = "SELECT ItemNum, ItemName, Price FROM Inventory", TimeoutSeconds = 2 },
            Columns = { ["itemNumber"] = "ItemNum", ["name"] = "ItemName", ["price"] = "Price" },
        };
        var store = new ItemsCopyStore(Path.Combine(dir.Path, "copy"));
        DateTimeOffset read = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);
        store.Save(new ItemList(Nowhere, ["ItemNum", "ItemName", "Price"], [["100001", "Roasted Almonds", "7.9900"]], []), read);

        var offline = new OfflineItemSource(ProductSources.Items(new LabelConfig(), spec), spec, store, new TestClock(read.AddMinutes(30)));
        ItemsLoad load = offline.Load();
        Product almonds = Assert.Single(ProductLoader.Load(spec, load, null).Products);

        Assert.Equal(
            $"items: {Nowhere} could not be read (SQL Server does not exist or access denied. (SQLSTATE 08001)); printing from this station's copy, last confirmed current 30 min ago",
            load.Problems[0]);
        Assert.Equal(("100001", "Roasted Almonds", "7.9900"), (almonds.Code, almonds.Name, almonds.Price));
    }

    /// <summary>
    /// A password is given to the driver as ODBC quotes a value, in braces with each closing
    /// brace doubled, so a <c>;</c> or <c>=</c> in it stays the password's: read back, the
    /// string has the same settings and one more.
    /// </summary>
    [Theory]
    [InlineData("DSN=Register;UID=reader", null, "DSN=Register;UID=reader")]
    [InlineData("DSN=Register;UID=reader", "", "DSN=Register;UID=reader")]
    [InlineData("DSN=Register;UID=reader; ", "secret", "DSN=Register;UID=reader;PWD={secret}")]
    [InlineData("DSN=Register;UID=reader", "p}a;s=s{w'ord", "DSN=Register;UID=reader;PWD={p}}a;s=s{w'ord}")]
    public void APasswordIsGivenInBracesWithItsClosingBracesDoubled(string connection, string? password, string expected)
    {
        string given = OdbcItemSource.WithPassword(connection, password);

        Assert.Equal(expected, given);
        var parsed = new OdbcConnectionStringBuilder(given);
        Assert.Equal(password is { Length: > 0 } ? ["Dsn", "uid", "pwd"] : ["Dsn", "uid"], parsed.Keys.Cast<string>().Where(k => parsed.TryGetValue(k, out object? v) && v is string { Length: > 0 }));
    }

    /// <summary>
    /// A database user's password is this computer's: its settings keep it encrypted, and it
    /// reaches the station it runs as in memory only, never in a file the station's settings
    /// are written to, and never in what the station's log names its source. The station's
    /// file may name the user, and is told where the password goes instead.
    /// </summary>
    [Fact]
    public void ThisComputerKeepsTheDatabasePasswordAndNoStationFileHoldsIt()
    {
        using TempFolder dir = Fixture.Temp();
        LabelConfig config = Fixture.Load();
        config.FindStation("north")!.Products = new ProductSourceSpec
        {
            Kind = ProductSourceKind.Odbc,
            Odbc = new OdbcSpec { Connection = "DSN=Register;UID=reader", Query = "SELECT ItemNum FROM Inventory" },
        };
        var local = new LocalSettings { DatabasePassword = SecretStore.Protect("correct horse", SecretUse.Database) };
        string settings = Path.Combine(dir.Path, "settings.json");
        local.Save(settings);
        Assert.DoesNotContain("correct horse", File.ReadAllText(settings), StringComparison.Ordinal);
        Assert.Contains("\"databasePassword\": \"dpapi:", File.ReadAllText(settings), StringComparison.Ordinal);

        StationProfile applied = LocalSettings.Load(settings, out _).Apply(config, "north")!;
        Assert.Equal("correct horse", SecretStore.Unprotect(applied.Products.Odbc!.ProtectedPassword, SecretUse.Database));
        Assert.Equal("DSN=Register;UID=reader", ProductSources.Items(config, applied.Products).Source);
        string written = StationStore.Serialize(applied);
        Assert.DoesNotContain("dpapi:", written, StringComparison.Ordinal);
        Assert.DoesNotContain("assword", written, StringComparison.Ordinal);
        Assert.Null(config.FindStation("north")!.Products.Odbc!.ProtectedPassword);

        Assert.Null(OdbcChecks.Connection("DSN=Register;UID=reader"));
        Assert.Contains("enter the password on each station computer, under the product list in its guided setup or on Stations", OdbcChecks.Connection("DSN=Register;UID=reader;PWD=x"), StringComparison.Ordinal);
        Assert.True(OdbcChecks.NamesUser("DSN=Register;User ID=reader"));
        Assert.False(OdbcChecks.NamesUser("Driver={SQL Server};Server=BACKOFFICE;Trusted_Connection=Yes"));
    }

    /// <summary>
    /// The preflight tool, given a computer's settings, checks the station that computer runs
    /// as the way it prints: with its printer and the database password it keeps, so a list
    /// whose user needs one can be checked at a desk on that computer. Every other station is
    /// checked as the configuration has it, and nothing is written.
    /// </summary>
    [Fact]
    public void AToolGivenThisComputersSettingsChecksItsStationAsItPrints()
    {
        LabelConfig config = Fixture.Load();
        config.FindStation("north")!.Products = new ProductSourceSpec
        {
            Kind = ProductSourceKind.Odbc,
            Odbc = new OdbcSpec { Connection = "DSN=Register;UID=reader", Query = "SELECT ItemNum FROM Inventory" },
        };
        StationProfile south = config.FindStation("south")!;
        var local = new LocalSettings
        {
            Station = "north",
            Printer = new PrinterProfile { Dpi = 203 },
            DatabasePassword = SecretStore.Protect("correct horse", SecretUse.Database),
        };

        StationProfile replaced = local.ApplyTo(config, null)!;

        Assert.Equal("north", replaced.Id);
        Assert.Same(replaced, config.FindStation("north"));
        Assert.Equal(203, config.FindStation("north")!.Printer.Dpi);
        Assert.Equal("correct horse", SecretStore.Unprotect(config.FindStation("north")!.Products.Odbc!.ProtectedPassword, SecretUse.Database));
        Assert.Same(south, config.FindStation("south"));
        Assert.Equal(305, south.Printer.Dpi);
        Assert.Equal(2, config.Stations.Count);
    }

    [Fact]
    public void AToolGivenSettingsForAStationTheConfigurationLacksChangesNothing()
    {
        LabelConfig config = Fixture.Load();
        StationProfile[] before = [.. config.Stations];
        Assert.Null(new LocalSettings { Station = "east" }.ApplyTo(config, null));
        Assert.Equal(before, config.Stations);
    }

    /// <summary>
    /// A password this computer cannot read, as in a settings file copied from another, is a
    /// database it cannot read: the station prints from its copy, saying where to enter the
    /// password again, without trying the database.
    /// </summary>
    [Fact]
    public void APasswordThisComputerCannotReadIsPrintedFromTheCopy()
    {
        using TempFolder dir = Fixture.Temp();
        var spec = new ProductSourceSpec
        {
            Kind = ProductSourceKind.Odbc,
            Odbc = new OdbcSpec { Connection = Nowhere + ";UID=reader", Query = "SELECT ItemNum FROM Inventory", ProtectedPassword = "dpapi:" + Convert.ToBase64String(new byte[64]) },
        };
        var store = new ItemsCopyStore(Path.Combine(dir.Path, "copy"));
        DateTimeOffset read = new(2026, 12, 15, 8, 0, 0, TimeSpan.Zero);
        store.Save(new ItemList(spec.Odbc.Connection, ["ItemNum"], [["100001"]], []), read);

        DateTime before = DateTime.UtcNow;
        ItemsLoad load = new OfflineItemSource(ProductSources.Items(new LabelConfig(), spec), spec, store, new TestClock(read.AddMinutes(5))).Load();

        Assert.True(DateTime.UtcNow - before < TimeSpan.FromSeconds(1), "the database was tried");
        Assert.Contains("the password in this computer's settings cannot be read here, as when the file was copied from another computer; enter it again in this computer's guided setup, or on Stations in its menu", load.Problems[0], StringComparison.Ordinal);
        Assert.EndsWith("printing from this station's copy, last confirmed current 5 min ago", load.Problems[0], StringComparison.Ordinal);
    }

    /// <summary>This thread's culture for a while, so a test can show it is not used.</summary>
    private sealed class Culture : IDisposable
    {
        private readonly System.Globalization.CultureInfo _before = System.Globalization.CultureInfo.CurrentCulture;

        public Culture(string name) => System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(name);

        public void Dispose() => System.Globalization.CultureInfo.CurrentCulture = _before;
    }

    [Fact]
    public void AQueryRefusedIsNeverSentToTheDatabase()
    {
        var source = new OdbcItemSource(new OdbcSpec { Connection = Nowhere, Query = "DELETE FROM Inventory" });

        InvalidDataException refused = Assert.Throws<InvalidDataException>(source.Load);

        Assert.StartsWith("products.odbc.query: the query must begin with SELECT", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheConfigurationRefusesWhatCannotWorkAndWarnsOfWhatThisComputerLacks()
    {
        LabelConfig config = Fixture.Load();

        IReadOnlyList<ConfigIssue> Issues(Action<ProductSourceSpec> set)
        {
            StationProfile station = config.FindStation("north")!;
            ProductSourceSpec before = station.Products;
            station.Products = DesignStore.Clone(before);
            station.Products.Kind = ProductSourceKind.Odbc;
            set(station.Products);
            try
            {
                return ConfigLoader.Validate(config).Where(i => i.Where.Contains("products", StringComparison.Ordinal)).ToList();
            }
            finally
            {
                station.Products = before;
            }
        }

        Assert.Equal("a database list needs its connection and query here", Assert.Single(Issues(_ => { })).Message);

        IReadOnlyList<ConfigIssue> wrong = Issues(p => p.Odbc = new OdbcSpec { Connection = "DSN=Register;PWD=secret", Query = "SELECT * INTO Copy FROM Inventory", TimeoutSeconds = 0 });
        Assert.All(wrong, i => Assert.Equal(IssueSeverity.Error, i.Severity));
        Assert.Equal(["stations[north].products.odbc.connection", "stations[north].products.odbc.query", "stations[north].products.odbc.timeoutSeconds"], wrong.Select(i => i.Where));

        ConfigIssue lacking = Assert.Single(Issues(p => p.Odbc = new OdbcSpec { Connection = "Driver={Gumption Test Driver};Server=BACKOFFICE", Query = "SELECT ItemNum FROM Inventory" }));
        Assert.Equal(IssueSeverity.Warning, lacking.Severity);
        Assert.EndsWith("; the station prints from its offline copy of the list if it has one", lacking.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A station reading a database has a list, which its setup does not ask for, and the
    /// setup's checks do not query it. A file this computer's Settings name is read in its
    /// place.
    /// </summary>
    [Fact]
    public void ADatabaseIsAListTheSetupNeitherAsksForNorQueries()
    {
        LabelConfig config = Fixture.Load();
        StationProfile station = DesignStore.Clone(config.FindStation("north")!);
        station.Products = new ProductSourceSpec
        {
            Kind = ProductSourceKind.Odbc,
            Odbc = new OdbcSpec { Connection = Nowhere, Query = "SELECT ItemNum FROM Inventory", TimeoutSeconds = 1 },
        };

        DateTime before = DateTime.UtcNow;
        Assert.True(station.Products.HasList);
        Assert.DoesNotContain(StationSetup.Gaps(config, station), g => g.Step == SetupStep.Products);
        Assert.True(StationSetup.HasColumn(config, station.Products, "itemNumber"));
        Assert.True(DateTime.UtcNow - before < TimeSpan.FromSeconds(1), "the setup's checks waited on the database");

        station.Products.Odbc.Query = " ";
        Assert.False(station.Products.HasList);

        var local = new LocalSettings { ItemsPath = @"C:\Lists\north.csv" };
        config.FindStation("north")!.Products.Kind = ProductSourceKind.Odbc;
        StationProfile applied = local.Apply(config, "north")!;
        Assert.Equal((ProductSourceKind.Csv, @"C:\Lists\north.csv"), (applied.Products.Kind, applied.Products.Path));
    }

    [Fact]
    public void AStationFileNamesItsDatabaseAndLeavesOutWhatIsAsItWas()
    {
        var station = new StationProfile
        {
            Id = "north",
            Name = "North",
            Template = "a",
            Printer = new PrinterProfile(),
            Products = new ProductSourceSpec
            {
                Kind = ProductSourceKind.Odbc,
                Odbc = new OdbcSpec { Connection = "DSN=Register", Query = "SELECT ItemNum FROM Inventory" },
            },
        };

        string json = StationStore.Serialize(station);

        Assert.Contains("\"kind\": \"odbc\"", json, StringComparison.Ordinal);
        Assert.Contains("\"connection\": \"DSN=Register\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("timeoutSeconds", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"path\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("hasList", json, StringComparison.Ordinal);
        ProductSourceSpec back = System.Text.Json.JsonSerializer.Deserialize<StationProfile>(json, ConfigLoader.JsonOptions)!.Products;
        Assert.Equal((ProductSourceKind.Odbc, "DSN=Register", "SELECT ItemNum FROM Inventory", 15), (back.Kind, back.Odbc!.Connection, back.Odbc.Query, back.Odbc.TimeoutSeconds));

        // A file list not chosen yet still says where its path goes.
        station.Products = new ProductSourceSpec();
        Assert.Contains("\"products\": {\n    \"path\": \"\"\n  }", StationStore.Serialize(station).ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }
}

/// <summary>
/// The ODBC item source against a real SQL Server, such as LocalDB, in a database of each
/// test's own (<see cref="TestDatabase"/>). Skipped when <c>GUMPTION_TEST_SQLSERVER</c>
/// names no server.
/// </summary>
public sealed class SqlServerOdbcTests
{
    /// <summary>
    /// A database user named in the connection reads with the password this computer keeps,
    /// one with the characters a connection string would otherwise take as its own; without
    /// it, or with another, the login is refused, as a database that cannot be read.
    /// </summary>
    [Fact]
    public void ADatabaseUserReadsWithThePasswordThisComputerKeeps()
    {
        using var database = new TestDatabase();
        database.Run("CREATE TABLE Inventory (ItemNum char(10) NOT NULL)", "INSERT INTO Inventory VALUES ('100001')");
        const string password = "p}a;s=s{w'ord";
        string connection = database.Reader(password);
        Assert.Null(OdbcChecks.Connection(connection));
        Assert.True(OdbcChecks.NamesUser(connection));

        var spec = new OdbcSpec { Connection = connection, Query = "SELECT ItemNum FROM Inventory", ProtectedPassword = SecretStore.Protect(password, SecretUse.Database) };
        var source = new OdbcItemSource(spec);
        Assert.Equal("100001", Assert.Single(source.Load().Rows)[0]);
        Assert.Equal(connection, source.Source);

        foreach (string? other in new[] { "p}a", null })
        {
            spec.ProtectedPassword = other is null ? null : SecretStore.Protect(other, SecretUse.Database);
            DatabaseSignInException refused = Assert.Throws<DatabaseSignInException>(() => new OdbcItemSource(spec).Load());
            Assert.Contains("Login failed", refused.Message, StringComparison.Ordinal);
            Assert.Equal(other is null ? DatabaseSignIn.NoPassword : DatabaseSignIn.Refused, refused.Problem);
        }
    }

    /// <summary>
    /// The preflight tool's <c>--settings</c>: the configuration names the database user and
    /// no password, so read as it stands the login is refused; with the settings file of the
    /// computer that keeps the password applied, the station reads its list.
    /// </summary>
    [Fact]
    public void AListWhoseUserNeedsAPasswordIsReadWithTheSettingsOfTheComputerThatKeepsIt()
    {
        using var database = new TestDatabase();
        database.Run("CREATE TABLE Inventory (ItemNum char(10) NOT NULL)", "INSERT INTO Inventory VALUES ('100001')");
        const string password = "correct horse";
        string connection = database.Reader(password);
        using TempFolder dir = Fixture.Temp();
        string settings = Path.Combine(dir.Path, "settings.json");
        new LocalSettings { Station = "north", DatabasePassword = SecretStore.Protect(password, SecretUse.Database) }.Save(settings);

        LabelConfig Configured()
        {
            LabelConfig config = Fixture.Load();
            config.FindStation("north")!.Products = new ProductSourceSpec
            {
                Kind = ProductSourceKind.Odbc,
                Odbc = new OdbcSpec { Connection = connection, Query = "SELECT ItemNum FROM Inventory" },
            };
            return config;
        }

        LabelConfig asConfigured = Configured();
        IOException refused = Assert.Throws<DatabaseSignInException>(() => ProductSources.Items(asConfigured, asConfigured.FindStation("north")!.Products).Load());
        Assert.Contains("Login failed", refused.Message, StringComparison.Ordinal);

        LabelConfig asPrinted = Configured();
        Assert.NotNull(LocalSettings.Load(settings, out string? error).ApplyTo(asPrinted, null));
        Assert.Null(error);
        Assert.Equal("100001", Assert.Single(ProductSources.Items(asPrinted, asPrinted.FindStation("north")!.Products).Load().Rows)[0].Trim());
    }

    [Fact]
    public void AListIsReadFromTheDatabaseAndMappedAsAFileIs()
    {
        using var database = new TestDatabase();
        database.Run(
            "CREATE TABLE Inventory (ItemNum char(10) NOT NULL, ItemName nvarchar(60) NOT NULL, Price money NOT NULL, NetOz decimal(9,3) NULL, Dept varchar(20) NOT NULL, Deleted bit NOT NULL, Added datetime NOT NULL)",
            "INSERT INTO Inventory VALUES ('100001', N'Roasted Almonds', 7.99, 8, 'Nuts', 0, '2026-12-01'), ('100002', N'Crème Brûlée Fudge', 12.5, NULL, 'Candy', 0, '2026-12-01'), ('100003', N'Old Mix', 3, 4, 'Nuts', 1, '2020-01-01')");
        var spec = new ProductSourceSpec
        {
            Kind = ProductSourceKind.Odbc,
            Odbc = new OdbcSpec
            {
                Connection = database.Connection,
                Query = "SELECT ItemNum, ItemName, Price, NetOz, Dept, Added FROM Inventory WHERE Deleted = 0 ORDER BY ItemNum",
            },
            Columns = { ["itemNumber"] = "ItemNum", ["name"] = "ItemName", ["price"] = "Price", ["fixedWeight"] = "NetOz" },
            Include = { ["Dept"] = "^(Nuts|Candy)$" },
        };

        ItemList list = ProductSources.Items(new LabelConfig(), spec).Load();
        ProductLoadResult loaded = ProductLoader.Load(spec, ItemsLoad.Read(list), null);

        Assert.Equal(["ItemNum", "ItemName", "Price", "NetOz", "Dept", "Added"], list.Header);
        Assert.Equal(["100001", "Roasted Almonds", "7.9900", "8.000", "Nuts", "2026-12-01"], list.Rows[0]);
        Assert.Equal(["100002", "Crème Brûlée Fudge", "12.5000", "", "Candy", "2026-12-01"], list.Rows[1]);
        Assert.Empty(list.Faults);
        Assert.Empty(loaded.Problems);
        Assert.Equal(["Roasted Almonds", "Crème Brûlée Fudge"], loaded.Products.Select(p => p.Name));
        Assert.Equal("12.5000", loaded.Products[1].Price);
    }

    /// <summary>A query the database refuses is a list that cannot be read, in the database's words.</summary>
    [Fact]
    public void AQueryTheDatabaseRefusesSaysWhy()
    {
        using var database = new TestDatabase();
        database.Run("CREATE TABLE Inventory (ItemNum char(10) NOT NULL)");
        var source = new OdbcItemSource(new OdbcSpec { Connection = database.Connection, Query = "SELECT ItemNum, Price FROM Inventory" });

        IOException failed = Assert.Throws<IOException>(source.Load);

        Assert.Equal("Invalid column name 'Price'. (SQLSTATE 42S22)", failed.Message);
    }

    [Fact]
    public void AnEmptyTableIsNotAWholeList()
    {
        using var database = new TestDatabase();
        database.Run("CREATE TABLE Inventory (ItemNum char(10) NOT NULL)");

        ItemList list = new OdbcItemSource(new OdbcSpec { Connection = database.Connection, Query = "SELECT ItemNum FROM Inventory" }).Load();

        Assert.Equal([$"{database.Connection}: the query returned no items"], list.Faults);
    }
}
