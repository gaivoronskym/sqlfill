using Microsoft.Extensions.DependencyInjection;
using SqlFill.Parsing;

namespace SqlFill.Tests;

/// <summary>Choosing a log format or parameter notation happens through the registered abstractions, not through a switch.</summary>
public class FormatSelectionTests
{
    /// <summary>A made-up log format: "QUERY: SELECT ... | p0=5".</summary>
    private sealed class PipeLog : ILogFormat
    {
        public InputFormat Format => InputFormat.Auto;

        public bool Matches(string record) => record.StartsWith("QUERY:", StringComparison.Ordinal);

        public IReadOnlyList<ParsedQuery> Queries(string record)
        {
            var parts = record["QUERY:".Length..].Split('|');
            var value = parts[1].Split('=');
            var parameter = new SqlParameter { Name = "@" + value[0].Trim(), Value = value[1].Trim(), IsSqlLiteral = true };
            return [new ParsedQuery(parts[0].Trim(), [parameter], "Pipe log")];
        }
    }

    [Fact]
    public void A_new_log_format_needs_only_its_class_and_one_registration()
    {
        using var services = new ServiceCollection()
            .AddSqlFill()
            .AddLogFormat<PipeLog>(readsParameterLists: false)
            .BuildServiceProvider();

        var query = Assert.Single(services.GetRequiredService<IFilledQueries>().FromLog("QUERY: SELECT * FROM T WHERE Id = @p0 | p0=5", Fill.Options()));

        Assert.Equal("SELECT * FROM T WHERE Id = 5", query.Sql);
        Assert.Equal("Pipe log", query.Source);
    }

    [Fact]
    public void Each_log_format_is_detected_by_its_own_class()
    {
        var reader = Fill.Services.GetRequiredService<ILogFormats>();

        Assert.IsType<NHibernateLog>(reader.Matching("SELECT @p0;@p0 = 1 [Type: Int32 (0:0:0)]"));
        Assert.IsType<EfCoreLog>(reader.Matching("Executed DbCommand (1ms) [Parameters=[@p0='1'], CommandType='Text', CommandTimeout='30']\nSELECT @p0"));
        Assert.IsType<SpExecuteSqlCall>(reader.Matching("exec sp_executesql N'SELECT @p0',N'@p0 int',@p0=1"));
        Assert.Null(reader.Matching("SELECT 1"));
    }

    [Theory]
    [InlineData("@p0 = 1 [Type: Int32 (0:0:0)]", "1")]
    [InlineData("[Parameters=[@p0='1']]", "1")]
    [InlineData("@p0=N'x'", "N'x'")]
    public void Parameter_lists_go_to_the_notation_that_matches_them_and_otherwise_to_the_literal_notation(string list, string expectedValue)
    {
        var reader = Fill.Services.GetRequiredService<IParameterNotations>();
        var parameter = Assert.Single(reader.Parameters(list, InputFormat.Auto));
        Assert.Equal(expectedValue, parameter.Value);
    }

    [Fact]
    public void From_params_forces_the_literal_notation_even_for_an_NHibernate_looking_list()
    {
        var reader = Fill.Services.GetRequiredService<IParameterNotations>();
        Assert.Throws<FillException>(() => reader.Parameters("@p0 = 1 [Type: Int32 (0:0:0)]", InputFormat.Params)
            .Select(p => Fill.Get<ISqlLiterals>().Of(p, new FormatSettings(Fill.D("mssql")))).ToList());
    }

    [Fact]
    public void The_known_notations_need_a_fallback_notation()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new KnownParameterNotations([]));
        Assert.Contains("Params", ex.Message);
    }
}
