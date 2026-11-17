using SqlFill.Dialects;

namespace SqlFill.Output;

/// <summary>
/// Uses the first registered <see cref="ISqlLayout"/> that supports the dialect and can read the SQL.
/// When none can, the <see cref="BasicLayout"/> is used.
/// </summary>
public sealed class PreferredLayout(IEnumerable<ISqlLayout> layouts, BasicLayout fallback) : ILayouts
{
    private readonly IReadOnlyList<ISqlLayout> _layouts = layouts.ToList();

    public string Apply(string sql, ISqlDialect dialect, ICollection<string> warnings)
    {
        foreach (var layout in _layouts.Where(f => f.Supports(dialect)))
        {
            if (layout.TryApply(sql, dialect, warnings, out string formatted, out string? error))
                return formatted;

            warnings.Add($"The {layout.DisplayName} could not read the SQL ({error}); used the {fallback.DisplayName} instead.");
        }

        return fallback.Apply(sql, dialect);
    }
}
