using SqlFill.Output;

namespace SqlFill.Tests;

public class OutputTests
{
    private const string Entry =
        "SELECT o.Id FROM Orders o WHERE o.Total BETWEEN @p0 AND @p1 AND o.Name = @p2;" +
        "@p0 = 10.5 [Type: Decimal (0:18:2)], @p1 = 99 [Type: Int32 (0:0:0)], @p2 = 'Ann' [Type: String (100:0:0)]";

    [Fact]
    public void Declare_keeps_the_query_and_puts_typed_declarations_above_it()
    {
        var q = Fill.One(Entry, declare: true);
        Assert.Equal(
            "DECLARE @p0 DECIMAL(18, 2) = 10.5;\n" +
            "DECLARE @p1 INT = 99;\n" +
            "DECLARE @p2 NVARCHAR(100) = N'Ann';\n" +
            "\n" +
            "SELECT o.Id FROM Orders o WHERE o.Total BETWEEN @p0 AND @p1 AND o.Name = @p2",
            q.Sql);
    }

    [Fact]
    public void Declare_uses_the_types_sp_executesql_declares()
    {
        var q = Fill.One("exec sp_executesql N'SELECT @p0',N'@p0 varchar(20)',@p0='x'", declare: true);
        Assert.StartsWith("DECLARE @p0 varchar(20) = 'x';", q.Sql);
    }

    [Fact]
    public void Declare_is_refused_for_databases_without_variables()
    {
        var ex = Assert.Throws<FillException>(() => Fill.One(Entry, "postgres", declare: true));
        Assert.Contains("not available for postgres", ex.Message);
    }

    [Fact]
    public void Reformat_on_sql_server_uses_the_tsql_formatter()
    {
        var q = Fill.One(Entry, reformat: true);
        Assert.Equal(
            "SELECT o.Id\n" +
            "FROM   Orders AS o\n" +
            "WHERE  o.Total BETWEEN 10.5 AND 99\n" +
            "       AND o.Name = N'Ann';",
            q.Sql);
    }

    [Fact]
    public void Reformat_with_declare_keeps_the_declarations_together()
    {
        var q = Fill.One(Entry, declare: true, reformat: true);
        Assert.StartsWith(
            "DECLARE @p0 AS DECIMAL (18, 2) = 10.5;\n" +
            "DECLARE @p1 AS INT = 99;\n" +
            "DECLARE @p2 AS NVARCHAR (100) = N'Ann';\n" +
            "\n" +
            "SELECT",
            q.Sql);
    }

    [Fact]
    public void Reformat_warns_when_the_tsql_formatter_drops_comments()
    {
        var q = Fill.One("SELECT * FROM T -- note\nWHERE A = @p0;@p0 = 1 [Type: Int32 (0:0:0)]", reformat: true);
        Assert.Contains(q.Warnings, w => w.Contains("removed the comments"));
    }

    [Fact]
    public void Basic_layout_puts_clauses_on_lines_and_indents_subqueries()
    {
        string sql = Fill.Get<BasicSqlFormatter>().Format(
            "SELECT a, b FROM t INNER JOIN u ON u.id = t.id AND u.x = 1 WHERE a BETWEEN 1 AND 2 AND b IN (SELECT id FROM v WHERE k = 7) ORDER BY a",
            Fill.D("postgres"));

        Assert.Equal(
            "SELECT a, b\n" +
            "FROM t\n" +
            "INNER JOIN u\n" +
            "    ON u.id = t.id\n" +
            "    AND u.x = 1\n" +
            "WHERE a BETWEEN 1 AND 2\n" +
            "    AND b IN (\n" +
            "        SELECT id\n" +
            "        FROM v\n" +
            "        WHERE k = 7\n" +
            "    )\n" +
            "ORDER BY a",
            sql);
    }

    [Fact]
    public void Basic_layout_leaves_function_calls_and_strings_alone() =>
        Assert.Equal(
            "SELECT LEFT(name, 3), 'a  b'\nFROM t",
            Fill.Get<BasicSqlFormatter>().Format("SELECT  LEFT(name, 3),  'a  b'  FROM t", Fill.D("postgres")));

    [Fact]
    public void Highlighting_only_adds_colour_codes()
    {
        const string sql = "SELECT N'x', 1 -- c\nFROM T WHERE a = @left";
        string coloured = Fill.Get<ISqlHighlighter>().Highlight(sql, Fill.D("mssql"));
        string stripped = System.Text.RegularExpressions.Regex.Replace(coloured, "\u001b\\[[0-9;]*m", "");
        Assert.Equal(sql, stripped);
        Assert.Contains("\u001b[1;30;43m@left", coloured);
    }
}
