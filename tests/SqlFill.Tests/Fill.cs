using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using SqlFill.Dialects;

namespace SqlFill.Tests;

/// <summary>Shortcuts for the tests. Services come from the same registration the tool uses.</summary>
internal static class Fill
{
    public static readonly ServiceProvider Services = new ServiceCollection().AddSqlFill().AddSqlFillCli().BuildServiceProvider();

    public static T Get<T>() where T : notnull => Services.GetRequiredService<T>();

    public static IFilledQueries Queries => Services.GetRequiredService<IFilledQueries>();

    public static IDialectCatalog Dialects => Services.GetRequiredService<IDialectCatalog>();

    /// <summary>The registered dialect with this name, e.g. "mssql".</summary>
    public static ISqlDialect D(string name) => Dialects.Named(name);

    public static FillOptions Options(string dialect = "mssql") => new() { Dialect = D(dialect) };

    public static FilledQuery One(
        string log,
        string dialect = "mssql",
        bool declare = false,
        bool reformat = false,
        bool lenient = false,
        string? culture = null)
    {
        var options = new FillOptions
        {
            Dialect = D(dialect),
            Declare = declare,
            Reformat = reformat,
            Lenient = lenient,
            Culture = culture is null ? null : CultureInfo.GetCultureInfo(culture),
        };

        return Assert.Single(Queries.FromLog(log, options));
    }

    /// <summary>An NHibernate log line with one parameter, filled; returns the SQL.</summary>
    public static string NhValue(string value, string type, string dialect = "mssql", string? culture = null) =>
        One($"SELECT @p0;@p0 = {value} [Type: {type} (0:0:0)]", dialect, culture: culture).Sql;
}
