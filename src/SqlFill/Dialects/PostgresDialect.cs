using System.Data.Common;
using Npgsql;

namespace SqlFill.Dialects;

/// <summary>PostgreSQL.</summary>
public sealed class PostgresDialect : SqlDialectBase
{
    public override string Name => "postgres";

    public override IReadOnlyCollection<string> Aliases => ["postgresql", "pg", "npgsql"];

    public override SqlSyntax Syntax { get; } = new() { DollarQuotedStrings = true };

    public override DbProviderFactory ProviderFactory => NpgsqlFactory.Instance;

    /// <summary>PostgreSQL keeps microseconds.</summary>
    protected override int FractionDigits => 6;

    public override string BooleanLiteral(bool value) => value ? "TRUE" : "FALSE";

    public override string BinaryLiteral(string hex) => $"'\\x{hex}'::bytea";
}
