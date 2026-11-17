using System.Text;

namespace SqlFill.Parsing;

/// <summary>Splits SQL text on a separator, ignoring separators inside quotes and parentheses.</summary>
public static class SqlLiteralList
{
    public static List<string> SplitTopLevel(string text, Func<char, bool> isSeparator)
    {
        var parts = new List<string>();
        var current = new StringBuilder();
        bool inQuote = false;
        int depth = 0;

        foreach (char c in text)
        {
            if (c == '\'')
            {
                // A doubled quote toggles twice, which keeps the state right.
                inQuote = !inQuote;
            }
            else if (!inQuote && c == '(')
            {
                depth++;
            }
            else if (!inQuote && c == ')')
            {
                depth = Math.Max(0, depth - 1);
            }
            else if (!inQuote && depth == 0 && isSeparator(c))
            {
                parts.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(c);
        }

        parts.Add(current.ToString());
        return parts;
    }

    /// <summary>Reads a SQL string literal (<c>N'...'</c> or <c>'...'</c>) and returns its text with <c>''</c> turned back into <c>'</c>.</summary>
    public static string? Unquote(string literal)
    {
        string t = literal.Trim();
        if (t.Length > 0 && (t[0] == 'N' || t[0] == 'n')) t = t[1..];
        if (t.Length < 2 || t[0] != '\'' || t[^1] != '\'') return null;
        return t[1..^1].Replace("''", "'");
    }
}
