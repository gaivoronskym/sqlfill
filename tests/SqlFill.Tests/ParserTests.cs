namespace SqlFill.Tests;

public class ParserTests
{
    [Fact]
    public void NHibernate_line_with_a_log_prefix_is_filled()
    {
        var q = Fill.One(
            "2026-11-17 10:00:00,123 DEBUG NHibernate.SQL - SELECT * FROM T WHERE Id = @p0 AND Name = @p1;" +
            "@p0 = 5 [Type: Int32 (0:0:0)], @p1 = 'Ann' [Type: String (4000:0:0)]");

        Assert.Equal("SELECT * FROM T WHERE Id = 5 AND Name = N'Ann'", q.Sql);
        Assert.Equal("NHibernate", q.Source);
        Assert.Empty(q.Warnings);
    }

    [Fact]
    public void NHibernate_string_values_may_contain_commas_quotes_and_dollar_signs()
    {
        var q = Fill.One("SELECT @p0, @p1;@p0 = 'it's, a $1 [x] test' [Type: String (4000:0:0)], @p1 = 2 [Type: Int32 (0:0:0)]");
        Assert.Equal("SELECT N'it''s, a $1 [x] test', 2", q.Sql);
    }

    [Fact]
    public void NHibernate_type_is_read_from_the_tag_not_from_the_value()
    {
        var q = Fill.One("SELECT @p0;@p0 = 'Int32 and Boolean' [Type: String (4000:0:0)]");
        Assert.Equal("SELECT N'Int32 and Boolean'", q.Sql);
    }

    [Fact]
    public void NHibernate_batches_give_one_query_per_command()
    {
        var queries = FillEngine.FillLog(
            "Batch commands:\n" +
            "command 0:INSERT INTO T (A) VALUES (@p0);@p0 = 1 [Type: Int32 (0:0:0)]\n" +
            "command 1:INSERT INTO T (A) VALUES (@p0);@p0 = 2 [Type: Int32 (0:0:0)]",
            new FillOptions());

        Assert.Equal(["INSERT INTO T (A) VALUES (1)", "INSERT INTO T (A) VALUES (2)"], queries.Select(q => q.Sql));
    }

    [Fact]
    public void NHibernate_size_precision_and_scale_are_read()
    {
        var q = Fill.One("SELECT @p0;@p0 = 1.5 [Type: Decimal (0:18:2)]");
        var p = Assert.Single(q.Parameters).Parameter;
        Assert.Equal((byte)18, p.Precision);
        Assert.Equal((byte)2, p.Scale);
    }

    [Fact]
    public void Several_log_lines_give_several_queries_and_other_lines_are_skipped()
    {
        var queries = FillEngine.FillLog(
            "2026-11-17 10:00:01 DEBUG NHibernate.SQL - SELECT @p0;@p0 = 1 [Type: Int32 (0:0:0)]\n" +
            "2026-11-17 10:00:02 INFO  App - unrelated\n" +
            "2026-11-17 10:00:03 DEBUG NHibernate.SQL - SELECT @p0;@p0 = 2 [Type: Int32 (0:0:0)]\n",
            new FillOptions());

        Assert.Equal(["SELECT 1", "SELECT 2"], queries.Select(q => q.Sql));
    }

    private const string EfEntry =
        "info: 11/17/2026 10:00:00.000 RelationalEventId.CommandExecuted[20101] (Microsoft.EntityFrameworkCore.Database.Command)\n" +
        "      Executed DbCommand (3ms) [Parameters=[@__name_0='O'Brien' (Size = 4000), @__p_1='5', @__code_2='007', " +
        "@__active_3='True' (DbType = Boolean), @__d_4=NULL (DbType = DateTime)], CommandType='Text', CommandTimeout='30']\n" +
        "      SELECT u.\"Id\"\n" +
        "      FROM \"Users\" AS u\n" +
        "      WHERE u.\"Name\" = @__name_0 AND u.\"Code\" = @__code_2 AND u.\"Active\" = @__active_3 AND u.\"D\" IS @__d_4\n" +
        "      LIMIT @__p_1";

    [Fact]
    public void EF_Core_entry_is_filled_and_its_indentation_removed()
    {
        var q = Fill.One(EfEntry, Dialect.Postgres);
        Assert.Equal(
            "SELECT u.\"Id\"\n" +
            "FROM \"Users\" AS u\n" +
            "WHERE u.\"Name\" = 'O''Brien' AND u.\"Code\" = '007' AND u.\"Active\" = TRUE AND u.\"D\" IS NULL\n" +
            "LIMIT 5",
            q.Sql);
        Assert.Equal("EF Core", q.Source);
    }

    [Fact]
    public void EF_Core_values_without_a_type_are_guessed_and_leading_zeros_stay_text()
    {
        var q = Fill.One(EfEntry, Dialect.Postgres);
        Assert.Equal("Int64 (guessed)", q.Parameters.Single(p => p.Parameter.Name == "@__p_1").TypeDescription);
        Assert.Equal("'007'", q.Parameters.Single(p => p.Parameter.Name == "@__code_2").Literal);
    }

    [Fact]
    public void EF_Core_hidden_values_stop_with_advice()
    {
        var ex = Assert.Throws<FillException>(() => Fill.One(
            "Executed DbCommand (1ms) [Parameters=[@__p_0='?' (DbType = Int32)], CommandType='Text', CommandTimeout='30']\nSELECT @__p_0"));
        Assert.Contains("EnableSensitiveDataLogging", ex.Message);
    }

    [Fact]
    public void Sp_executesql_values_are_inserted_as_written_and_the_sql_is_unescaped()
    {
        var q = Fill.One("exec sp_executesql N'SELECT * FROM T WHERE a = @p0 AND b = @p1 AND c = ''x''',N'@p0 int,@p1 nvarchar(50)',@p0=1,@p1=N'it''s'");
        Assert.Equal("SELECT * FROM T WHERE a = 1 AND b = N'it''s' AND c = 'x'", q.Sql);
        Assert.Equal("nvarchar(50)", q.Parameters[1].Parameter.DeclaredSqlType);
    }

    [Fact]
    public void Sp_executesql_rejects_a_value_that_is_more_than_one_literal()
    {
        var ex = Assert.Throws<FillException>(() =>
            Fill.One("exec sp_executesql N'SELECT * FROM U WHERE Id = @p0',N'@p0 int',@p0=1; DROP TABLE Users"));
        Assert.Contains("not a single SQL value", ex.Message);
    }

    [Fact]
    public void Template_with_hand_written_literals_is_filled()
    {
        var q = FillEngine.FillTemplate("UPDATE T SET A = @a WHERE B = @b", "@a=N'x, y', @b=NULL", new FillOptions());
        Assert.Equal("UPDATE T SET A = N'x, y' WHERE B = NULL", q.Sql);
    }

    [Fact]
    public void Template_with_an_NHibernate_parameter_list_is_filled()
    {
        var q = FillEngine.FillTemplate("SELECT @p0", "@p0 = 7 [Type: Int32 (0:0:0)]", new FillOptions());
        Assert.Equal("SELECT 7", q.Sql);
    }

    [Fact]
    public void Template_rejects_sql_code_as_a_value() =>
        Assert.Throws<FillException>(() => FillEngine.FillTemplate("SELECT @a", "@a=1 OR 1=1", new FillOptions()));

    [Fact]
    public void Input_without_a_query_explains_what_is_supported()
    {
        var ex = Assert.Throws<FillException>(() => Fill.One("SELECT 1"));
        Assert.Contains("--sql with --params", ex.Message);
    }
}
