using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// The registered parameter notations, for the values given with <c>--params</c>. The first notation that
/// matches the list reads it; with <c>--from</c>, the notation for that format does. When none applies,
/// the hand-written SQL literal notation (format <see cref="InputFormat.Params"/>) is used.
/// </summary>
public sealed class KnownParameterNotations : IParameterNotations
{
    private readonly IReadOnlyList<IParameterNotation> _notations;
    private readonly IParameterNotation _fallback;

    public KnownParameterNotations(IEnumerable<IParameterNotation> notations)
    {
        _notations = notations.ToList();
        _fallback = _notations.FirstOrDefault(n => n.Format == InputFormat.Params)
            ?? throw new InvalidOperationException($"No {nameof(IParameterNotation)} for {InputFormat.Params} is registered.");
    }

    public IReadOnlyList<SqlParameter> Parameters(string text, InputFormat from)
    {
        string list = text.Trim().TrimStart(';').Trim();
        if (list.Length == 0) return [];

        var notation = from == InputFormat.Auto
            ? _notations.FirstOrDefault(n => n.Matches(list))
            : _notations.FirstOrDefault(n => n.Format == from);

        return (notation ?? _fallback).Parameters(list);
    }
}
