using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace SqlFill.Dialects;

/// <summary>SQLite. Uses the standard SQL behaviour of <see cref="SqlDialectBase"/> apart from bracketed names.</summary>
public sealed class SqliteDialect : SqlDialectBase
{
    public override string Name => "sqlite";

    public override SqlSyntax Syntax { get; } = new() { BracketQuotedNames = true };

    public override DbProviderFactory ProviderFactory => SqliteFactory.Instance;
}
