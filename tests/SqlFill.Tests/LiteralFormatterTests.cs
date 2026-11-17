namespace SqlFill.Tests;

public class LiteralFormatterTests
{
    [Theory]
    [InlineData("'Ann'", "String", Dialect.MsSql, "SELECT N'Ann'")]
    [InlineData("'Ann'", "AnsiString", Dialect.MsSql, "SELECT 'Ann'")]
    [InlineData("'Ann'", "String", Dialect.Postgres, "SELECT 'Ann'")]
    [InlineData("'it's'", "String", Dialect.MsSql, "SELECT N'it''s'")]
    [InlineData(@"'a\b'", "String", Dialect.MySql, @"SELECT 'a\\b'")]
    [InlineData(@"'a\b'", "String", Dialect.MsSql, @"SELECT N'a\b'")]
    public void Strings_are_quoted_and_escaped_for_each_dialect(string value, string type, Dialect dialect, string expected) =>
        Assert.Equal(expected, Fill.NhValue(value, type, dialect));

    [Theory]
    [InlineData("42", "Int32", "SELECT 42")]
    [InlineData("-7", "Int16", "SELECT -7")]
    [InlineData("255", "Byte", "SELECT 255")]
    [InlineData("9223372036854775807", "Int64", "SELECT 9223372036854775807")]
    [InlineData("1.50", "Decimal", "SELECT 1.50")]
    [InlineData("1E+20", "Double", "SELECT 100000000000000000000")]
    [InlineData("-0.25", "Single", "SELECT -0.25")]
    public void Numbers_are_written_in_invariant_form(string value, string type, string expected) =>
        Assert.Equal(expected, Fill.NhValue(value, type));

    [Fact]
    public void Numbers_written_with_a_decimal_comma_are_read_with_the_given_culture() =>
        Assert.Equal("SELECT 1.5", Fill.NhValue("1,5", "Decimal", culture: "de-DE"));

    [Theory]
    [InlineData("True", Dialect.MsSql, "SELECT 1")]
    [InlineData("False", Dialect.MsSql, "SELECT 0")]
    [InlineData("True", Dialect.Postgres, "SELECT TRUE")]
    [InlineData("False", Dialect.MySql, "SELECT FALSE")]
    [InlineData("True", Dialect.Sqlite, "SELECT 1")]
    public void Booleans_follow_the_dialect(string value, Dialect dialect, string expected) =>
        Assert.Equal(expected, Fill.NhValue(value, "Boolean", dialect));

    [Theory]
    [InlineData("2026-11-17T10:30:00.1234567", "DateTime", Dialect.MsSql, "SELECT '2026-11-17T10:30:00.123'")]
    [InlineData("2026-11-17T10:30:00.1234567", "DateTime2", Dialect.MsSql, "SELECT '2026-11-17T10:30:00.1234567'")]
    [InlineData("2026-01-01T00:00:00", "DateTime2", Dialect.MsSql, "SELECT '2026-01-01T00:00:00'")]
    [InlineData("2026-11-17T10:30:00.1234567", "DateTime", Dialect.Postgres, "SELECT '2026-11-17 10:30:00.123456'")]
    [InlineData("2026-11-17T10:30:00", "DateTime", Dialect.Oracle, "SELECT TIMESTAMP '2026-11-17 10:30:00'")]
    [InlineData("2026-11-17", "Date", Dialect.MsSql, "SELECT '20261117'")]
    [InlineData("2026-11-17", "Date", Dialect.Oracle, "SELECT DATE '2026-11-17'")]
    [InlineData("10:30:15.5", "Time", Dialect.MsSql, "SELECT '10:30:15.5'")]
    [InlineData("2026-11-17T10:30:00+02:00", "DateTimeOffset", Dialect.MsSql, "SELECT '2026-11-17T10:30:00+02:00'")]
    public void Dates_and_times_are_written_in_a_form_each_database_reads_reliably(string value, string type, Dialect dialect, string expected) =>
        Assert.Equal(expected, Fill.NhValue(value, type, dialect));

    [Fact]
    public void Dates_in_a_local_format_are_read_with_the_given_culture() =>
        Assert.Equal("SELECT '2026-11-17T15:52:00'", Fill.NhValue("17.11.2026 15:52:00", "DateTime2", culture: "de-DE"));

    [Theory]
    [InlineData(Dialect.MsSql, "SELECT '3f2504e0-4f89-11d3-9a0c-0305e82c3301'")]
    [InlineData(Dialect.Oracle, "SELECT HEXTORAW('E004253F894FD3119A0C0305E82C3301')")]
    public void Guids_follow_the_dialect(Dialect dialect, string expected) =>
        Assert.Equal(expected, Fill.NhValue("3f2504e0-4f89-11d3-9a0c-0305e82c3301", "Guid", dialect));

    [Theory]
    [InlineData(Dialect.MsSql, "SELECT 0x0A1B")]
    [InlineData(Dialect.Postgres, @"SELECT '\x0A1B'::bytea")]
    [InlineData(Dialect.MySql, "SELECT X'0A1B'")]
    [InlineData(Dialect.Oracle, "SELECT HEXTORAW('0A1B')")]
    public void Binary_values_follow_the_dialect(Dialect dialect, string expected) =>
        Assert.Equal(expected, Fill.NhValue("0x0a1b", "Binary", dialect));

    [Fact]
    public void Null_stays_null() =>
        Assert.Equal("SELECT NULL", Fill.NhValue("NULL", "Int32"));

    [Fact]
    public void An_unknown_type_stops_with_an_error()
    {
        var ex = Assert.Throws<FillException>(() => Fill.NhValue("1", "Weird"));
        Assert.Contains("'Weird'", ex.Message);
    }

    [Fact]
    public void A_value_that_does_not_match_its_type_stops_with_an_error_that_does_not_repeat_the_value()
    {
        var ex = Assert.Throws<FillException>(() => Fill.NhValue("secret-password", "Int32"));
        Assert.DoesNotContain("secret", ex.Message);
        Assert.Contains("@p0", ex.Message);
    }

    [Fact]
    public void Lenient_keeps_a_single_literal_as_written_and_says_so()
    {
        var q = Fill.One("SELECT @p0;@p0 = 5 [Type: Weird (0:0:0)]", lenient: true);
        Assert.Equal("SELECT 5", q.Sql);
        Assert.Contains(q.Warnings, w => w.Contains("inserted the value as written"));
    }

    [Fact]
    public void Lenient_never_inserts_sql_code_but_quotes_it_as_a_string()
    {
        var q = Fill.One("SELECT @p0;@p0 = 1; DROP TABLE x [Type: Weird (0:0:0)]", lenient: true);
        Assert.Equal("SELECT N'1; DROP TABLE x'", q.Sql);
        Assert.Contains(q.Warnings, w => w.Contains("quoted string"));
    }

    [Theory]
    [InlineData("1", true)]
    [InlineData("-1.5", true)]
    [InlineData("1.5e+000", true)]
    [InlineData("0x0A1B", true)]
    [InlineData("N'it''s'", true)]
    [InlineData("NULL", true)]
    [InlineData("1; DROP TABLE Users", false)]
    [InlineData("1 OR 1=1", false)]
    [InlineData("'a' + 'b'", false)]
    [InlineData("'unterminated", false)]
    [InlineData("1 -- comment", false)]
    public void IsSingleLiteral_accepts_one_value_only(string text, bool expected) =>
        Assert.Equal(expected, LiteralFormatter.IsSingleLiteral(text, Dialect.MsSql));
}
