using Microsoft.Extensions.DependencyInjection;
using SqlFill.Parsing;

namespace SqlFill.Tests;

/// <summary>Choosing a parser happens through the registered abstractions, not through a switch.</summary>
public class ParserSelectionTests
{
    /// <summary>A made-up log format: "QUERY: SELECT ... | p0=5".</summary>
    private sealed class PipeLogParser : ILogParser
    {
        public InputFormat Format => InputFormat.Auto;

        public bool CanParse(string record) => record.StartsWith("QUERY:", StringComparison.Ordinal);

        public IReadOnlyList<ParsedQuery> ParseQueries(string record)
        {
            var parts = record["QUERY:".Length..].Split('|');
            var value = parts[1].Split('=');
            var parameter = new SqlParameter { Name = "@" + value[0].Trim(), Value = value[1].Trim(), IsSqlLiteral = true };
            return [new ParsedQuery(parts[0].Trim(), [parameter], "Pipe log")];
        }
    }

    [Fact]
    public void A_new_log_format_needs_only_its_parser_class_and_one_registration()
    {
        using var services = new ServiceCollection()
            .AddSqlFill()
            .AddLogParser<PipeLogParser>(readsParameterLists: false)
            .BuildServiceProvider();

        var query = Assert.Single(services.GetRequiredService<ISqlFiller>().FillLog("QUERY: SELECT * FROM T WHERE Id = @p0 | p0=5", Fill.Options()));

        Assert.Equal("SELECT * FROM T WHERE Id = 5", query.Sql);
        Assert.Equal("Pipe log", query.Source);
    }

    [Fact]
    public void Each_log_format_is_detected_by_its_own_parser()
    {
        var reader = Fill.Services.GetRequiredService<ILogReader>();

        Assert.IsType<NHibernateLogParser>(reader.Detect("SELECT @p0;@p0 = 1 [Type: Int32 (0:0:0)]"));
        Assert.IsType<EfCoreLogParser>(reader.Detect("Executed DbCommand (1ms) [Parameters=[@p0='1'], CommandType='Text', CommandTimeout='30']\nSELECT @p0"));
        Assert.IsType<SpExecuteSqlLogParser>(reader.Detect("exec sp_executesql N'SELECT @p0',N'@p0 int',@p0=1"));
        Assert.Null(reader.Detect("SELECT 1"));
    }

    [Theory]
    [InlineData("@p0 = 1 [Type: Int32 (0:0:0)]", "1")]
    [InlineData("[Parameters=[@p0='1']]", "1")]
    [InlineData("@p0=N'x'", "N'x'")]
    public void Parameter_lists_go_to_the_parser_that_recognises_them_and_otherwise_to_the_literal_parser(string list, string expectedValue)
    {
        var reader = Fill.Services.GetRequiredService<IParameterListReader>();
        var parameter = Assert.Single(reader.Read(list, InputFormat.Auto));
        Assert.Equal(expectedValue, parameter.Value);
    }

    [Fact]
    public void From_params_forces_the_literal_parser_even_for_an_NHibernate_looking_list()
    {
        var reader = Fill.Services.GetRequiredService<IParameterListReader>();
        Assert.Throws<FillException>(() => reader.Read("@p0 = 1 [Type: Int32 (0:0:0)]", InputFormat.Params)
            .Select(p => Fill.Get<ILiteralFormatter>().Format(p, new FormatSettings(Fill.D("mssql")))).ToList());
    }

    [Fact]
    public void The_parameter_list_reader_needs_a_fallback_parser()
    {
        var ex = Assert.Throws<InvalidOperationException>(() => new ParameterListReader([]));
        Assert.Contains("Params", ex.Message);
    }
}
