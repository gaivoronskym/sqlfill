using System.Data.Common;
using SqlFill.Core;

namespace SqlFill.Dialects;

/// <summary>
/// One database: how its SQL is written (literals, syntax) and how to connect to it.
/// To support another database, add a class (usually derived from <see cref="SqlDialectBase"/>) and register it.
/// </summary>
public interface ISqlDialect
{
    /// <summary>The name used with <c>--dialect</c>, e.g. <c>mssql</c>.</summary>
    string Name { get; }

    /// <summary>Other names accepted with <c>--dialect</c>, e.g. <c>sqlserver</c>.</summary>
    IReadOnlyCollection<string> Aliases { get; }

    /// <summary>The syntax rules needed to read SQL in this dialect.</summary>
    SqlSyntax Syntax { get; }

    /// <summary>The ADO.NET provider used by <c>--exec</c>; null when running queries is not supported.</summary>
    DbProviderFactory? ProviderFactory { get; }

    /// <summary>True when <c>--declare</c> can write variables for this database.</summary>
    bool SupportsDeclare { get; }

    string StringLiteral(string value, bool unicode);

    string BooleanLiteral(bool value);

    string DateLiteral(DateTime value);

    /// <summary>A date and time; <paramref name="legacyType"/> is true for the older, less precise type (SQL Server <c>DATETIME</c>).</summary>
    string DateTimeLiteral(DateTime value, bool legacyType);

    string DateTimeOffsetLiteral(DateTimeOffset value);

    string TimeLiteral(TimeSpan value);

    string GuidLiteral(Guid value);

    /// <summary>Binary data given as hex digits (upper case, no prefix).</summary>
    string BinaryLiteral(string hex);

    /// <summary>A statement declaring <paramref name="name"/> with the parameter's type and value (<c>--declare</c>).</summary>
    string Declare(string name, SqlParameter parameter, FormattedValue value);
}

/// <summary>Syntax differences between databases that matter when reading SQL.</summary>
public sealed record SqlSyntax
{
    /// <summary><c>[name]</c> is a quoted name (SQL Server, SQLite).</summary>
    public bool BracketQuotedNames { get; init; }

    /// <summary><c>`name`</c> is a quoted name (MySQL).</summary>
    public bool BacktickQuotedNames { get; init; }

    /// <summary><c># ...</c> starts a comment (MySQL).</summary>
    public bool HashComments { get; init; }

    /// <summary>A backslash escapes the next character inside strings (MySQL).</summary>
    public bool BackslashEscapes { get; init; }

    /// <summary><c>$tag$ ... $tag$</c> is a string (PostgreSQL).</summary>
    public bool DollarQuotedStrings { get; init; }

    /// <summary><c>:name</c> is a parameter. Off for SQL Server, where <c>:</c> has other uses.</summary>
    public bool ColonParameters { get; init; } = true;

    /// <summary>Transact-SQL (SQL Server): <c>#temp</c> table names, and Microsoft's T-SQL formatter can be used.</summary>
    public bool TransactSql { get; init; }
}
