using System.Text.RegularExpressions;

namespace SqlFill.Parsing;

/// <summary>
/// Removes what a logger puts in front of the SQL: the NHibernate.SQL logger name, or any timestamp and level
/// before the first SQL keyword on the first line. Then removes the indentation.
/// </summary>
public sealed partial class LogPrefix(IIndentation indentation) : ILogPrefix
{
    public string Stripped(string text)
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

        return indentation.Removed(result).Trim();
    }

    [GeneratedRegex(@"NHibernate\.SQL\s*(?:-|:)?\s*")]
    private static partial Regex NHibernateLogger();

    [GeneratedRegex(
        @"\b(?:SELECT|INSERT|UPDATE|DELETE|WITH|MERGE|EXEC|EXECUTE|CALL|DECLARE|BEGIN|SET|TRUNCATE|CREATE|ALTER|DROP|IF|VALUES)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex SqlStart();
}
