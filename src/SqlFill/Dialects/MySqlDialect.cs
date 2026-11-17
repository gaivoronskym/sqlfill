using System.Data.Common;
using MySqlConnector;

namespace SqlFill.Dialects;

/// <summary>MySQL and MariaDB.</summary>
public sealed class MySqlDialect : SqlDialectBase
{
    public override string Name => "mysql";

    public override IReadOnlyCollection<string> Aliases => ["mariadb"];

    public override SqlSyntax Syntax { get; } = new()
    {
        BacktickQuotedNames = true,
        HashComments = true,
        BackslashEscapes = true,
    };

    public override DbProviderFactory ProviderFactory => MySqlConnectorFactory.Instance;

    /// <summary>MySQL keeps microseconds.</summary>
    protected override int FractionDigits => 6;

    /// <summary>A backslash is an escape character in MySQL strings, so it has to be doubled too.</summary>
    public override string StringLiteral(string value, bool unicode) =>
        base.StringLiteral(value.Replace("\\", "\\\\"), unicode);

    public override string BooleanLiteral(bool value) => value ? "TRUE" : "FALSE";
}
