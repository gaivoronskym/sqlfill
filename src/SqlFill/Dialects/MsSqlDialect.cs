using System.Data;
using System.Data.Common;
using System.Globalization;
using Microsoft.Data.SqlClient;
using SqlFill.Core;
using SqlParameter = SqlFill.Core.SqlParameter;

namespace SqlFill.Dialects;

/// <summary>SQL Server (Transact-SQL).</summary>
public sealed class MsSqlDialect : SqlDialectBase
{
    public override string Name => "mssql";

    public override IReadOnlyCollection<string> Aliases => ["sqlserver", "sql-server", "tsql", "t-sql"];

    public override SqlSyntax Syntax { get; } = new()
    {
        BracketQuotedNames = true,
        ColonParameters = false,
        TransactSql = true,
    };

    public override DbProviderFactory ProviderFactory => SqlClientFactory.Instance;

    public override bool SupportsDeclare => true;

    /// <summary>Unicode strings need the N prefix, or characters outside the server's code page are lost.</summary>
    public override string StringLiteral(string value, bool unicode) =>
        (unicode ? "N" : "") + base.StringLiteral(value, unicode);

    /// <summary>yyyyMMdd is read the same way whatever the server's language and DATEFORMAT settings are.</summary>
    public override string DateLiteral(DateTime value) => $"'{value.ToString("yyyyMMdd", Invariant)}'";

    /// <summary>
    /// The 'T' form is read the same way whatever the server's language and DATEFORMAT settings are.
    /// DATETIME keeps 3 decimals and rejects strings with more; DATETIME2 keeps 7.
    /// </summary>
    public override string DateTimeLiteral(DateTime value, bool legacyType) =>
        $"'{Date(value)}T{Time(value)}{Fraction(value.Ticks, legacyType ? 3 : 7)}'";

    public override string DateTimeOffsetLiteral(DateTimeOffset value) =>
        $"'{value.ToString("yyyy-MM-dd", Invariant)}T{value.ToString("HH:mm:ss", Invariant)}{Fraction(value.Ticks, 7)}{Offset(value)}'";

    public override string BinaryLiteral(string hex) => "0x" + hex;

    public override string Declare(string name, SqlParameter parameter, FormattedValue value) =>
        $"DECLARE {name} {ColumnType(parameter, value)} = {value.Literal};";

    /// <summary>The SQL Server type for a parameter: the declared one if known, otherwise from its type, size, precision and scale.</summary>
    private static string ColumnType(SqlParameter p, FormattedValue value)
    {
        if (p.DeclaredSqlType is not null) return p.DeclaredSqlType;

        int size = p.Size ?? 0;
        string Sized(int max) => size > 0 && size <= max ? size.ToString(CultureInfo.InvariantCulture) : "MAX";

        return value.EffectiveType switch
        {
            DbType.String => $"NVARCHAR({Sized(4000)})",
            DbType.StringFixedLength => size is > 0 and <= 4000 ? $"NCHAR({size})" : "NVARCHAR(MAX)",
            DbType.AnsiString => $"VARCHAR({Sized(8000)})",
            DbType.AnsiStringFixedLength => size is > 0 and <= 8000 ? $"CHAR({size})" : "VARCHAR(MAX)",
            DbType.Xml => "XML",
            DbType.Byte => "TINYINT",
            DbType.SByte or DbType.Int16 => "SMALLINT",
            DbType.Int32 or DbType.UInt16 => "INT",
            DbType.Int64 or DbType.UInt32 => "BIGINT",
            DbType.UInt64 => "DECIMAL(20, 0)",
            DbType.Decimal or DbType.VarNumeric => DecimalType(p, value.Literal),
            DbType.Currency => "MONEY",
            DbType.Double => "FLOAT",
            DbType.Single => "REAL",
            DbType.Boolean => "BIT",
            DbType.Date => "DATE",
            DbType.Time => "TIME",
            DbType.DateTime => "DATETIME",
            DbType.DateTime2 => "DATETIME2",
            DbType.DateTimeOffset => "DATETIMEOFFSET",
            DbType.Guid => "UNIQUEIDENTIFIER",
            DbType.Binary => $"VARBINARY({Sized(8000)})",
            _ => "SQL_VARIANT",
        };
    }

    private static string DecimalType(SqlParameter p, string literal)
    {
        if (p.Precision is > 0) return $"DECIMAL({p.Precision}, {p.Scale ?? 0})";

        int dot = literal.IndexOf('.');
        int scale = dot < 0 ? 0 : literal.Length - dot - 1;
        return $"DECIMAL(38, {Math.Min(scale, 38)})";
    }
}
