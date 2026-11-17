using System.Text;
using SqlFill.Dialects;

namespace SqlFill.Core;

public sealed record ReplaceResult(
    string Sql,
    IReadOnlySet<string> UsedKeys,
    IReadOnlyList<string> Unmatched,
    string? PositionalMismatch);

/// <summary>Puts literals in place of parameter placeholders, skipping strings, quoted names and comments.</summary>
public interface IParameterReplacer
{
    /// <summary>The lookup key for a parameter name: no prefix, lower case. <c>$1</c> stays as is.</summary>
    string Key(string name);

    ReplaceResult Replace(string sql, IReadOnlyList<(string Name, string Literal)> values, ISqlDialect dialect);
}

public sealed class ParameterReplacer(ISqlLexer lexer) : IParameterReplacer
{
    /// <summary>The lookup key for a parameter name: no prefix, lower case. <c>$1</c> stays as is.</summary>
    public string Key(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.StartsWith('$')) return trimmed;
        return trimmed.TrimStart('@', ':').ToLowerInvariant();
    }

    public ReplaceResult Replace(string sql, IReadOnlyList<(string Name, string Literal)> values, ISqlDialect dialect)
    {
        var tokens = lexer.Lex(sql, dialect);

        var named = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (name, literal) in values)
        {
            var key = Key(name);
            if (key.Length > 0 && key != "?") named.TryAdd(key, literal);
        }

        var placeholders = tokens.Where(t => t.Kind == TokenKind.Parameter).ToList();
        bool anyNamedHit = placeholders.Any(t => t.Text != "?" && named.ContainsKey(Key(t.Text)));
        int questionMarks = placeholders.Count(t => t.Text == "?");
        bool positional = !anyNamedHit && questionMarks > 0 && questionMarks == values.Count;

        string? mismatch = null;
        if (!anyNamedHit && questionMarks > 0 && values.Count > 0 && questionMarks != values.Count)
        {
            mismatch = $"The SQL has {questionMarks} '?' placeholder(s) but {values.Count} value(s) were given, so the '?' placeholders were left as they are.";
        }

        var declared = DeclaredVariables(tokens);
        var prefixes = values
            .Select(v => v.Name.Trim())
            .Where(n => n.Length > 0 && n[0] is '@' or ':' or '$')
            .Select(n => n[0])
            .ToHashSet();
        bool anyUnprefixed = values.Any(v => v.Name.Trim() is { Length: > 0 } n && n[0] is not ('@' or ':' or '$' or '?'));

        var sb = new StringBuilder(sql.Length + 64);
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unmatched = new List<string>();
        int position = 0;

        foreach (var token in tokens)
        {
            if (token.Kind != TokenKind.Parameter)
            {
                sb.Append(token.Text);
                continue;
            }

            if (token.Text == "?")
            {
                if (positional)
                {
                    var (name, literal) = values[position++];
                    sb.Append(literal);
                    used.Add(Key(name).Length > 0 ? Key(name) : "#" + position);
                }
                else
                {
                    sb.Append(token.Text);
                }

                continue;
            }

            var key = Key(token.Text);
            if (named.TryGetValue(key, out var value))
            {
                sb.Append(value);
                used.Add(key);
                continue;
            }

            sb.Append(token.Text);
            bool looksLikeOurs = prefixes.Contains(token.Text[0]) || (anyUnprefixed && token.Text[0] == '@');
            if (looksLikeOurs && !declared.Contains(key) && !unmatched.Contains(token.Text, StringComparer.OrdinalIgnoreCase))
            {
                unmatched.Add(token.Text);
            }
        }

        if (positional)
        {
            foreach (var (name, _) in values) used.Add(Key(name));
        }

        return new ReplaceResult(sb.ToString(), used, unmatched, mismatch);
    }

    /// <summary>Variables the SQL declares itself (<c>DECLARE @x ...</c>); these are not missing parameters.</summary>
    private HashSet<string> DeclaredVariables(IEnumerable<Token> tokens)
    {
        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var significant = tokens.Where(t => t.Kind is not (TokenKind.Whitespace or TokenKind.Comment)).ToList();
        for (int i = 0; i + 1 < significant.Count; i++)
        {
            if (significant[i].Kind == TokenKind.Word
                && significant[i].Text.Equals("DECLARE", StringComparison.OrdinalIgnoreCase)
                && significant[i + 1].Kind == TokenKind.Parameter)
            {
                declared.Add(Key(significant[i + 1].Text));
            }
        }

        return declared;
    }
}
