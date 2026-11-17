using SqlFill.Cli;

namespace SqlFill.Tests;

public class CliTests
{
    [Fact]
    public void Arguments_starting_with_at_are_values_not_response_files()
    {
        var result = Fill.Get<CliApp>().Parse(["-s", "SELECT @a", "-p", "@a=1"]);
        Assert.Empty(result.Errors);
        Assert.Equal("@a=1", result.GetValue<string?>("--params"));
    }

    [Theory]
    [InlineData("watch", "app.log", true)]
    [InlineData("config", "show", true)]
    [InlineData("SELECT 1", null, false)]
    public void The_log_entry_argument_is_only_shown_in_the_main_command_help(string first, string? second, bool hidden)
    {
        var result = Fill.Get<CliApp>().Parse(second is null ? [first] : [first, second]);
        var root = result.RootCommandResult.Command;
        Assert.Equal(hidden, root.Arguments.Single(a => a.Name == "entry").Hidden);
    }

    [Theory]
    [InlineData("SELECT * FROM T WHERE A = @p0", null)]
    [InlineData("SELECT 'DELETE me' -- UPDATE\nFROM T", null)]
    [InlineData("UPDATE T SET A = 1", "UPDATE")]
    [InlineData("delete from T", "DELETE")]
    [InlineData("SELECT * INTO NewTable FROM T", "SELECT INTO")]
    [InlineData("EXEC dbo.DoSomething", "EXEC")]
    [InlineData("DROP TABLE T", "DROP")]
    public void Changing_statements_are_found_outside_strings_and_comments(string sql, string? expected) =>
        Assert.Equal(expected, Fill.Get<IChangingSqlDetector>().FindChangingKeyword(sql, Fill.D("mssql")));

    [Fact]
    public void The_connection_description_never_includes_the_password()
    {
        string text = Fill.Get<IQueryRunner>().Describe("Server=db1;Database=Shop;User Id=sa;Password=Secret123");
        Assert.Equal("db1 / Shop", text);
    }

    [Fact]
    public void Connection_strings_can_come_from_an_environment_variable()
    {
        Environment.SetEnvironmentVariable("SQLFILL_TEST_CS", "Data Source=:memory:");
        Assert.Equal("Data Source=:memory:", Fill.Get<IQueryRunner>().ResolveConnectionString("env:SQLFILL_TEST_CS"));
        Assert.Throws<FillException>(() => Fill.Get<IQueryRunner>().ResolveConnectionString("env:SQLFILL_TEST_MISSING"));
    }

    [Fact]
    public void Exec_runs_filled_sql_on_sqlite_and_returns_rows()
    {
        using var connection = Fill.Get<IQueryRunner>().Connect(Fill.D("sqlite"), "Data Source=:memory:");
        Fill.Get<IQueryRunner>().Run(connection, "CREATE TABLE U (Id INTEGER, Name TEXT); INSERT INTO U VALUES (1, 'Ann'), (2, NULL), (3, 'Cy')", 100, 30);

        var q = Fill.Filler.FillTemplate("SELECT Id, Name FROM U WHERE Id >= @a ORDER BY Id", "@a=1", Fill.Options("sqlite"));
        var result = Fill.Get<IQueryRunner>().Run(connection, q.Sql, maxRows: 2, timeoutSeconds: 30);

        var set = Assert.Single(result.Sets);
        Assert.Equal(["Id", "Name"], set.Columns);
        Assert.Equal(3, set.TotalRows);
        Assert.Equal(2, set.Rows.Count);
        Assert.Equal("1|Ann", Row(set.Rows[0]));
        Assert.Equal("2|(null)", Row(set.Rows[1]));
    }

    private static string Row(string?[] cells) => string.Join('|', cells.Select(c => c ?? "(null)"));

    [Fact]
    public void Exec_reports_rows_affected_for_changes()
    {
        using var connection = Fill.Get<IQueryRunner>().Connect(Fill.D("sqlite"), "Data Source=:memory:");
        Fill.Get<IQueryRunner>().Run(connection, "CREATE TABLE U (Id INTEGER)", 100, 30);
        var result = Fill.Get<IQueryRunner>().Run(connection, "INSERT INTO U VALUES (1), (2)", 100, 30);
        Assert.Empty(result.Sets);
        Assert.Equal(2, result.RecordsAffected);
    }

    [Fact]
    public void Settings_are_checked_before_they_are_stored()
    {
        var config = new UserConfig();
        var store = Fill.Get<IUserConfigStore>();
        store.Set(config, "dialect", "pg");
        Assert.Equal("postgres", config.Dialect);
        store.Set(config, "reformat", "yes");
        Assert.True(config.Reformat);
        Assert.Throws<FillException>(() => store.Set(config, "culture", "xx-XX"));
        Assert.Throws<FillException>(() => store.Set(config, "nosuch", "1"));
    }
}
