using SqlFill.Dialects;

namespace SqlFill.Output;

/// <summary>Lays SQL out over several lines for some dialects. Register one to support another layout tool.</summary>
public interface ISqlFormatter
{
    /// <summary>A short name for messages, e.g. "SQL Server formatter".</summary>
    string DisplayName { get; }

    bool Supports(ISqlDialect dialect);

    /// <summary>False, with a reason, when the formatter cannot read the SQL.</summary>
    bool TryFormat(string sql, ISqlDialect dialect, ICollection<string> warnings, out string formatted, out string? error);
}

/// <summary>Lays SQL out with the best formatter for the dialect (<c>--reformat</c>).</summary>
public interface ISqlReformatter
{
    string Format(string sql, ISqlDialect dialect, ICollection<string> warnings);
}

/// <summary>Colours SQL for a terminal.</summary>
public interface ISqlHighlighter
{
    /// <summary>The SQL with colour codes added; the text itself is never changed or wrapped.</summary>
    string Highlight(string sql, ISqlDialect dialect);
}

/// <summary>The SQL keywords to highlight.</summary>
public interface ISqlKeywords
{
    bool IsKeyword(string word);
}
