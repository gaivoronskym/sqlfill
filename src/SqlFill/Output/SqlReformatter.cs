using SqlFill.Dialects;

namespace SqlFill.Output;

/// <summary>
/// Uses the first registered <see cref="ISqlFormatter"/> that supports the dialect and can read the SQL.
/// When none can, the <see cref="BasicSqlFormatter"/> is used.
/// </summary>
public sealed class SqlReformatter(IEnumerable<ISqlFormatter> formatters, BasicSqlFormatter fallback) : ISqlReformatter
{
    private readonly IReadOnlyList<ISqlFormatter> _formatters = formatters.ToList();

    public string Format(string sql, ISqlDialect dialect, ICollection<string> warnings)
    {
        foreach (var formatter in _formatters.Where(f => f.Supports(dialect)))
        {
            if (formatter.TryFormat(sql, dialect, warnings, out string formatted, out string? error))
                return formatted;

            warnings.Add($"The {formatter.DisplayName} could not read the SQL ({error}); used the {fallback.DisplayName} instead.");
        }

        return fallback.Format(sql, dialect);
    }
}
