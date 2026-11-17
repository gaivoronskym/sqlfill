namespace SqlFill.Core;

/// <summary>Reads the names used with <c>--from</c>.</summary>
public interface IInputFormatParser
{
    IReadOnlyList<string> Names { get; }

    InputFormat Parse(string text);

    string NameOf(InputFormat format);
}

public sealed class InputFormatParser : IInputFormatParser
{
    private static readonly Dictionary<string, InputFormat> ByName = new(StringComparer.OrdinalIgnoreCase)
    {
        ["auto"] = InputFormat.Auto,
        ["nhibernate"] = InputFormat.NHibernate,
        ["nh"] = InputFormat.NHibernate,
        ["efcore"] = InputFormat.EfCore,
        ["ef"] = InputFormat.EfCore,
        ["ef-core"] = InputFormat.EfCore,
        ["sp_executesql"] = InputFormat.SpExecuteSql,
        ["sp-executesql"] = InputFormat.SpExecuteSql,
        ["sp"] = InputFormat.SpExecuteSql,
        ["profiler"] = InputFormat.SpExecuteSql,
        ["params"] = InputFormat.Params,
    };

    public IReadOnlyList<string> Names { get; } = ["auto", "nhibernate", "efcore", "sp_executesql", "params"];

    public InputFormat Parse(string text) =>
        ByName.TryGetValue(text.Trim(), out var format)
            ? format
            : throw new FillException($"Unknown input format '{text}'. Use one of: {string.Join(", ", Names)}.");

    public string NameOf(InputFormat format) => Names.First(name => ByName[name] == format);
}
