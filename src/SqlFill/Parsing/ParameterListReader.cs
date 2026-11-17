using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Reads the values given with <c>--params</c>. The first registered parser that recognises the list reads it;
/// with <c>--from</c>, the parser for that format does. When none applies, the hand-written literal parser
/// (format <see cref="InputFormat.Params"/>) is used.
/// </summary>
public sealed class ParameterListReader : IParameterListReader
{
    private readonly IReadOnlyList<IParameterListParser> _parsers;
    private readonly IParameterListParser _fallback;

    public ParameterListReader(IEnumerable<IParameterListParser> parsers)
    {
        _parsers = parsers.ToList();
        _fallback = _parsers.FirstOrDefault(p => p.Format == InputFormat.Params)
            ?? throw new InvalidOperationException($"No {nameof(IParameterListParser)} for {InputFormat.Params} is registered.");
    }

    public IReadOnlyList<SqlParameter> Read(string text, InputFormat from)
    {
        string list = text.Trim().TrimStart(';').Trim();
        if (list.Length == 0) return [];

        var parser = from == InputFormat.Auto
            ? _parsers.FirstOrDefault(p => p.CanParseParameters(list))
            : _parsers.FirstOrDefault(p => p.Format == from);

        return (parser ?? _fallback).ParseParameters(list);
    }
}
