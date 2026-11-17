using SqlFill.Output;
using SqlFill.Parsing;
using SqlFill.Dialects;

namespace SqlFill.Core;

/// <summary>Reads the input, fills in the values and collects warnings.</summary>
public interface IFilledQueries
{
    /// <summary>Fills every query found in pasted log text.</summary>
    IReadOnlyList<FilledQuery> FromLog(string text, FillOptions options);

    /// <summary>Fills SQL given on its own with a separate parameter list.</summary>
    FilledQuery FromTemplate(string sql, string parameters, FillOptions options);

    FilledQuery Of(ParsedQuery query, FillOptions options);
}

public sealed class FilledQueries(
    ILogFormats logFormats,
    IParameterNotations parameterNotations,
    ISqlLiterals literals,
    IPlaceholders placeholders,
    ILayouts layouts) : IFilledQueries
{
    public IReadOnlyList<FilledQuery> FromLog(string text, FillOptions options) =>
        logFormats.Queries(text, options.From).Select(q => Of(q, options)).ToList();

    public FilledQuery FromTemplate(string sql, string parameters, FillOptions options)
    {
        var list = parameterNotations.Parameters(parameters, options.From);
        return Of(new ParsedQuery(sql.Trim(), list, "SQL + params"), options);
    }

    public FilledQuery Of(ParsedQuery query, FillOptions options)
    {
        if (options.Declare && !options.Dialect.SupportsDeclare)
        {
            throw new FillException($"--declare is not available for {options.Dialect.Name}: it has no variables in plain SQL.");
        }

        var settings = new FormatSettings(options.Dialect, options.Culture, options.Lenient);
        var warnings = new List<string>();

        var formatted = query.Parameters
            .Select(p => (Parameter: p, Value: literals.Of(p, settings)))
            .ToList();

        foreach (var (_, value) in formatted)
        {
            if (value.Warning is not null) warnings.Add(value.Warning);
        }

        var replaced = placeholders.Filled(
            query.Sql,
            formatted.Select(f => (f.Parameter.Name, f.Value.Literal)).ToList(),
            options.Dialect);

        string sql = options.Declare ? WithDeclarations(query, formatted, options.Dialect) : replaced.Sql;
        if (options.Reformat) sql = layouts.Apply(sql, options.Dialect, warnings);

        foreach (var name in replaced.Unmatched)
            warnings.Add($"{name} appears in the SQL but has no value; it was left as is.");
        if (replaced.PositionalMismatch is not null)
            warnings.Add(replaced.PositionalMismatch);

        var filledParameters = formatted
            .Select(f => new FilledParameter(
                f.Parameter,
                f.Value.Literal,
                f.Value.TypeDescription,
                replaced.UsedKeys.Contains(placeholders.Key(f.Parameter.Name))))
            .ToList();

        foreach (var unused in filledParameters.Where(p => !p.Used))
            warnings.Add($"{unused.Parameter.Name} is not used in the SQL.");

        return new FilledQuery(sql, query.Source, filledParameters, warnings);
    }

    /// <summary>
    /// Keeps the query as it is and puts a declaration for each parameter above it, written by the dialect,
    /// so values can be changed in one place while debugging.
    /// </summary>
    private static string WithDeclarations(
        ParsedQuery query,
        List<(SqlParameter Parameter, FormattedValue Value)> formatted,
        ISqlDialect dialect)
    {
        var lines = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (parameter, value) in formatted)
        {
            string name = parameter.Name.Trim();
            if (name.Length == 0 || name[0] is ':' or '$' or '?')
                throw new FillException($"--declare needs parameters named like @p0, but this query uses {(name.Length == 0 ? "positional" : name)} parameters.");

            if (name[0] != '@') name = "@" + name;
            if (!seen.Add(name)) continue;

            lines.Add(dialect.Declare(name, parameter, value));
        }

        return lines.Count == 0 ? query.Sql : string.Join('\n', lines) + "\n\n" + query.Sql;
    }
}
