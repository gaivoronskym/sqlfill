using System.Data;
using System.Globalization;

namespace SqlFill.Core;

/// <summary>The database the filled SQL is meant for. Controls how literals are written and how the SQL is read.</summary>
public enum Dialect
{
    MsSql,
    Postgres,
    MySql,
    Sqlite,
    Oracle,
}

/// <summary>The kind of log the input comes from.</summary>
public enum InputFormat
{
    Auto,
    NHibernate,
    EfCore,
    SpExecuteSql,
    Params,
}

/// <summary>One parameter as read from a log.</summary>
public sealed record SqlParameter
{
    /// <summary>The name as written in the log, e.g. <c>@p0</c>, <c>:p0</c> or <c>@__name_0</c>.</summary>
    public required string Name { get; init; }

    /// <summary>The value without surrounding quotes, or <c>null</c> for SQL NULL.</summary>
    public string? Value { get; init; }

    public bool IsNull => Value is null;

    /// <summary>True when the log wrapped the value in quotes.</summary>
    public bool WasQuoted { get; init; }

    /// <summary>The type name as written in the log, e.g. <c>Int32</c>.</summary>
    public string? TypeName { get; init; }

    /// <summary>The type, when the log names one SqlFill knows.</summary>
    public DbType? DbType { get; init; }

    public int? Size { get; init; }

    public byte? Precision { get; init; }

    public byte? Scale { get; init; }

    /// <summary>True when <see cref="Value"/> is already a ready SQL literal (sp_executesql, hand-written params).</summary>
    public bool IsSqlLiteral { get; init; }

    /// <summary>The SQL type from an sp_executesql declaration, e.g. <c>nvarchar(50)</c>.</summary>
    public string? DeclaredSqlType { get; init; }

    /// <summary>True when the log hides the value (EF Core without sensitive data logging).</summary>
    public bool ValueHidden { get; init; }
}

/// <summary>A query and its parameters as read from a log, before filling.</summary>
public sealed record ParsedQuery(string Sql, IReadOnlyList<SqlParameter> Parameters, string Source);

/// <summary>A parameter with the SQL literal that was inserted for it.</summary>
public sealed record FilledParameter(SqlParameter Parameter, string Literal, string TypeDescription, bool Used);

/// <summary>A query with its parameter values filled in.</summary>
public sealed record FilledQuery(string Sql, string Source, IReadOnlyList<FilledParameter> Parameters, IReadOnlyList<string> Warnings);

/// <summary>An input problem the user can fix. The message is shown as is.</summary>
public sealed class FillException(string message) : Exception(message);

public sealed record FillOptions
{
    public Dialect Dialect { get; init; } = Dialect.MsSql;

    public InputFormat From { get; init; } = InputFormat.Auto;

    /// <summary>The culture the log wrote numbers and dates in. Null means: try ISO/invariant, then the current culture.</summary>
    public CultureInfo? Culture { get; init; }

    /// <summary>Insert values SqlFill cannot read as written, with a warning, instead of failing.</summary>
    public bool Lenient { get; init; }

    /// <summary>Keep the placeholders and put <c>DECLARE</c> statements above the query (SQL Server only).</summary>
    public bool Declare { get; init; }

    /// <summary>Lay the SQL out over several indented lines.</summary>
    public bool Reformat { get; init; }
}

public static class Names
{
    public static readonly string[] Dialects = ["mssql", "postgres", "mysql", "sqlite", "oracle"];

    public static readonly string[] Formats = ["auto", "nhibernate", "efcore", "sp_executesql", "params"];

    public static Dialect ParseDialect(string text) => text.Trim().ToLowerInvariant() switch
    {
        "mssql" or "sqlserver" or "sql-server" or "tsql" or "t-sql" => Dialect.MsSql,
        "postgres" or "postgresql" or "pg" or "npgsql" => Dialect.Postgres,
        "mysql" or "mariadb" => Dialect.MySql,
        "sqlite" => Dialect.Sqlite,
        "oracle" => Dialect.Oracle,
        _ => throw new FillException($"Unknown dialect '{text}'. Use one of: {string.Join(", ", Dialects)}."),
    };

    public static InputFormat ParseFormat(string text) => text.Trim().ToLowerInvariant() switch
    {
        "auto" => InputFormat.Auto,
        "nhibernate" or "nh" => InputFormat.NHibernate,
        "efcore" or "ef" or "ef-core" => InputFormat.EfCore,
        "sp_executesql" or "sp-executesql" or "sp" or "profiler" => InputFormat.SpExecuteSql,
        "params" => InputFormat.Params,
        _ => throw new FillException($"Unknown input format '{text}'. Use one of: {string.Join(", ", Formats)}."),
    };

    public static string Display(Dialect dialect) => dialect switch
    {
        Dialect.MsSql => "mssql",
        Dialect.Postgres => "postgres",
        Dialect.MySql => "mysql",
        Dialect.Sqlite => "sqlite",
        Dialect.Oracle => "oracle",
        _ => dialect.ToString(),
    };
}
