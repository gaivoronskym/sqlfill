using System.Globalization;
using System.Text.RegularExpressions;
using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Reads EF Core command log entries:
/// <code>
/// Executed DbCommand (3ms) [Parameters=[@__name_0='John' (Size = 4000), @__p_1='5'], CommandType='Text', CommandTimeout='30']
/// SELECT ... WHERE [u].[Name] = @__name_0
/// </code>
/// </summary>
public static partial class EfCoreParser
{
    public const string Source = "EF Core";

    private const string ParametersMarker = "[Parameters=[";

    public static bool LooksLike(string text) => text.Contains(ParametersMarker, StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads one record; a record holding several commands gives several queries.</summary>
    public static List<ParsedQuery> ParseRecord(string text)
    {
        var starts = CommandStart().Matches(text).Select(m => m.Index).ToList();
        if (starts.Count == 0) starts.Add(0);

        var queries = new List<ParsedQuery>();
        for (int i = 0; i < starts.Count; i++)
        {
            int end = i + 1 < starts.Count ? starts[i + 1] : text.Length;
            string part = text[starts[i]..end];
            if (LooksLike(part)) queries.Add(ParseCommand(part));
        }

        if (queries.Count == 0) throw new FillException("Could not find '[Parameters=[' in the EF Core log entry.");
        return queries;
    }

    private static ParsedQuery ParseCommand(string text)
    {
        int marker = text.IndexOf(ParametersMarker, StringComparison.OrdinalIgnoreCase);
        int pos = marker + ParametersMarker.Length;
        var parameters = ParseParameters(text, ref pos, stopAtBracket: true);

        // After the list: "], CommandType='Text', CommandTimeout='30']" and then the SQL.
        int timeout = text.IndexOf("CommandTimeout=", pos, StringComparison.OrdinalIgnoreCase);
        int close = text.IndexOf(']', timeout >= 0 ? timeout : pos + 1);
        if (close < 0) throw new FillException("Could not find the end of the EF Core command details ('...CommandTimeout='30']').");

        string sql = LogText.Dedent(text[(close + 1)..].TrimStart('\r', '\n')).Trim();
        if (sql.Length == 0) throw new FillException("The EF Core log entry has no SQL after the command details.");

        return new ParsedQuery(sql, parameters, Source);
    }

    /// <summary>Reads a parameter list on its own, with or without the <c>[Parameters=[ ... ]]</c> wrapper.</summary>
    public static List<SqlParameter> ParseParameterList(string text)
    {
        int marker = text.IndexOf(ParametersMarker, StringComparison.OrdinalIgnoreCase);
        int pos = marker >= 0 ? marker + ParametersMarker.Length : 0;
        return ParseParameters(text, ref pos, stopAtBracket: marker >= 0);
    }

    private static List<SqlParameter> ParseParameters(string text, ref int pos, bool stopAtBracket)
    {
        var parameters = new List<SqlParameter>();
        int n = text.Length;

        while (true)
        {
            pos = SkipSpace(text, pos);
            if (pos >= n) break;
            if (text[pos] == ']')
            {
                pos++;
                break;
            }

            var name = ParameterName().Match(text, pos);
            if (!name.Success || name.Index != pos)
                throw new FillException($"Could not read the EF Core parameter list: expected a parameter name at '{Excerpt(text, pos)}'.");

            pos = SkipSpace(text, pos + name.Length);
            if (pos >= n || text[pos] != '=')
                throw new FillException($"Could not read the EF Core parameter list: expected '=' after {name.Value}.");
            pos = SkipSpace(text, pos + 1);

            string? value;
            bool quoted = false;
            if (pos < n && text[pos] == '\'')
            {
                // EF Core does not escape quotes inside values, so the closing quote is the one
                // followed by ',', '(' or ']' (or the end).
                int close = -1;
                for (int j = pos + 1; j < n; j++)
                {
                    if (text[j] != '\'') continue;
                    int after = SkipSpace(text, j + 1);
                    if (after >= n || text[after] is ',' or '(' or ']')
                    {
                        close = j;
                        break;
                    }
                }

                if (close < 0)
                    throw new FillException($"Could not read the EF Core parameter list: the value of {name.Value} has no closing quote.");

                value = text[(pos + 1)..close];
                quoted = true;
                pos = close + 1;
            }
            else
            {
                int start = pos;
                while (pos < n && text[pos] is not (',' or '(' or ']')) pos++;
                value = text[start..pos].Trim();
                if (value.Equals("NULL", StringComparison.OrdinalIgnoreCase)) value = null;
            }

            var parameter = new SqlParameter
            {
                Name = name.Value,
                Value = value,
                WasQuoted = quoted,
                ValueHidden = quoted && value == "?",
            };

            // Annotations: (Size = 4000) (DbType = Int32) (Precision = 18) (Scale = 2) (Nullable = true)
            while (true)
            {
                pos = SkipSpace(text, pos);
                if (pos >= n || text[pos] != '(') break;
                int end = text.IndexOf(')', pos);
                if (end < 0) break;
                parameter = ApplyAnnotation(parameter, text[(pos + 1)..end]);
                pos = end + 1;
            }

            parameters.Add(parameter);

            pos = SkipSpace(text, pos);
            if (pos < n && text[pos] == ',')
            {
                pos++;
                continue;
            }

            if (pos < n && text[pos] == ']')
            {
                pos++;
                break;
            }

            if (pos >= n && !stopAtBracket) break;
            throw new FillException($"Could not read the EF Core parameter list: expected ',' or ']' at '{Excerpt(text, pos)}'.");
        }

        return parameters;
    }

    private static SqlParameter ApplyAnnotation(SqlParameter p, string annotation)
    {
        int eq = annotation.IndexOf('=');
        if (eq < 0) return p;

        string key = annotation[..eq].Trim();
        string value = annotation[(eq + 1)..].Trim();
        int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number);

        return key.ToLowerInvariant() switch
        {
            "dbtype" => p with { TypeName = value, DbType = NHibernateParser.ParseDbType(value) },
            "size" => p with { Size = number },
            "precision" => p with { Precision = (byte)Math.Clamp(number, 0, 255) },
            "scale" => p with { Scale = (byte)Math.Clamp(number, 0, 255) },
            _ => p,
        };
    }

    private static int SkipSpace(string text, int pos)
    {
        while (pos < text.Length && char.IsWhiteSpace(text[pos])) pos++;
        return pos;
    }

    private static string Excerpt(string text, int pos)
    {
        string rest = text[Math.Min(pos, text.Length)..];
        return rest.Length > 30 ? rest[..30] + "..." : rest;
    }

    [GeneratedRegex(@"(?:Executed|Executing|Failed executing)\s+DbCommand", RegexOptions.IgnoreCase)]
    private static partial Regex CommandStart();

    [GeneratedRegex(@"[@:$]?\w+")]
    private static partial Regex ParameterName();
}
