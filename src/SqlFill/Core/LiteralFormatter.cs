using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SqlFill.Core;

public sealed record FormatSettings(Dialect Dialect, CultureInfo? Culture = null, bool Lenient = false);

/// <summary>A parameter value written as a SQL literal.</summary>
public sealed record FormattedValue(string Literal, string TypeDescription, DbType? EffectiveType, string? Warning);

/// <summary>Turns a logged parameter value into a SQL literal for the chosen dialect.</summary>
public static partial class LiteralFormatter
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] IsoDateTimeFormats =
    [
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK",
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd HH:mm:ss.FFFFFFFK",
        "yyyy-MM-dd HH:mm:ssK",
        "yyyy-MM-dd HH:mmK",
        "yyyy-MM-dd",
    ];

    public static FormattedValue Format(SqlParameter p, FormatSettings s)
    {
        if (p.ValueHidden)
        {
            throw new FillException(
                $"The value of {p.Name} is hidden in the log ('?'). Turn on sensitive data logging " +
                "(EF Core: optionsBuilder.EnableSensitiveDataLogging()) and copy the log again.");
        }

        string? typeText = p.DeclaredSqlType ?? p.TypeName;

        if (p.IsSqlLiteral)
        {
            return new FormattedValue(p.Value ?? "NULL", typeText ?? "literal", p.DbType, null);
        }

        DbType? type = p.DbType;

        if (type is null && p.TypeName is not null)
        {
            if (!s.Lenient)
            {
                throw new FillException(
                    $"{p.Name} has a type SqlFill does not know: '{p.TypeName}' (value: {Show(p.Value)}). " +
                    "Use --lenient to insert the value as written.");
            }

            string asWritten = p.IsNull ? "NULL" : p.WasQuoted ? Quote(p.Value!, s.Dialect, unicode: true) : p.Value!;
            return new FormattedValue(asWritten, p.TypeName, null, $"{p.Name}: unknown type '{p.TypeName}', inserted the value as written.");
        }

        if (p.IsNull)
        {
            return new FormattedValue("NULL", typeText ?? type?.ToString() ?? "NULL", type, null);
        }

        string value = p.Value!;
        if (type is null)
        {
            type = Guess(p);
            typeText = $"{type} (guessed)";
        }

        string description = typeText ?? type.Value.ToString();

        try
        {
            return new FormattedValue(FormatTyped(type.Value, value, p, s), description, type, null);
        }
        catch (FormatException ex)
        {
            if (!s.Lenient)
            {
                throw new FillException(
                    $"{p.Name}: {ex.Message} Use --culture to say how the log writes numbers and dates, " +
                    "or --lenient to insert the value as written.");
            }

            string asWritten = p.WasQuoted ? Quote(value, s.Dialect, unicode: true) : value;
            return new FormattedValue(asWritten, description, type, $"{p.Name}: {ex.Message} Inserted the value as written.");
        }
    }

    /// <summary>Writes a string literal, escaping quotes (and backslashes for MySQL).</summary>
    public static string Quote(string value, Dialect dialect, bool unicode)
    {
        string escaped = value;
        if (dialect == Dialect.MySql) escaped = escaped.Replace("\\", "\\\\");
        escaped = escaped.Replace("'", "''");
        return (dialect == Dialect.MsSql && unicode ? "N'" : "'") + escaped + "'";
    }

    /// <summary>Picks a type for a value whose log gives none (EF Core leaves it out for common types).</summary>
    private static DbType Guess(SqlParameter p)
    {
        if (p.Size is > 0) return DbType.String;

        string v = p.Value!.Trim();
        if (v.Equals("true", StringComparison.OrdinalIgnoreCase) || v.Equals("false", StringComparison.OrdinalIgnoreCase))
            return DbType.Boolean;
        if (IntegerPattern().IsMatch(v)) return DbType.Int64;
        if (DecimalPattern().IsMatch(v)) return DbType.Decimal;
        return DbType.String;
    }

    private static string FormatTyped(DbType type, string value, SqlParameter p, FormatSettings s)
    {
        var d = s.Dialect;
        switch (type)
        {
            case DbType.String:
            case DbType.StringFixedLength:
            case DbType.Xml:
                return Quote(value, d, unicode: true);
            case DbType.AnsiString:
            case DbType.AnsiStringFixedLength:
                return Quote(value, d, unicode: false);
            case DbType.Byte:
            case DbType.SByte:
            case DbType.Int16:
            case DbType.Int32:
            case DbType.Int64:
            case DbType.UInt16:
            case DbType.UInt32:
            case DbType.UInt64:
                return FormatInteger(value, s);
            case DbType.Decimal:
            case DbType.Currency:
            case DbType.VarNumeric:
            case DbType.Double:
            case DbType.Single:
                return FormatNumber(value, s);
            case DbType.Boolean:
                return FormatBoolean(value, d);
            case DbType.Date:
                return FormatDate(ParseDateTime(value, s), d);
            case DbType.Time:
                return FormatTime(value, s, d);
            case DbType.DateTime:
                return FormatDateTime(ParseDateTime(value, s), d, sqlServerDigits: 3);
            case DbType.DateTime2:
                return FormatDateTime(ParseDateTime(value, s), d, sqlServerDigits: 7);
            case DbType.DateTimeOffset:
                return FormatDateTimeOffset(value, s, d);
            case DbType.Guid:
                return FormatGuid(value, d);
            case DbType.Binary:
                return FormatBinary(value, d);
            case DbType.Object:
                return p.WasQuoted ? Quote(value, d, unicode: true) : value;
            default:
                throw new FormatException($"the type {type} is not supported.");
        }
    }

    private static IEnumerable<CultureInfo> Cultures(FormatSettings s) =>
        s.Culture is null ? [Invariant, CultureInfo.CurrentCulture] : [s.Culture, Invariant];

    private static string FormatInteger(string value, FormatSettings s)
    {
        foreach (var culture in Cultures(s))
        {
            if (decimal.TryParse(value.Trim(), NumberStyles.Integer, culture, out var n))
                return n.ToString(Invariant);
        }

        throw new FormatException($"could not read '{value}' as a whole number.");
    }

    private static string FormatNumber(string value, FormatSettings s)
    {
        string v = value.Trim();
        foreach (var culture in Cultures(s))
        {
            if (decimal.TryParse(v, NumberStyles.Float, culture, out var m))
                return m.ToString(Invariant);
        }

        foreach (var culture in Cultures(s))
        {
            if (double.TryParse(v, NumberStyles.Float, culture, out var dbl) && double.IsFinite(dbl))
                return dbl.ToString("R", Invariant);
        }

        throw new FormatException($"could not read '{value}' as a number.");
    }

    private static string FormatBoolean(string value, Dialect d)
    {
        bool result = value.Trim().ToLowerInvariant() switch
        {
            "true" or "1" => true,
            "false" or "0" => false,
            _ => throw new FormatException($"could not read '{value}' as true or false."),
        };

        return d is Dialect.Postgres or Dialect.MySql
            ? (result ? "TRUE" : "FALSE")
            : (result ? "1" : "0");
    }

    private static DateTime ParseDateTime(string value, FormatSettings s)
    {
        string v = value.Trim();
        if (DateTime.TryParseExact(v, IsoDateTimeFormats, Invariant, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.RoundtripKind, out var iso))
            return iso;

        foreach (var culture in s.Culture is null ? [CultureInfo.CurrentCulture, Invariant] : new[] { s.Culture, Invariant })
        {
            if (DateTime.TryParse(v, culture, DateTimeStyles.AllowWhiteSpaces, out var dt))
                return dt;
        }

        throw new FormatException($"could not read '{value}' as a date and time.");
    }

    /// <summary>The fraction of a second as ".1234567", cut to <paramref name="digits"/> digits, without trailing zeros.</summary>
    private static string Fraction(long ticks, int digits)
    {
        long fractionTicks = ticks % TimeSpan.TicksPerSecond;
        string text = fractionTicks.ToString("0000000", Invariant)[..digits].TrimEnd('0');
        return text.Length == 0 ? "" : "." + text;
    }

    private static string FormatDate(DateTime dt, Dialect d) => d switch
    {
        // yyyyMMdd is read the same way whatever the server's language and DATEFORMAT settings are.
        Dialect.MsSql => $"'{dt.ToString("yyyyMMdd", Invariant)}'",
        Dialect.Oracle => $"DATE '{dt.ToString("yyyy-MM-dd", Invariant)}'",
        _ => $"'{dt.ToString("yyyy-MM-dd", Invariant)}'",
    };

    private static string FormatDateTime(DateTime dt, Dialect d, int sqlServerDigits)
    {
        string date = dt.ToString("yyyy-MM-dd", Invariant);
        string time = dt.ToString("HH:mm:ss", Invariant);
        return d switch
        {
            // The 'T' form is read the same way whatever the server's language and DATEFORMAT settings are.
            Dialect.MsSql => $"'{date}T{time}{Fraction(dt.Ticks, sqlServerDigits)}'",
            Dialect.Postgres or Dialect.MySql => $"'{date} {time}{Fraction(dt.Ticks, 6)}'",
            Dialect.Oracle => $"TIMESTAMP '{date} {time}{Fraction(dt.Ticks, 7)}'",
            _ => $"'{date} {time}{Fraction(dt.Ticks, 7)}'",
        };
    }

    private static string FormatTime(string value, FormatSettings s, Dialect d)
    {
        string v = value.Trim();
        TimeSpan time;
        if (!TimeSpan.TryParse(v, Invariant, out time) && !(s.Culture is not null && TimeSpan.TryParse(v, s.Culture, out time)))
        {
            time = ParseDateTime(v, s).TimeOfDay;
        }

        string text = $"{time.Hours:00}:{time.Minutes:00}:{time.Seconds:00}{Fraction(time.Ticks, d is Dialect.Postgres or Dialect.MySql ? 6 : 7)}";
        return $"'{text}'";
    }

    private static string FormatDateTimeOffset(string value, FormatSettings s, Dialect d)
    {
        string v = value.Trim();
        DateTimeOffset dto;
        if (!DateTimeOffset.TryParseExact(v, IsoDateTimeFormats, Invariant, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out dto))
        {
            bool parsed = false;
            foreach (var culture in s.Culture is null ? [CultureInfo.CurrentCulture, Invariant] : new[] { s.Culture, Invariant })
            {
                if (DateTimeOffset.TryParse(v, culture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeUniversal, out dto))
                {
                    parsed = true;
                    break;
                }
            }

            if (!parsed) throw new FormatException($"could not read '{value}' as a date and time with offset.");
        }

        string date = dto.ToString("yyyy-MM-dd", Invariant);
        string time = dto.ToString("HH:mm:ss", Invariant);
        string offset = dto.ToString("zzz", Invariant);
        return d switch
        {
            Dialect.MsSql => $"'{date}T{time}{Fraction(dto.Ticks, 7)}{offset}'",
            Dialect.Oracle => $"TIMESTAMP '{date} {time}{Fraction(dto.Ticks, 7)} {offset}'",
            Dialect.Sqlite => $"'{date} {time}{Fraction(dto.Ticks, 7)}{offset}'",
            _ => $"'{date} {time}{Fraction(dto.Ticks, 6)}{offset}'",
        };
    }

    private static string FormatGuid(string value, Dialect d)
    {
        if (!Guid.TryParse(value.Trim(), out var guid))
            throw new FormatException($"could not read '{value}' as a GUID.");

        // Oracle has no GUID type; NHibernate and EF Core store it as RAW(16) in .NET byte order.
        return d == Dialect.Oracle
            ? $"HEXTORAW('{Convert.ToHexString(guid.ToByteArray())}')"
            : $"'{guid:D}'";
    }

    private static string FormatBinary(string value, Dialect d)
    {
        string v = value.Trim();
        string hex = v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? v[2..] : v;
        if (!HexPattern().IsMatch(hex))
            throw new FormatException($"the binary value is not in the log (it shows '{Show(value)}').");

        hex = hex.ToUpperInvariant();
        return d switch
        {
            Dialect.MsSql => "0x" + hex,
            Dialect.Postgres => $"'\\x{hex}'::bytea",
            Dialect.Oracle => $"HEXTORAW('{hex}')",
            _ => $"X'{hex}'",
        };
    }

    private static string Show(string? value) =>
        value is null ? "NULL" : value.Length > 60 ? value[..57] + "..." : value;

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)$")]
    private static partial Regex IntegerPattern();

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)\.[0-9]+$")]
    private static partial Regex DecimalPattern();

    [GeneratedRegex(@"^[0-9A-Fa-f]*$")]
    private static partial Regex HexPattern();
}
