using System.Data;
using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Reads one kind of log (one ORM or tool). Add a class that implements this and register it
/// to support a new log; nothing else has to change.
/// </summary>
public interface ILogParser
{
    InputFormat Format { get; }

    /// <summary>True when the text holds a query in this parser's log format.</summary>
    bool CanParse(string record);

    /// <summary>Reads the queries in one log record (a batched record can hold several).</summary>
    IReadOnlyList<ParsedQuery> ParseQueries(string record);
}

/// <summary>Reads a parameter list given on its own (<c>--params</c>).</summary>
public interface IParameterListParser
{
    InputFormat Format { get; }

    /// <summary>True when the text is a parameter list in this parser's format.</summary>
    bool CanParseParameters(string text);

    IReadOnlyList<SqlParameter> ParseParameters(string text);
}

/// <summary>Finds the queries in pasted log text, using whichever registered <see cref="ILogParser"/> fits.</summary>
public interface ILogReader
{
    /// <summary>The parser for this text, or null when no registered parser recognises it.</summary>
    ILogParser? Detect(string text);

    IReadOnlyList<ParsedQuery> ReadAll(string text, InputFormat from);
}

/// <summary>Reads the values given with <c>--params</c>, using whichever registered <see cref="IParameterListParser"/> fits.</summary>
public interface IParameterListReader
{
    IReadOnlyList<SqlParameter> Read(string text, InputFormat from);
}

/// <summary>Splits pasted or followed log text into records.</summary>
public interface ILogRecordSplitter
{
    IReadOnlyList<string> Split(string text);

    /// <summary>True when a line starts a new log record (a timestamp, a level, <c>exec sp_executesql</c>).</summary>
    bool IsRecordStart(string line);
}

/// <summary>Cleans up SQL copied out of a log.</summary>
public interface ISqlTextCleaner
{
    /// <summary>Removes a log line prefix (timestamp, level, logger name) in front of the SQL, and the indentation.</summary>
    string StripPrefix(string text);

    /// <summary>Removes the indentation all non-empty lines share, ignoring the first line.</summary>
    string Dedent(string text);
}

/// <summary>Splits SQL argument lists and reads SQL string literals.</summary>
public interface ISqlListSplitter
{
    /// <summary>Splits on a separator, ignoring separators inside quotes and parentheses.</summary>
    IReadOnlyList<string> SplitTopLevel(string text, Func<char, bool> isSeparator);

    /// <summary>The text of an <c>N'...'</c> or <c>'...'</c> literal with <c>''</c> turned back into <c>'</c>; null when it is not one.</summary>
    string? Unquote(string literal);
}

/// <summary>Maps type names from logs (<c>Int32</c>, <c>System.String</c>) to <see cref="DbType"/>.</summary>
public interface IDbTypeResolver
{
    DbType? Resolve(string typeName);
}
