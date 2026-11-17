using System.Data;
using System.Globalization;

namespace SqlFill.Core;

/// <summary>SQL Server column types for <c>DECLARE</c> statements.</summary>
public static class SqlServerTypes
{
    public static string For(SqlParameter p, FormattedValue value)
    {
        if (p.DeclaredSqlType is not null) return p.DeclaredSqlType;

        int size = p.Size ?? 0;
        return value.EffectiveType switch
        {
            DbType.String => $"NVARCHAR({(size is > 0 and <= 4000 ? size.ToString(CultureInfo.InvariantCulture) : "MAX")})",
            DbType.StringFixedLength => size is > 0 and <= 4000 ? $"NCHAR({size})" : "NVARCHAR(MAX)",
            DbType.AnsiString => $"VARCHAR({(size is > 0 and <= 8000 ? size.ToString(CultureInfo.InvariantCulture) : "MAX")})",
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
            DbType.Binary => $"VARBINARY({(size is > 0 and <= 8000 ? size.ToString(CultureInfo.InvariantCulture) : "MAX")})",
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
