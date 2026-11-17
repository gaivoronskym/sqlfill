namespace SqlFill.Parsing;

/// <summary>The indentation shared by all non-empty lines after the first, as console loggers write multi-line SQL.</summary>
public sealed class Indentation : IIndentation
{
    public string Removed(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 2) return text;

        int indent = lines
            .Skip(1)
            .Where(l => l.Trim().Length > 0)
            .Select(l => l.Length - l.TrimStart().Length)
            .DefaultIfEmpty(0)
            .Min();

        if (indent == 0) return string.Join('\n', lines);

        return string.Join('\n', lines.Select((l, i) => i == 0 || l.Length < indent ? l.TrimStart() : l[indent..]));
    }
}
