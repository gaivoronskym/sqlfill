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
            // Inserted as written, so it must be one value and nothing else: never extra SQL such as
            // "1; DROP TABLE Users".
            if (p.Value is not null && !IsSingleLiteral(p.Value, s.Dialect))
            {
                throw new FillException(
                    $"The value of {p.Name} is not a single SQL value (a number, a 'string', NULL or 0x...), " +
                    "so it was not inserted.");
            }

            return new FormattedValue(p.Value ?? "NULL", typeText ?? "literal", p.DbType, null);
        }

        DbType? type = p.DbType;

        if (type is null && p.TypeName is not null)
        {
            if (!s.Lenient)
            {
                throw new FillException(
                    $"{p.Name} has a type SqlFill does not know: '{p.TypeName}'. " +
                    "Use --lenient to insert the value as written.");
            }

            string asWritten = p.IsNull ? "NULL" : AsWritten(p.Value!, p.WasQuoted, s.Dialect);
            return new FormattedValue(asWritten, p.TypeName, null,
                $"{p.Name}: unknown type '{p.TypeName}'; {HowInserted(p, asWritten)}");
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

            string asWritten = AsWritten(value, p.WasQuoted, s.Dialect);
            return new FormattedValue(asWritten, description, type, $"{p.Name}: {ex.Message.TrimEnd('.')}; {HowInserted(p, asWritten)}");
        }
    }

    /// <summary>Says truthfully what --lenient did with a value.</summary>
    private static string HowInserted(SqlParameter p, string literal) =>
        p.IsNull || literal == p.Value
            ? "inserted the value as written."
            : p.WasQuoted
                ? "inserted the value as a string, as the log shows it."
                : "inserted the value as a quoted string, because as written it is not a single SQL value.";

    /// <summary>
    /// True when the text is exactly one SQL literal: a number (optionally signed), a string, NULL, TRUE or FALSE.
    /// </summary>
    public static bool IsSingleLiteral(string text, Dialect dialect)
    {
        var tokens = SqlLexer.Lex(text.Trim(), dialect).Where(t => t.Kind != TokenKind.Whitespace).ToList();
        return tokens switch
        {
            [{ Kind: TokenKind.String } s] => IsClosedString(s.Text),
            [{ Kind: TokenKind.Number }] => true,
            [{ Kind: TokenKind.Punctuation, Text: "-" or "+" }, { Kind: TokenKind.Number }] => true,
            [{ Kind: TokenKind.Word } w] => w.Text.ToUpperInvariant() is "NULL" or "TRUE" or "FALSE",
            _ => false,
        };
    }

    private static bool IsClosedString(string text) => text.Length >= 2 && text[^1] == '\'' && text.IndexOf('\'') < text.Length - 1;

    /// <summary>A value inserted "as written" (--lenient): kept only if it is one literal, otherwise quoted as a string.</summary>
    private static string AsWritten(string value, bool wasQuoted, Dialect dialect) =>
        wasQuoted || !IsSingleLiteral(value, dialect) ? Quote(value, dialect, unicode: true) : value;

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
                return AsWritten(value, p.WasQuoted, d);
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

        throw new FormatException($"the value is not a whole number.");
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

        throw new FormatException($"the value is not a number.");
    }

    private static string FormatBoolean(string value, Dialect d)
    {
        bool result = value.Trim().ToLowerInvariant() switch
        {
            "true" or "1" => true,
            "false" or "0" => false,
            _ => throw new FormatException($"the value is not true or false."),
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

        throw new FormatException($"the value is not a date and time.");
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

            if (!parsed) throw new FormatException($"the value is not a date and time with an offset.");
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
            throw new FormatException($"the value is not a GUID.");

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
            throw new FormatException($"the binary value is not in the log (only hex like 0x0A1B can be used).");

        hex = hex.ToUpperInvariant();
        return d switch
        {
            Dialect.MsSql => "0x" + hex,
            Dialect.Postgres => $"'\\x{hex}'::bytea",
            Dialect.Oracle => $"HEXTORAW('{hex}')",
            _ => $"X'{hex}'",
        };
    }

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)$")]
    private static partial Regex IntegerPattern();

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)\.[0-9]+$")]
    private static partial Regex DecimalPattern();

    [GeneratedRegex(@"^[0-9A-Fa-f]*$")]
    private static partial Regex HexPattern();
}
