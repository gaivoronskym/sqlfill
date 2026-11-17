using SqlFill.Output;
using SqlFill.Parsing;
using SqlFill.Dialects;

namespace SqlFill.Core;

/// <summary>Reads the input, fills in the values and collects warnings.</summary>
public interface ISqlFiller
{
    /// <summary>Fills every query found in pasted log text.</summary>
    IReadOnlyList<FilledQuery> FillLog(string text, FillOptions options);

    /// <summary>Fills SQL given on its own with a separate parameter list.</summary>
    FilledQuery FillTemplate(string sql, string parameters, FillOptions options);

    FilledQuery Fill(ParsedQuery query, FillOptions options);
}

public sealed class SqlFiller(
    ILogReader logReader,
    IParameterListReader parameterReader,
    ILiteralFormatter literalFormatter,
    IParameterReplacer replacer,
    ISqlReformatter reformatter) : ISqlFiller
{
    public IReadOnlyList<FilledQuery> FillLog(string text, FillOptions options) =>
        logReader.ReadAll(text, options.From).Select(q => Fill(q, options)).ToList();

    public FilledQuery FillTemplate(string sql, string parameters, FillOptions options)
    {
        var list = parameterReader.Read(parameters, options.From);
        return Fill(new ParsedQuery(sql.Trim(), list, "SQL + params"), options);
    }

    public FilledQuery Fill(ParsedQuery query, FillOptions options)
    {
        if (options.Declare && !options.Dialect.SupportsDeclare)
        {
            throw new FillException($"--declare is not available for {options.Dialect.Name}: it has no variables in plain SQL.");
        }

        var settings = new FormatSettings(options.Dialect, options.Culture, options.Lenient);
        var warnings = new List<string>();

        var formatted = query.Parameters
            .Select(p => (Parameter: p, Value: literalFormatter.Format(p, settings)))
            .ToList();

        foreach (var (_, value) in formatted)
        {
            if (value.Warning is not null) warnings.Add(value.Warning);
        }

        var replaced = replacer.Replace(
            query.Sql,
            formatted.Select(f => (f.Parameter.Name, f.Value.Literal)).ToList(),
            options.Dialect);

        string sql = options.Declare ? WithDeclarations(query, formatted, options.Dialect) : replaced.Sql;
        if (options.Reformat) sql = reformatter.Format(sql, options.Dialect, warnings);

        foreach (var name in replaced.Unmatched)
            warnings.Add($"{name} appears in the SQL but has no value; it was left as is.");
        if (replaced.PositionalMismatch is not null)
            warnings.Add(replaced.PositionalMismatch);

        var filledParameters = formatted
            .Select(f => new FilledParameter(
                f.Parameter,
                f.Value.Literal,
                f.Value.TypeDescription,
                replaced.UsedKeys.Contains(replacer.Key(f.Parameter.Name))))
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
