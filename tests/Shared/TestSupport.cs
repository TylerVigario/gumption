using System.Data.Odbc;
using Gumption.Configuration;
using Gumption.Sharing;
using Xunit;

namespace Gumption.Tests;

// What both test projects need, compiled into each: tests/Shared is linked by their
// project files, so each of these is written once.

internal static class Repo
{
    public static string Root { get; } = Find();

    /// <summary>The starter configuration: what anyone downloading Gumption gets first.</summary>
    public static string StarterConfigPath => Path.Combine(Root, "config", "gumption.jsonc");

    /// <summary>The packer line tests give the starter's station, as its guided setup asks a business for its own (D15).</summary>
    public const string TestPacker = "Packed by the Test Kitchen, Testville, ST 00000";

    /// <summary>
    /// The starter, loaded in place. Set up, as most tests want it, its station has what its
    /// guided setup would ask for in memory: Gumption's made-up sample products, and
    /// <see cref="TestPacker"/>. As shipped, it has neither.
    /// </summary>
    public static (LabelConfig Config, StationProfile Station) LoadStarter(bool setUp = true)
    {
        LoadResult result = ConfigLoader.Load(StarterConfigPath);
        Assert.True(result.Ok, string.Join(Environment.NewLine, result.Issues));
        StationProfile station = result.Config!.Stations.Single();
        if (setUp)
        {
            SetUp(station);
        }

        return (result.Config!, station);
    }

    /// <summary>Gives the starter's station the sample products and <see cref="TestPacker"/>, as its guided setup would.</summary>
    public static void SetUp(StationProfile station)
    {
        station.Products.Path = SampleProducts.ListPath;
        station.Values["packedBy"] = TestPacker;
    }

    private static string Find()
    {
        string? dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "Gumption.slnx")))
        {
            dir = Path.GetDirectoryName(dir);
        }

        return dir ?? throw new InvalidOperationException("repository root not found");
    }
}

/// <summary>
/// A fresh, empty folder under the temp directory, removed when disposed. A test that fails may
/// leave a file in it being read, and an error thrown here would replace the test's own, so
/// removing it is tried for a while. A file still open after that fails the test.
/// </summary>
internal sealed class TempFolder : IDisposable
{
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(5);

    public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "gumption-test-" + Guid.NewGuid().ToString("N"));

    public TempFolder() => Directory.CreateDirectory(Path);

    public string File(string name) => System.IO.Path.Combine(Path, name);

    public void Dispose()
    {
        for (DateTime until = DateTime.UtcNow + Patience; Directory.Exists(Path);)
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException && DateTime.UtcNow < until)
            {
                Thread.Sleep(50);
            }
        }
    }
}

/// <summary>A clock a test sets, so an age can pass without waiting for it.</summary>
internal sealed class TestClock(DateTimeOffset now) : TimeProvider
{
    private Action? _next;

    public DateTimeOffset Now { get; set; } = now;

    /// <summary>
    /// Has <paramref name="action"/> run once, by whatever next asks the time and before it is
    /// told. A list's time is asked once it has been read, so this stops a check at that point.
    /// </summary>
    public void WhenNextAsked(Action action) => _next = action;

    /// <summary>In UTC, whatever zone <see cref="Now"/> was set in: GetLocalNow adds this computer's offset to it as it is.</summary>
    public override DateTimeOffset GetUtcNow()
    {
        Interlocked.Exchange(ref _next, null)?.Invoke();
        return Now.ToUniversalTime();
    }
}

/// <summary>A site to share: a copy of the starter, which any machine can load.</summary>
internal static class Sites
{
    /// <summary>
    /// A copy of the starter at <paramref name="to"/>. Set up, as most tests want it, its
    /// station file is saved as its guided setup would leave it, with the sample products and
    /// <see cref="Repo.TestPacker"/> (<see cref="Repo.SetUp"/>); as shipped, it asks for both.
    /// </summary>
    public static string CopyStarter(string to, bool setUp = true)
    {
        string from = Path.GetDirectoryName(Repo.StarterConfigPath)!;
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(from, file);
            if (relative.StartsWith("output", StringComparison.OrdinalIgnoreCase) || relative.StartsWith("logs", StringComparison.OrdinalIgnoreCase))
            {
                continue; // what running the repository's starter wrote
            }

            string target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        if (setUp)
        {
            LoadResult copied = ConfigLoader.Load(Path.Combine(to, "gumption.jsonc"));
            Assert.True(copied.Ok, string.Join(Environment.NewLine, copied.Issues));
            StationProfile station = copied.Config!.Stations.Single();
            Repo.SetUp(station);
            StationStore.Save(copied.Config, station);
        }

        return to;
    }

    public static RemoteSpec Folder(string path) => new() { Location = path };

    public static Task<PublishResult> Publish(string share, string site, string? basedOn, string by = "desk", bool replaceTheirs = false, DateTimeOffset? at = null)
    {
        using SiteRemote target = SiteRemotes.Open(Folder(share), null);
        return SitePublisher.PublishAsync(target, site, null, basedOn, replaceTheirs, by, at ?? DateTimeOffset.UtcNow, TestContext.Current.CancellationToken);
    }

    public static void Edit(string file, string from, string to)
    {
        string text = File.ReadAllText(file);
        Assert.Contains(from, text, StringComparison.Ordinal);
        File.WriteAllText(file, text.Replace(from, to, StringComparison.Ordinal));
    }
}

/// <summary>
/// A database of its own for one test, on a real SQL Server such as LocalDB, dropped when it
/// is done. <c>GUMPTION_TEST_SQLSERVER</c> is an ODBC connection string for a server where
/// the tests may make databases; CI sets it to LocalDB's pipe, through the SQL Server driver
/// every Windows has.
/// </summary>
internal sealed class TestDatabase : IDisposable
{
    private readonly string _server;
    private readonly string _name = "gumption_test_" + Guid.NewGuid().ToString("N")[..12];
    private string? _login;

    /// <summary>A database on the server <c>GUMPTION_TEST_SQLSERVER</c> names; the test is skipped when it names none.</summary>
    public TestDatabase()
    {
        string? server = Environment.GetEnvironmentVariable("GUMPTION_TEST_SQLSERVER");
        if (string.IsNullOrWhiteSpace(server))
        {
            Assert.Skip("GUMPTION_TEST_SQLSERVER is not set: no SQL Server to test against");
        }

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

    /// <summary>
    /// A SQL Server login of its own, with <paramref name="password"/>, that may only read
    /// this database: the connection string returned names it and holds no password, as a
    /// station's file does. Dropped with the database.
    /// </summary>
    public string Reader(string password)
    {
        _login = "gumption_reader_" + Guid.NewGuid().ToString("N")[..12];
        Execute(_server, $"CREATE LOGIN [{_login}] WITH PASSWORD = N'{password.Replace("'", "''", StringComparison.Ordinal)}', CHECK_POLICY = OFF");
        Run($"CREATE USER [{_login}] FOR LOGIN [{_login}]", $"ALTER ROLE db_datareader ADD MEMBER [{_login}]");
        var builder = new OdbcConnectionStringBuilder(Connection);
        builder.Remove("Trusted_Connection");
        builder["UID"] = _login;
        return builder.ConnectionString;
    }

    /// <summary>Gives the login made by <see cref="Reader"/> another password, and ends the connections ODBC keeps for it, which would go on being used.</summary>
    public void ChangePassword(string password)
    {
        Execute(_server, $"ALTER LOGIN [{_login}] WITH PASSWORD = N'{password.Replace("'", "''", StringComparison.Ordinal)}'");
        OdbcConnection.ReleaseObjectPool();
    }

    public void Dispose()
    {
        // ODBC keeps connections in its pool; this ends them, so the drops can happen.
        Execute(_server, $"ALTER DATABASE [{_name}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_name}]");
        if (_login is not null)
        {
            Execute(_server, $"DECLARE @end nvarchar(max) = N''; SELECT @end += N'KILL ' + CAST(session_id AS nvarchar(10)) + N';' FROM sys.dm_exec_sessions WHERE login_name = N'{_login}'; EXEC (@end); DROP LOGIN [{_login}]");
        }
    }

    private static void Execute(string connection, string statement)
    {
        using var open = new OdbcConnection(connection);
        open.Open();
        using OdbcCommand command = open.CreateCommand();
        command.CommandText = statement;
        command.ExecuteNonQuery();
    }
}
