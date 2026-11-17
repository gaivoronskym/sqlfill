using System.Globalization;

namespace SqlFill.Tests;

/// <summary>Shortcuts for the tests.</summary>
internal static class Fill
{
    public static FilledQuery One(
        string log,
        Dialect dialect = Dialect.MsSql,
        bool declare = false,
        bool reformat = false,
        bool lenient = false,
        string? culture = null)
    {
        var options = new FillOptions
        {
            Dialect = dialect,
            Declare = declare,
            Reformat = reformat,
            Lenient = lenient,
            Culture = culture is null ? null : CultureInfo.GetCultureInfo(culture),
        };

        return Assert.Single(FillEngine.FillLog(log, options));
    }

    /// <summary>An NHibernate log line with one parameter, filled; returns the SQL.</summary>
    public static string NhValue(string value, string type, Dialect dialect = Dialect.MsSql, string? culture = null) =>
        One($"SELECT @p0;@p0 = {value} [Type: {type} (0:0:0)]", dialect, culture: culture).Sql;
}
