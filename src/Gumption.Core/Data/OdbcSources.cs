using System.Data.Common;
using System.Data.Odbc;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Gumption.Configuration;
using Microsoft.Win32;

namespace Gumption.Data;

/// <summary>
/// An item list read from a database through ODBC (<see cref="OdbcSpec"/>): the query's
/// columns are the list's header, and each row an item's values, as text.
/// </summary>
/// <remarks>
/// <para>
/// A connection or a query that fails is an <see cref="IOException"/> saying why in the
/// driver's words, so a station prints from its offline copy as it does when a file cannot
/// be read, naming the connection in its own sentence. What makes a result not a whole list -- no rows, a column with no name, a name
/// twice -- is a fault (<see cref="ItemList.Faults"/>): such a read does not replace a
/// whole copy.
/// </para>
/// <para>
/// Values are written as the database holds them, numbers with a point whatever this
/// computer's language: a <c>money</c> price of 8.49 is <c>8.4900</c>, which a design's
/// price format prints as it does <c>8.49</c>. Text has the spaces a fixed-width column
/// pads it with taken off its end; dates are <c>yyyy-MM-dd</c>, with the time when it is
/// not midnight.
/// </para>
/// </remarks>
public sealed class OdbcItemSource(OdbcSpec spec) : IItemSource
{
    /// <summary>The connection string as the site wrote it, which holds no password.</summary>
    public string Source => spec.Connection;

    public ItemList Load()
    {
        if (OdbcChecks.Query(spec.Query) is { } wrong)
        {
            throw new InvalidDataException($"products.odbc.query: {wrong}");
        }

        string connectionString;
        try
        {
            connectionString = WithPassword(spec.Connection, SecretStore.Unprotect(spec.ProtectedPassword, SecretUse.Database));
        }
        catch (InvalidDataException ex)
        {
            // A password this computer cannot read is a database it cannot read: the station
            // prints from its copy, saying why, as it does when the login is refused.
            throw new IOException(ex.Message, ex);
        }

        try
        {
            using var connection = new OdbcConnection(connectionString) { ConnectionTimeout = spec.TimeoutSeconds };
            connection.Open();
            using OdbcCommand command = connection.CreateCommand();
            command.CommandText = spec.Query;
            command.CommandTimeout = spec.TimeoutSeconds;
            using OdbcDataReader reader = command.ExecuteReader();
            return Read(Source, reader);
        }
        catch (OdbcException ex)
        {
            throw new IOException(OdbcChecks.Describe(ex), ex);
        }
        catch (ArgumentException ex)
        {
            // The configuration's checks refuse a connection string ODBC cannot parse; this
            // is for a source made without them.
            throw new InvalidDataException($"products.odbc.connection: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// The connection string with <paramref name="password"/> as <c>PWD</c>, in braces with
    /// each <c>}</c> doubled, as ODBC quotes a value, so a <c>;</c> or <c>=</c> in it is the
    /// password's and not the start of another setting.
    /// </summary>
    internal static string WithPassword(string connection, string? password) =>
        string.IsNullOrEmpty(password)
            ? connection
            : $"{connection.TrimEnd().TrimEnd(';')};PWD={{{password.Replace("}", "}}", StringComparison.Ordinal)}}}";

    /// <summary>A query's result, read into a list: its columns' names as the header, each row's values as text.</summary>
    internal static ItemList Read(string source, DbDataReader reader)
    {
        var faults = new List<string>();
        string[] header = new string[reader.FieldCount];
        for (int i = 0; i < header.Length; i++)
        {
            header[i] = reader.GetName(i).Trim();
            if (header[i].Length == 0)
            {
                faults.Add($"{source}: the query's column {i + 1} has no name; name it with AS so it can be mapped");
            }
        }

        foreach (var twice in header.Where(h => h.Length > 0).GroupBy(h => h, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1))
        {
            faults.Add($"{source}: the query has more than one column named \"{twice.Key}\"; name each once with AS");
        }

        var rows = new List<string[]>();
        object[] values = new object[header.Length];
        while (reader.Read())
        {
            reader.GetValues(values);
            rows.Add(Array.ConvertAll(values, Text));
        }

        if (rows.Count == 0)
        {
            faults.Add($"{source}: the query returned no items");
        }

        return new ItemList(source, header, rows, faults) { Faults = faults };
    }

    /// <summary>A value as text, the same on every computer.</summary>
    internal static string Text(object? value) => value switch
    {
        null or DBNull => string.Empty,
        string text => text.TrimEnd(' '),
        bool truth => truth ? "true" : "false",
        DateTime date => date.ToString(date.TimeOfDay == TimeSpan.Zero ? "yyyy-MM-dd" : "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
        byte[] bytes => Convert.ToHexString(bytes),
        IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };
}

/// <summary>The checks on an ODBC item list's settings, for the configuration and the source.</summary>
public static partial class OdbcChecks
{
    /// <summary>
    /// Words that change a database, or hand text to something that could. A query naming one
    /// outside its quotes and comments is refused, even as a column's name: quote that name,
    /// as <c>[Update]</c> or <c>"Update"</c>. A <c>;</c> is not enough to find a second
    /// statement: SQL Server runs <c>SELECT * FROM Items DROP TABLE Items</c> as two. And
    /// <c>INTO</c> is here because <c>SELECT ... INTO</c> makes a table.
    /// </summary>
    private static readonly HashSet<string> Writes = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "MERGE", "INTO", "TRUNCATE", "DROP", "ALTER", "CREATE",
        "RENAME", "GRANT", "REVOKE", "DENY", "EXEC", "EXECUTE", "CALL", "DECLARE", "BACKUP",
        "RESTORE", "DBCC", "SHUTDOWN", "KILL", "RECONFIGURE", "ENABLE", "DISABLE", "WRITETEXT",
        "UPDATETEXT", "OPENQUERY", "OPENROWSET", "OPENDATASOURCE",
    };

    /// <summary>
    /// Why <paramref name="query"/> is not one statement that reads, or null when it is: it
    /// must begin with <c>SELECT</c> or <c>WITH</c>, hold one statement, and name nothing
    /// that writes. A check against mistakes, not a lock: connect as a user that can only read.
    /// </summary>
    public static string? Query(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return "there is no query; write one SELECT that returns a row for each item";
        }

        if (Bare(query) is not { } bare)
        {
            return "a quote or a comment in the query is not closed";
        }

        string statement = bare.TrimEnd();
        if (statement.EndsWith(';'))
        {
            statement = statement[..^1];
        }

        if (statement.Contains(';'))
        {
            return "the query holds more than one statement; write one SELECT";
        }

        MatchCollection words = Word().Matches(statement);
        if (words.Count == 0 || !(words[0].Value.Equals("SELECT", StringComparison.OrdinalIgnoreCase) || words[0].Value.Equals("WITH", StringComparison.OrdinalIgnoreCase)))
        {
            return "the query must begin with SELECT, or WITH for a SELECT that names its parts first";
        }

        if (words.Cast<Match>().FirstOrDefault(w => Writes.Contains(w.Value)) is { } write)
        {
            return $"the query names {write.Value.ToUpperInvariant()}, which can change the database; the item list is only read. If it is a column's name, quote it";
        }

        return null;
    }

    /// <summary>
    /// Whether <paramref name="connection"/> names a database user (<c>UID</c> or
    /// <c>User ID</c>), whose password, if it needs one, a station computer keeps.
    /// </summary>
    public static bool NamesUser(string? connection)
    {
        try
        {
            var parsed = new OdbcConnectionStringBuilder(connection ?? string.Empty);
            return parsed.Keys.Cast<string>().Any(k => k.Equals("UID", StringComparison.OrdinalIgnoreCase) || k.Equals("User ID", StringComparison.OrdinalIgnoreCase));
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// Why <paramref name="connection"/> cannot be used, or null when it can: ODBC must be able
    /// to read it, and it may not hold a password, since the site's configuration is kept in
    /// plain text and a shared site copies it to every station.
    /// </summary>
    public static string? Connection(string? connection)
    {
        if (string.IsNullOrWhiteSpace(connection))
        {
            return "there is no connection; name a data source (DSN=...) or a driver and its settings";
        }

        OdbcConnectionStringBuilder parsed;
        try
        {
            parsed = new OdbcConnectionStringBuilder(connection);
        }
        catch (ArgumentException ex)
        {
            return $"ODBC cannot read it: {ex.Message}";
        }

        if (parsed.Keys.Cast<string>().FirstOrDefault(IsPassword) is { } key)
        {
            return $"it holds a password ({key.ToUpperInvariant()}), and the site's configuration is kept in plain text and copied to every station; " +
                "enter the password on each station computer, under the product list in its guided setup or on its Station tab, which keep it encrypted for that computer, " +
                "or connect with Windows sign-in (Trusted_Connection=Yes for SQL Server)";
        }

        // ODBC's builder answers for DSN and Driver whether they are set or not: ask their values.
        if (string.IsNullOrWhiteSpace(parsed.Dsn) && string.IsNullOrWhiteSpace(parsed.Driver) && !parsed.TryGetValue("FILEDSN", out _))
        {
            return "it names neither a data source (DSN=...) nor a driver (Driver={...})";
        }

        return null;
    }

    /// <summary>
    /// What the connection needs that this computer lacks -- its driver, or its data source --
    /// or null when it has them, or when it cannot tell. A program sees the drivers of its own
    /// kind, 64-bit or 32-bit, as Gumption does.
    /// </summary>
    public static string? Missing(string connection)
    {
        OdbcConnectionStringBuilder parsed;
        try
        {
            parsed = new OdbcConnectionStringBuilder(connection);
        }
        catch (ArgumentException)
        {
            return null;
        }

        if (parsed.Driver.Trim('{', '}', ' ') is { Length: > 0 } wanted)
        {
            return Installed(@"SOFTWARE\ODBC\ODBCINST.INI\ODBC Drivers", Registry.LocalMachine).Contains(wanted)
                ? null
                : $"the ODBC driver \"{wanted}\" is not installed on this computer, for {(Environment.Is64BitProcess ? "64" : "32")}-bit programs";
        }

        if (parsed.Dsn.Trim() is { Length: > 0 } named)
        {
            const string sources = @"SOFTWARE\ODBC\ODBC.INI\ODBC Data Sources";
            return Installed(sources, Registry.CurrentUser).Contains(named) || Installed(sources, Registry.LocalMachine).Contains(named)
                ? null
                : $"there is no ODBC data source \"{named}\" on this computer, for {(Environment.Is64BitProcess ? "64" : "32")}-bit programs";
        }

        return null;
    }

    /// <summary>The driver's own words for why a connection or a query failed, without the brackets naming its makers.</summary>
    internal static string Describe(OdbcException ex)
    {
        if (ex.Errors.Count == 0)
        {
            return ex.Message;
        }

        OdbcError first = ex.Errors[0];
        string message = Makers().Replace(first.Message, string.Empty).Trim();
        return string.IsNullOrEmpty(first.SQLState) ? message : $"{message} (SQLSTATE {first.SQLState})";
    }

    private static bool IsPassword(string key) =>
        key.Equals("PWD", StringComparison.OrdinalIgnoreCase) || key.Equals("Password", StringComparison.OrdinalIgnoreCase);

    private static HashSet<string> Installed(string key, RegistryKey hive)
    {
        using RegistryKey? found = hive.OpenSubKey(key);
        return new HashSet<string>(found?.GetValueNames() ?? [], StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The query with what cannot be a keyword blanked: quoted text and names
    /// (<c>'...'</c>, <c>"..."</c>, <c>[...]</c>, <c>`...`</c>) and comments (<c>--</c> to the
    /// line's end, <c>/* */</c>). Null when one is not closed.
    /// </summary>
    private static string? Bare(string query)
    {
        var bare = new StringBuilder(query.Length);
        int i = 0;
        while (i < query.Length)
        {
            char c = query[i];
            char? close = c switch { '\'' => '\'', '"' => '"', '[' => ']', '`' => '`', _ => null };
            if (close is { } end)
            {
                int j = i + 1;
                while (true)
                {
                    j = query.IndexOf(end, j);
                    if (j < 0)
                    {
                        return null;
                    }

                    // A closing mark doubled inside is one of it: 'it''s', [a]]b].
                    if (j + 1 < query.Length && query[j + 1] == end)
                    {
                        j += 2;
                        continue;
                    }

                    break;
                }

                bare.Append(' ');
                i = j + 1;
            }
            else if (c == '-' && i + 1 < query.Length && query[i + 1] == '-')
            {
                int j = query.IndexOf('\n', i);
                bare.Append(' ');
                i = j < 0 ? query.Length : j;
            }
            else if (c == '/' && i + 1 < query.Length && query[i + 1] == '*')
            {
                int j = query.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (j < 0)
                {
                    return null;
                }

                bare.Append(' ');
                i = j + 2;
            }
            else
            {
                bare.Append(c);
                i++;
            }
        }

        return bare.ToString();
    }

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*")]
    private static partial Regex Word();

    [GeneratedRegex(@"^(\s*\[[^\]]*\])+")]
    private static partial Regex Makers();
}
