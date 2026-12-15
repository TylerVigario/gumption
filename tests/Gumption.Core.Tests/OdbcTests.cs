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
/// The ODBC item source against a real SQL Server, such as LocalDB: set
/// <c>GUMPTION_TEST_SQLSERVER</c> to an ODBC connection string for one where the test may
/// make a database, which it drops when done. CI sets it to LocalDB's pipe, through the SQL
/// Server driver every Windows has. Skipped when unset.
/// </summary>
public sealed class SqlServerOdbcTests
{
    private static string Server()
    {
        string? server = Environment.GetEnvironmentVariable("GUMPTION_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server))
        {
            Assert.Skip("GUMPTION_TEST_SQLSERVER is not set: no SQL Server to test against");
        }

        return server;
    }

    [Fact]
    public void AListIsReadFromTheDatabaseAndMappedAsAFileIs()
    {
        using var database = new TestDatabase(Server());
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
        using var database = new TestDatabase(Server());
        database.Run("CREATE TABLE Inventory (ItemNum char(10) NOT NULL)");
        var source = new OdbcItemSource(new OdbcSpec { Connection = database.Connection, Query = "SELECT ItemNum, Price FROM Inventory" });

        IOException failed = Assert.Throws<IOException>(source.Load);

        Assert.Equal("Invalid column name 'Price'. (SQLSTATE 42S22)", failed.Message);
    }

    [Fact]
    public void AnEmptyTableIsNotAWholeList()
    {
        using var database = new TestDatabase(Server());
        database.Run("CREATE TABLE Inventory (ItemNum char(10) NOT NULL)");

        ItemList list = new OdbcItemSource(new OdbcSpec { Connection = database.Connection, Query = "SELECT ItemNum FROM Inventory" }).Load();

        Assert.Equal([$"{database.Connection}: the query returned no items"], list.Faults);
    }

    /// <summary>A database of its own for one test, dropped when it is done.</summary>
    private sealed class TestDatabase : IDisposable
    {
        private readonly string _server;
        private readonly string _name = "gumption_test_" + Guid.NewGuid().ToString("N")[..12];

        public TestDatabase(string server)
        {
            _server = server;
            Execute(_server, $"CREATE DATABASE [{_name}]");
        }

        public string Connection => $"{_server.TrimEnd(';')};Database={_name}";

        public void Run(params string[] statements)
        {
            foreach (string statement in statements)
            {
                Execute(Connection, statement);
            }
        }

        public void Dispose() =>
            // ODBC keeps connections in its pool; this ends them, so the drop can happen.
            Execute(_server, $"ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}]");

        private static void Execute(string connection, string statement)
        {
            using var open = new OdbcConnection(connection);
            open.Open();
            using OdbcCommand command = open.CreateCommand();
            command.CommandText = statement;
            command.ExecuteNonQuery();
        }
    }
}
