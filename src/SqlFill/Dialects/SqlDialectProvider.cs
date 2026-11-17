using SqlFill.Core;

namespace SqlFill.Dialects;

/// <summary>Finds a registered dialect by name or alias.</summary>
public interface ISqlDialectProvider
{
    /// <summary>The dialect used when none is chosen.</summary>
    ISqlDialect Default { get; }

    IReadOnlyList<ISqlDialect> All { get; }

    /// <summary>The dialect with this name or alias (any case); a <see cref="FillException"/> when there is none.</summary>
    ISqlDialect Get(string name);
}

public sealed class SqlDialectProvider : ISqlDialectProvider
{
    public const string DefaultName = "mssql";

    private readonly Dictionary<string, ISqlDialect> _byName = new(StringComparer.OrdinalIgnoreCase);

    public SqlDialectProvider(IEnumerable<ISqlDialect> dialects)
    {
        All = dialects.ToList();
        foreach (var dialect in All)
        {
            foreach (var name in dialect.Aliases.Prepend(dialect.Name))
            {
                if (!_byName.TryAdd(name, dialect))
                    throw new InvalidOperationException($"The dialect name '{name}' is registered twice.");
            }
        }

        Default = Get(DefaultName);
    }

    public ISqlDialect Default { get; }

    public IReadOnlyList<ISqlDialect> All { get; }

    public ISqlDialect Get(string name) =>
        _byName.TryGetValue(name.Trim(), out var dialect)
            ? dialect
            : throw new FillException($"Unknown dialect '{name}'. Use one of: {string.Join(", ", All.Select(d => d.Name))}.");
}
