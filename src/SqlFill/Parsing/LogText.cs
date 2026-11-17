using System.Text;
using System.Text.RegularExpressions;

namespace SqlFill.Parsing;

/// <summary>Helpers for cleaning up text copied from log files.</summary>
public static partial class LogText
{
    /// <summary>
    /// Splits pasted log text into records. A record starts at a line that looks like the start of a log line
    /// (a timestamp, a level such as <c>info:</c> or <c>DEBUG</c>) or at <c>exec sp_executesql</c>.
    /// Text without such lines is one record.
    /// </summary>
    public static List<string> SplitRecords(string text)
    {
        var records = new List<string>();
        var current = new StringBuilder();
        foreach (var rawLine in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (IsRecordStart(rawLine) && current.ToString().Trim().Length > 0)
            {
                records.Add(current.ToString());
                current.Clear();
            }

            current.Append(rawLine).Append('\n');
        }

        if (current.ToString().Trim().Length > 0) records.Add(current.ToString());
        return records;
    }

    public static bool IsRecordStart(string line) => RecordStart().IsMatch(line);

    /// <summary>
    /// Removes a log line prefix (timestamp, level, logger name) in front of the SQL,
    /// and removes the indentation loggers put in front of multi-line SQL.
    /// </summary>
    public static string StripPrefix(string text)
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

    /// <summary>Removes the indentation all non-empty lines share, ignoring the first line.</summary>
    public static string Dedent(string text)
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

    [GeneratedRegex(
        @"^(?:\d{4}-\d{2}-\d{2}[ T]\d|\d{1,2}[./-]\d{1,2}[./-]\d{2,4}\s+\d|\[\d{1,4}[-:./ ]|(?:info|dbug|warn|fail|crit|trce):\s|(?:TRACE|DEBUG|INFO|WARN|WARNING|ERROR|FATAL)\b|exec(?:ute)?\s+(?:sys\.)?sp_executesql\b)",
        RegexOptions.IgnoreCase)]
    private static partial Regex RecordStart();

    [GeneratedRegex(@"NHibernate\.SQL\s*(?:-|:)?\s*")]
    private static partial Regex NHibernateLogger();

    [GeneratedRegex(
        @"\b(?:SELECT|INSERT|UPDATE|DELETE|WITH|MERGE|EXEC|EXECUTE|CALL|DECLARE|BEGIN|SET|TRUNCATE|CREATE|ALTER|DROP|IF|VALUES)\b",
        RegexOptions.IgnoreCase)]
    private static partial Regex SqlStart();
}
