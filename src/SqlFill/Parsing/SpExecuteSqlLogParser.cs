using System.Text.RegularExpressions;
using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Reads SQL Server Profiler / Extended Events output:
/// <c>exec sp_executesql N'SELECT ... WHERE Id = @p0',N'@p0 int',@p0=42</c>.
/// The values are already SQL literals, so they are inserted as written.
/// </summary>
public sealed partial class SpExecuteSqlLogParser(ISqlListSplitter splitter) : ILogParser
{
    private const string Source = "sp_executesql";

    public InputFormat Format => InputFormat.SpExecuteSql;

    public bool CanParse(string record) => Start().IsMatch(record);

    public IReadOnlyList<ParsedQuery> ParseQueries(string text)
    {
        var matches = Start().Matches(text);
        var queries = new List<ParsedQuery>();
        for (int i = 0; i < matches.Count; i++)
        {
            int from = matches[i].Index + matches[i].Length;
            int to = i + 1 < matches.Count ? matches[i + 1].Index : text.Length;
            queries.Add(ParseCall(text[from..to]));
        }

        if (queries.Count == 0) throw new FillException("Could not find 'exec sp_executesql' in the input.");
        return queries;
    }

    private ParsedQuery ParseCall(string arguments)
    {
        string body = TrailingNoise().Replace(arguments.Trim(), "");
        var args = splitter.SplitTopLevel(body, c => c == ',')
            .Select(a => a.Trim())
            .Where(a => a.Length > 0)
            .ToList();

        if (args.Count == 0 || splitter.Unquote(args[0]) is not { } sql)
            throw new FillException("The first argument of sp_executesql should be the SQL as a string, like N'SELECT ...'.");

        int next = 1;
        var declared = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (args.Count > 1 && !args[1].StartsWith('@'))
        {
            string declarations = splitter.Unquote(args[1])
                ?? throw new FillException("The second argument of sp_executesql should list the parameters, like N'@p0 int'.");

            foreach (var declaration in splitter.SplitTopLevel(declarations, c => c == ','))
            {
                var m = Declaration().Match(declaration);
                if (m.Success) declared[m.Groups["name"].Value] = m.Groups["type"].Value.Trim();
            }

            next = 2;
        }

        var parameters = new List<SqlParameter>();
        int position = next;
        foreach (var arg in args.Skip(next))
        {
            position++;
            int eq = arg.IndexOf('=');
            if (eq < 0 || !arg.StartsWith('@'))
                throw new FillException($"Could not read argument {position} of sp_executesql. Expected @name=value.");

            string name = arg[..eq].Trim();
            string value = arg[(eq + 1)..].Trim();
            bool isNull = value.Equals("NULL", StringComparison.OrdinalIgnoreCase);
            declared.TryGetValue(name, out var sqlType);

            parameters.Add(new SqlParameter
            {
                Name = name,
                Value = isNull ? null : value,
                IsSqlLiteral = !isNull,
                DeclaredSqlType = sqlType,
                TypeName = sqlType,
            });
        }

        return new ParsedQuery(sql.Trim(), parameters, Source);
    }

    [GeneratedRegex(@"\bexec(?:ute)?\s+(?:sys\.)?sp_executesql\b", RegexOptions.IgnoreCase)]
    private static partial Regex Start();

    [GeneratedRegex(@"[\s;]*(?:\bgo\b[\s;]*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex TrailingNoise();

    [GeneratedRegex(@"^\s*(?<name>@\w+)\s+(?<type>.+?)(?:\s+(?:OUTPUT|OUT|READONLY))?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex Declaration();
}
