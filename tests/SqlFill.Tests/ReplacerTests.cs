namespace SqlFill.Tests;

public class ReplacerTests
{
    private static ReplaceResult Replace(string sql, Dialect dialect, params (string Name, string Literal)[] values) =>
        ParameterReplacer.Replace(sql, values, dialect);

    [Fact]
    public void P1_does_not_match_inside_P10() =>
        Assert.Equal("SELECT 1, 10", Replace("SELECT @p1, @p10", Dialect.MsSql, ("@p1", "1"), ("@p10", "10")).Sql);

    [Fact]
    public void Placeholders_in_strings_quoted_names_and_comments_are_left_alone()
    {
        var result = Replace(
            "SELECT '@p0', [@p0], \"@p0\" -- @p0\n/* @p0 */ , @p0",
            Dialect.MsSql,
            ("@p0", "1"));

        Assert.Equal("SELECT '@p0', [@p0], \"@p0\" -- @p0\n/* @p0 */ , 1", result.Sql);
    }

    [Fact]
    public void Names_match_without_regard_to_case() =>
        Assert.Equal("SELECT 1", Replace("SELECT @P0", Dialect.MsSql, ("@p0", "1")).Sql);

    [Fact]
    public void Dollar_signs_in_values_are_inserted_literally() =>
        Assert.Equal("SELECT '$1 $$'", Replace("SELECT @p0", Dialect.MsSql, ("@p0", "'$1 $$'")).Sql);

    [Fact]
    public void Question_marks_are_filled_in_order_when_the_counts_match() =>
        Assert.Equal("SELECT 1, 'a'", Replace("SELECT ?, ?", Dialect.MySql, ("p0", "1"), ("p1", "'a'")).Sql);

    [Fact]
    public void Question_marks_are_left_and_reported_when_the_counts_differ()
    {
        var result = Replace("SELECT ?, ?", Dialect.MySql, ("p0", "1"));
        Assert.Equal("SELECT ?, ?", result.Sql);
        Assert.NotNull(result.PositionalMismatch);
    }

    [Fact]
    public void Colon_names_work_and_postgres_casts_are_not_taken_for_parameters() =>
        Assert.Equal("SELECT x::int, 5", Replace("SELECT x::int, :p0", Dialect.Postgres, (":p0", "5")).Sql);

    [Fact]
    public void Dollar_number_placeholders_work() =>
        Assert.Equal("SELECT 5", Replace("SELECT $1", Dialect.Postgres, ("$1", "5")).Sql);

    [Fact]
    public void Placeholders_without_a_value_are_reported_but_declared_variables_and_system_variables_are_not()
    {
        var result = Replace("DECLARE @x INT; SELECT @p0, @p7, @x, @@ROWCOUNT", Dialect.MsSql, ("@p0", "1"));
        Assert.Equal(["@p7"], result.Unmatched);
    }

    [Fact]
    public void Unused_values_are_reported_by_the_engine()
    {
        var q = FillEngine.FillTemplate("SELECT @p0", "@p0=1, @p9=2", new FillOptions());
        Assert.Contains(q.Warnings, w => w.Contains("@p9 is not used"));
        Assert.False(q.Parameters.Single(p => p.Parameter.Name == "@p9").Used);
    }
}
