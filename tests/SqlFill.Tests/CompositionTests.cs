using System.CommandLine;
using Microsoft.Extensions.DependencyInjection;
using SqlFill.Cli;
using SqlFill.Dialects;
using SqlFill.Output;

namespace SqlFill.Tests;

/// <summary>The services are wired through Microsoft DI, and each part can be replaced or extended there.</summary>
public class CompositionTests
{
    [Fact]
    public void Every_registered_service_can_be_created()
    {
        using var services = new ServiceCollection()
            .AddSqlFill()
            .AddSqlFillCli()
            .BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

        Assert.NotNull(services.GetRequiredService<CliApp>());
    }

    /// <summary>A formatter that claims every dialect but can never read the SQL.</summary>
    private sealed class BrokenFormatter : ISqlFormatter
    {
        public string DisplayName => "broken formatter";

        public bool Supports(ISqlDialect dialect) => true;

        public bool TryFormat(string sql, ISqlDialect dialect, ICollection<string> warnings, out string formatted, out string? error)
        {
            formatted = sql;
            error = "always fails";
            return false;
        }
    }

    [Fact]
    public void When_a_formatter_cannot_read_the_sql_the_basic_layout_is_used_with_a_warning()
    {
        using var services = new ServiceCollection()
            .AddSingleton<ISqlFormatter, BrokenFormatter>()
            .AddSqlFill()
            .BuildServiceProvider();

        var warnings = new List<string>();
        var dialect = services.GetRequiredService<ISqlDialectProvider>().Get("postgres");
        string sql = services.GetRequiredService<ISqlReformatter>().Format("SELECT a FROM t WHERE b = 1", dialect, warnings);

        Assert.Equal("SELECT a\nFROM t\nWHERE b = 1", sql);
        Assert.Equal(["The broken formatter could not read the SQL (always fails); used the basic layout instead."], warnings);
    }

    /// <summary>A made-up command: <c>sqlfill hello</c>.</summary>
    private sealed class HelloCommand : ISubcommand
    {
        public Command Build(SharedOptions shared) => new("hello", "Says hello.");
    }

    [Fact]
    public void A_new_command_needs_only_its_class_and_one_registration()
    {
        using var services = new ServiceCollection()
            .AddSqlFill()
            .AddSqlFillCli()
            .AddTransient<ISubcommand, HelloCommand>()
            .BuildServiceProvider();

        var result = services.GetRequiredService<CliApp>().Parse(["hello"]);

        Assert.Empty(result.Errors);
        Assert.Equal("hello", result.CommandResult.Command.Name);
    }

    [Fact]
    public void Each_command_tree_gets_its_own_options()
    {
        var first = Fill.Get<CliApp>().Parse(["-d", "postgres", "SELECT 1"]);
        var second = Fill.Get<CliApp>().Parse(["SELECT 1"]);

        Assert.Equal("postgres", first.GetValue<string?>("--dialect"));
        Assert.Null(second.GetValue<string?>("--dialect"));
    }
}
