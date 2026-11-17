using System.Text.RegularExpressions;

namespace SqlFill.Parsing;

public sealed partial class SqlTextCleaner : ISqlTextCleaner
{
    public string StripPrefix(string text)
    {
        string result = text.Trim();

        var logger = NHibernateLogger().Match(result);
        if (logger.Success) result = result[(logger.Index + logger.Length)..];

        var keyword = SqlStart().Match(result);
        if (keyword.Success && keyword.Index > 0)
        {
            string prefix = result[..keyword.Index];
            if (!prefix.Contains('\n') && !prefix.Contains('\'') && !prefix.TrimEnd().EndsWith('('))
            {
                result = result[keyword.Index..];
            }
        }

        return Dedent(result).Trim();
    }

    public string Dedent(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 2) return text;

        int indent = lines
            .Skip(1)
            .Where(l => l.Trim().Length > 0)
            .Select(l => l.Length - l.TrimStart().Length)
            .DefaultIfEmpty(0)
            .Min();

        if (indent == 0) return string.Join('\n', lines);

        return string.Join('\n', lines.Select((l, i) => i == 0 || l.Length < indent ? l.TrimStart() : l[indent..]));
    }

    [GeneratedRegex(@"NHibernate\.SQL\s*(?:-|:)?\s*")]
    private static partial Regex NHibernateLogger();

    [GeneratedRegex(
        @"\b(?:SELECT|INSERT|UPDATE|DELETE|WITH|MERGE|EXEC|EXECUTE|CALL|DECLARE|BEGIN|SET|TRUNCATE|CREATE|ALTER|DROP|IF|VALUES)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex SqlStart();
}
