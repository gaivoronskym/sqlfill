namespace SqlFill.Dialects;

/// <summary>Oracle. Filling is supported; running queries (<c>--exec</c>) is not.</summary>
public sealed class OracleDialect : SqlDialectBase
{
    public override string Name => "oracle";

    public override string DateLiteral(DateTime value) => $"DATE '{Date(value)}'";

    public override string DateTimeLiteral(DateTime value, bool legacyType) =>
        $"TIMESTAMP '{Date(value)} {Time(value)}{Fraction(value.Ticks, 7)}'";

    public override string DateTimeOffsetLiteral(DateTimeOffset value) =>
        $"TIMESTAMP '{value.ToString("yyyy-MM-dd", Invariant)} {value.ToString("HH:mm:ss", Invariant)}{Fraction(value.Ticks, 7)} {Offset(value)}'";

    /// <summary>Oracle has no GUID type; NHibernate and EF Core store it as RAW(16) in .NET byte order.</summary>
    public override string GuidLiteral(Guid value) => $"HEXTORAW('{Convert.ToHexString(value.ToByteArray())}')";

    public override string BinaryLiteral(string hex) => $"HEXTORAW('{hex}')";
}
