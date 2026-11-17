using System.Data.Common;
using System.Globalization;
using SqlFill.Core;

namespace SqlFill.Dialects;

/// <summary>
/// Standard SQL behaviour. Each database overrides only what it does differently.
/// </summary>
public abstract class SqlDialectBase : ISqlDialect
{
    protected static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public abstract string Name { get; }

    public virtual IReadOnlyCollection<string> Aliases => [];

    public virtual SqlSyntax Syntax { get; } = new();

    public virtual DbProviderFactory? ProviderFactory => null;

    public virtual bool SupportsDeclare => false;

    /// <summary>Digits after the seconds this database keeps in times.</summary>
    protected virtual int FractionDigits => 7;

    public virtual string StringLiteral(string value, bool unicode) => "'" + value.Replace("'", "''") + "'";

    public virtual string BooleanLiteral(bool value) => value ? "1" : "0";

    public virtual string DateLiteral(DateTime value) => $"'{value.ToString("yyyy-MM-dd", Invariant)}'";

    public virtual string DateTimeLiteral(DateTime value, bool legacyType) =>
        $"'{Date(value)} {Time(value)}{Fraction(value.Ticks, FractionDigits)}'";

    public virtual string DateTimeOffsetLiteral(DateTimeOffset value) =>
        $"'{value.ToString("yyyy-MM-dd", Invariant)} {value.ToString("HH:mm:ss", Invariant)}{Fraction(value.Ticks, FractionDigits)}{Offset(value)}'";

    public virtual string TimeLiteral(TimeSpan value) =>
        $"'{value.Hours:00}:{value.Minutes:00}:{value.Seconds:00}{Fraction(value.Ticks, FractionDigits)}'";

    public virtual string GuidLiteral(Guid value) => $"'{value:D}'";

    public virtual string BinaryLiteral(string hex) => $"X'{hex}'";

    public virtual string Declare(string name, SqlParameter parameter, FormattedValue value) =>
        throw new FillException($"--declare is not available for {Name}: it has no variables in plain SQL. It works with --dialect mssql.");

    protected static string Date(DateTime value) => value.ToString("yyyy-MM-dd", Invariant);

    protected static string Time(DateTime value) => value.ToString("HH:mm:ss", Invariant);

    protected static string Offset(DateTimeOffset value) => value.ToString("zzz", Invariant);

    /// <summary>The fraction of a second as ".1234567", cut to <paramref name="digits"/> digits, without trailing zeros.</summary>
    protected static string Fraction(long ticks, int digits)
    {
        long fractionTicks = ticks % TimeSpan.TicksPerSecond;
        string text = fractionTicks.ToString("0000000", Invariant)[..digits].TrimEnd('0');
        return text.Length == 0 ? "" : "." + text;
    }
}
