using System.Data.Common;
using System.Globalization;
using SqlFill.Core;

namespace SqlFill.Cli;

public sealed record ResultSet(IReadOnlyList<string> Columns, IReadOnlyList<string?[]> Rows, int TotalRows);

public sealed record RunResult(IReadOnlyList<ResultSet> Sets, int RecordsAffected);

/// <summary>Runs filled SQL against a database (<c>--exec</c>).</summary>
public static class QueryRunner
{
    private static readonly HashSet<string> ChangingWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "MERGE", "UPSERT", "REPLACE", "TRUNCATE", "DROP", "ALTER", "CREATE",
        "RENAME", "GRANT", "REVOKE", "DENY", "EXEC", "EXECUTE", "CALL", "COPY", "BULK", "BACKUP", "RESTORE",
        "DBCC", "SHUTDOWN", "KILL",
    };

    /// <summary>
    /// The first keyword that can change data or the database, or null for read-only SQL.
    /// Words inside strings, quoted names and comments are ignored. Errs on the side of asking.
    /// </summary>
    public static string? FindChangingKeyword(string sql, Dialect dialect)
    {
        bool sawSelect = false;
        foreach (var token in SqlLexer.Lex(sql, dialect))
        {
            if (token.Kind != TokenKind.Word) continue;
            if (ChangingWords.Contains(token.Text)) return token.Text.ToUpperInvariant();
            if (token.Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase)) sawSelect = true;

            // SELECT ... INTO new_table creates a table.
            if (sawSelect && token.Text.Equals("INTO", StringComparison.OrdinalIgnoreCase)) return "SELECT INTO";
        }

        return null;
    }

    /// <summary>Reads <c>env:NAME</c> from the environment, so the connection string stays out of shell history.</summary>
    public static string ResolveConnectionString(string value)
    {
        if (!value.StartsWith("env:", StringComparison.OrdinalIgnoreCase)) return value;

        string name = value[4..];
        return Environment.GetEnvironmentVariable(name) is { Length: > 0 } fromEnvironment
            ? fromEnvironment
            : throw new FillException($"The environment variable {name} is not set.");
    }

    /// <summary>Server and database names from a connection string, for the confirmation prompt (never the password).</summary>
    public static string Describe(string connectionString)
    {
        try
        {
            var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
            string? server = First(builder, "Server", "Data Source", "Host", "Address", "Addr", "Network Address");
            string? database = First(builder, "Database", "Initial Catalog");
            return (server, database) switch
            {
                (not null, not null) => $"{server} / {database}",
                (not null, null) => server,
                (null, not null) => database,
                _ => "the database",
            };
        }
        catch (ArgumentException)
        {
            throw new FillException("The connection string could not be read. Check its format (Key=Value;Key=Value).");
        }
    }

    public static DbConnection Connect(Dialect dialect, string connectionString)
    {
        DbConnection connection = dialect switch
        {
            Dialect.MsSql => new Microsoft.Data.SqlClient.SqlConnection(connectionString),
            Dialect.Postgres => new Npgsql.NpgsqlConnection(connectionString),
            Dialect.MySql => new MySqlConnector.MySqlConnection(connectionString),
            Dialect.Sqlite => new Microsoft.Data.Sqlite.SqliteConnection(connectionString),
            _ => throw new FillException($"--exec does not support {Names.Display(dialect)} yet. Supported: mssql, postgres, mysql, sqlite."),
        };

        connection.Open();
        return connection;
    }

    public static RunResult Run(DbConnection connection, string sql, int maxRows, int timeoutSeconds)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.CommandTimeout = timeoutSeconds;

        using var reader = command.ExecuteReader();
        var sets = new List<ResultSet>();
        do
        {
            if (reader.FieldCount == 0) continue;

            var columns = Enumerable.Range(0, reader.FieldCount)
                .Select(i => reader.GetName(i) is { Length: > 0 } name ? name : $"(column {i + 1})")
                .ToList();
            var rows = new List<string?[]>();
            int total = 0;
            while (reader.Read())
            {
                total++;
                if (rows.Count >= maxRows) continue;

                var row = new string?[reader.FieldCount];
                for (int i = 0; i < reader.FieldCount; i++) row[i] = Show(reader.GetValue(i));
                rows.Add(row);
            }

            sets.Add(new ResultSet(columns, rows, total));
        }
        while (reader.NextResult());

        return new RunResult(sets, reader.RecordsAffected);
    }

    private static string? Show(object value) => value switch
    {
        DBNull => null,
        byte[] bytes => "0x" + Convert.ToHexString(bytes.Length > 64 ? bytes[..64] : bytes) + (bytes.Length > 64 ? "..." : ""),
        DateTime dt => dt.TimeOfDay == TimeSpan.Zero
            ? dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            : dt.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF", CultureInfo.InvariantCulture),
        DateTimeOffset dto => dto.ToString("yyyy-MM-dd HH:mm:ss.FFFFFFF zzz", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString(),
    };

    private static string? First(DbConnectionStringBuilder builder, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (builder.TryGetValue(key, out var value) && value?.ToString() is { Length: > 0 } text) return text;
        }

        return null;
    }
}
