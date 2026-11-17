using System.Text;
using System.Text.RegularExpressions;

namespace SqlFill.Parsing;

/// <summary>
/// A record starts at a line that looks like the start of a log line (a timestamp, a level such as
/// <c>info:</c> or <c>DEBUG</c>) or at <c>exec sp_executesql</c>. Text without such lines is one record.
/// </summary>
public sealed partial class LogRecordSplitter : ILogRecordSplitter
{
    public IReadOnlyList<string> Split(string text)
    {
        var records = new List<string>();
        var current = new StringBuilder();
        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            if (IsRecordStart(line) && current.ToString().Trim().Length > 0)
            {
                records.Add(current.ToString());
                current.Clear();
            }

            current.Append(line).Append('\n');
        }

        if (current.ToString().Trim().Length > 0) records.Add(current.ToString());
        return records;
    }

    public bool IsRecordStart(string line) => RecordStart().IsMatch(line);

    [GeneratedRegex(
        @"^(?:\d{4}-\d{2}-\d{2}[ T]\d|\d{1,2}[./-]\d{1,2}[./-]\d{2,4}\s+\d|\[\d{1,4}[-:./ ]|(?:info|dbug|warn|fail|crit|trce):\s|(?:TRACE|DEBUG|INFO|WARN|WARNING|ERROR|FATAL)\b|exec(?:ute)?\s+(?:sys\.)?sp_executesql\b)",
        RegexOptions.IgnoreCase)]
    private static partial Regex RecordStart();
}
