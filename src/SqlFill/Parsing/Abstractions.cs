using System.Data;
using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Reads one kind of log (one ORM or tool). Add a class that implements this and register it
/// to support a new log; nothing else has to change.
/// </summary>
public interface ILogFormat
{
    InputFormat Format { get; }

    /// <summary>True when the text holds a query in this log format.</summary>
    bool Matches(string record);

    /// <summary>Reads the queries in one log record (a batched record can hold several).</summary>
    IReadOnlyList<ParsedQuery> Queries(string record);
}

/// <summary>Reads a parameter list given on its own (<c>--params</c>).</summary>
public interface IParameterNotation
{
    InputFormat Format { get; }

    /// <summary>True when the text is a parameter list in this notation.</summary>
    bool Matches(string text);

    IReadOnlyList<SqlParameter> Parameters(string text);
}

/// <summary>Finds the queries in pasted log text, using whichever registered <see cref="ILogFormat"/> fits.</summary>
public interface ILogFormats
{
    /// <summary>The format of this text, or null when no registered format matches it.</summary>
    ILogFormat? Matching(string text);

    IReadOnlyList<ParsedQuery> Queries(string text, InputFormat from);
}

/// <summary>Reads the values given with <c>--params</c>, using whichever registered <see cref="IParameterNotation"/> fits.</summary>
public interface IParameterNotations
{
    IReadOnlyList<SqlParameter> Parameters(string text, InputFormat from);
}

/// <summary>Splits pasted or followed log text into records.</summary>
public interface ILogRecords
{
    IReadOnlyList<string> Of(string text);

    /// <summary>True when a line starts a new log record (a timestamp, a level, <c>exec sp_executesql</c>).</summary>
    bool StartsRecord(string line);
}

/// <summary>The log line prefix (timestamp, level, logger name) in front of logged SQL.</summary>
public interface ILogPrefix
{
    /// <summary>The SQL without the prefix and without the logger's indentation.</summary>
    string Stripped(string text);
}

/// <summary>The indentation loggers put in front of multi-line SQL.</summary>
public interface IIndentation
{
    /// <summary>The text without the indentation all non-empty lines share (the first line is not counted).</summary>
    string Removed(string text);
}

/// <summary>Splits SQL argument lists and reads SQL string literals.</summary>
public interface ISqlArguments
{
    /// <summary>Splits on a separator, ignoring separators inside quotes and parentheses.</summary>
    IReadOnlyList<string> TopLevel(string text, Func<char, bool> isSeparator);

    /// <summary>The text of an <c>N'...'</c> or <c>'...'</c> literal with <c>''</c> turned back into <c>'</c>; null when it is not one.</summary>
    string? Unquoted(string literal);
}

/// <summary>Maps type names from logs (<c>Int32</c>, <c>System.String</c>) to <see cref="DbType"/>.</summary>
public interface IDbTypeNames
{
    DbType? Of(string typeName);
}
