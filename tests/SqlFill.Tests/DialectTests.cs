using Microsoft.Extensions.DependencyInjection;
using SqlFill.Cli;
using SqlFill.Dialects;

namespace SqlFill.Tests;

/// <summary>Databases are separate <see cref="ISqlDialect"/> classes, found through <see cref="ISqlDialectProvider"/>.</summary>
public class DialectTests
{
    /// <summary>A made-up database that writes booleans as 'Y'/'N' and otherwise follows standard SQL.</summary>
    private sealed class YesNoDialect : SqlDialectBase
    {
        public override string Name => "yesno";

        public override string BooleanLiteral(bool value) => value ? "'Y'" : "'N'";
    }

    [Theory]
    [InlineData("mssql", typeof(MsSqlDialect))]
    [InlineData("SqlServer", typeof(MsSqlDialect))]
    [InlineData("pg", typeof(PostgresDialect))]
    [InlineData("mariadb", typeof(MySqlDialect))]
    [InlineData("sqlite", typeof(SqliteDialect))]
    [InlineData("oracle", typeof(OracleDialect))]
    public void Dialects_are_found_by_name_or_alias(string name, Type expected) =>
        Assert.IsType(expected, Fill.D(name));

    [Fact]
    public void Sql_server_is_the_default() =>
        Assert.IsType<MsSqlDialect>(Fill.Dialects.Default);

    [Fact]
    public void An_unknown_name_lists_the_registered_dialects()
    {
        var ex = Assert.Throws<FillException>(() => Fill.D("db2"));
        Assert.Contains("mssql, postgres, mysql, sqlite, oracle", ex.Message);
    }

    [Fact]
    public void A_new_database_needs_only_its_dialect_class_and_one_registration()
    {
        using var services = new ServiceCollection()
            .AddSqlFill()
            .AddSingleton<ISqlDialect, YesNoDialect>()
            .BuildServiceProvider();

        var options = new FillOptions { Dialect = services.GetRequiredService<ISqlDialectProvider>().Get("yesno") };
        var query = Assert.Single(services.GetRequiredService<ISqlFiller>()
            .FillLog("SELECT @p0, @p1;@p0 = True [Type: Boolean (0:0:0)], @p1 = 'a' [Type: String (4000:0:0)]", options));

        // Its own boolean format, and the standard behaviour from SqlDialectBase for strings.
        Assert.Equal("SELECT 'Y', 'a'", query.Sql);
    }

    [Fact]
    public void Two_dialects_with_the_same_name_are_refused()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new SqlDialectProvider([new MsSqlDialect(), new MsSqlDialect()]));
        Assert.Contains("'mssql'", ex.Message);
    }

    [Fact]
    public void Exec_explains_when_a_dialect_has_no_provider()
    {
        var ex = Assert.Throws<FillException>(() => Fill.Get<IQueryRunner>().Connect(Fill.D("oracle"), "Data Source=x"));
        Assert.Contains("does not support oracle", ex.Message);
    }

    [Theory]
    [InlineData("mssql", true)]
    [InlineData("postgres", false)]
    [InlineData("sqlite", false)]
    public void Only_dialects_with_variables_support_declare(string name, bool expected) =>
        Assert.Equal(expected, Fill.D(name).SupportsDeclare);

    [Theory]
    [InlineData("mssql", "SELECT [a b] FROM t", "[a b]")]
    [InlineData("mysql", "SELECT `a b` FROM t", "`a b`")]
    [InlineData("sqlite", "SELECT [a b] FROM t", "[a b]")]
    public void The_lexer_follows_each_dialects_quoting_rules(string name, string sql, string quotedName) =>
        Assert.Contains(Fill.Get<ISqlLexer>().Lex(sql, Fill.D(name)), t => t.Kind == TokenKind.QuotedIdentifier && t.Text == quotedName);
}
