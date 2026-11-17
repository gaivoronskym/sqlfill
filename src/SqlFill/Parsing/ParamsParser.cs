using System.Text.RegularExpressions;
using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Reads the parameter values given with <c>--params</c>. Accepts an NHibernate list, an EF Core list,
/// or hand-written <c>@p0=1, @p1=N'text'</c> where each value is a SQL literal inserted as written.
/// </summary>
public static partial class ParamsParser
{
    public static List<SqlParameter> Parse(string text, InputFormat from)
    {
        string t = text.Trim().TrimStart(';').Trim();
        if (t.Length == 0) return [];

        var format = from switch
        {
            InputFormat.Auto when NHibernateParser.LooksLike(t) => InputFormat.NHibernate,
            InputFormat.Auto when EfCoreParser.LooksLike(t) => InputFormat.EfCore,
            InputFormat.Auto => InputFormat.Params,
            _ => from,
        };

        return format switch
        {
            InputFormat.NHibernate => NHibernateParser.ParseParameterList(t),
            InputFormat.EfCore => EfCoreParser.ParseParameterList(t),
            _ => ParseLiterals(t),
        };
    }

    /// <summary>Reads <c>name = literal</c> pairs separated by commas, semicolons or new lines.</summary>
    public static List<SqlParameter> ParseLiterals(string text)
    {
        var parameters = new List<SqlParameter>();
        int position = 0;
        foreach (var part in SqlLiteralList.SplitTopLevel(text, c => c is ',' or ';' or '\n' or '\r'))
        {
            string item = part.Trim();
            if (item.Length == 0) continue;
            position++;

            var m = Pair().Match(item);
            if (!m.Success)
                throw new FillException($"Could not read parameter {position}. Write each one as @name=value, e.g. @p0=1 or @p1=N'text'.");

            string value = m.Groups["value"].Value.Trim();
            bool isNull = value.Equals("NULL", StringComparison.OrdinalIgnoreCase);
            parameters.Add(new SqlParameter
            {
                Name = m.Groups["name"].Value,
                Value = isNull ? null : value,
                IsSqlLiteral = !isNull,
            });
        }

        return parameters;
    }

    [GeneratedRegex(@"^(?<name>[@:$]?\w+)\s*=\s*(?<value>.+)$", RegexOptions.Singleline)]
    private static partial Regex Pair();
}
