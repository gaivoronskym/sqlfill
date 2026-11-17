using System.Text.RegularExpressions;
using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Reads hand-written values for <c>--params</c>: <c>@p0=1, @p1=N'text', @p2=NULL</c>, separated by commas,
/// semicolons or new lines. Each value is a SQL literal and is inserted as written (after the single-literal check).
/// This is the fallback: it is used with <c>--from params</c>, or when no other parser recognises the list.
/// </summary>
public sealed partial class LiteralParamsParser(ISqlListSplitter splitter) : IParameterListParser
{
    public InputFormat Format => InputFormat.Params;

    /// <summary>Never claims a list by itself, so a more specific parser always gets the first chance.</summary>
    public bool CanParseParameters(string text) => false;

    public IReadOnlyList<SqlParameter> ParseParameters(string text)
    {
        var parameters = new List<SqlParameter>();
        int position = 0;
        foreach (var part in splitter.SplitTopLevel(text, c => c is ',' or ';' or '\n' or '\r'))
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
