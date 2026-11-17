using System.Text;
using SqlFill.Core;
using SqlFill.Dialects;

namespace SqlFill.Output;

/// <summary>
/// A simple layout that works for every dialect and only changes whitespace: each clause on its own line,
/// ON/AND/OR indented, subqueries indented further. It is also the fallback when another formatter cannot read the SQL.
/// </summary>
public sealed class BasicSqlFormatter(ISqlLexer lexer) : ISqlFormatter
{
    public string DisplayName => "basic layout";

    public bool Supports(ISqlDialect dialect) => true;

    public bool TryFormat(string sql, ISqlDialect dialect, ICollection<string> warnings, out string formatted, out string? error)
    {
        formatted = Format(sql, dialect);
        error = null;
        return true;
    }

    private static readonly HashSet<string> Clauses = new(StringComparer.OrdinalIgnoreCase)
    {
        "SELECT", "FROM", "WHERE", "GROUP", "ORDER", "HAVING", "LIMIT", "OFFSET", "FETCH", "UNION", "EXCEPT",
        "INTERSECT", "VALUES", "SET", "RETURNING", "INSERT", "UPDATE", "DELETE", "MERGE", "JOIN", "INNER", "LEFT",
        "RIGHT", "FULL", "CROSS", "OUTER", "ON", "AND", "OR",
    };

    private static readonly HashSet<string> SpaceBeforeParen = new(StringComparer.OrdinalIgnoreCase)
    {
        "IN", "AS", "VALUES", "ON", "AND", "OR", "NOT", "EXISTS", "FROM", "JOIN", "WHERE", "SELECT", "INTO", "USING", "OVER", "APPLY",
    };

    public string Format(string sql, ISqlDialect dialect)
    {
        var tokens = lexer.Lex(sql, dialect).Where(t => t.Kind != TokenKind.Whitespace).ToList();
        var sb = new StringBuilder(sql.Length + 64);

        // Each open bracket remembers whether it holds a subquery. A subquery is indented one level deeper
        // than the line its bracket opens on, and its closing bracket goes back to that line's indentation.
        var brackets = new Stack<bool>();
        var subqueryIndents = new Stack<int>();
        bool betweenOpen = false;
        bool forceNewLine = false;
        string? previousWord = null;
        Token? previous = null;

        for (int i = 0; i < tokens.Count; i++)
        {
            var token = tokens[i];
            string? word = token.Kind == TokenKind.Word ? token.Text.ToUpperInvariant() : null;
            string? next = i + 1 < tokens.Count ? tokens[i + 1].Text.ToUpperInvariant() : null;
            bool inPlainBracket = brackets.Count > 0 && !brackets.Peek();

            bool newLine = forceNewLine;
            int extraIndent = 0;
            forceNewLine = false;

            if (word is not null && Clauses.Contains(word) && !inPlainBracket)
            {
                newLine = true;

                if (word == "JOIN" && previousWord is "INNER" or "LEFT" or "RIGHT" or "FULL" or "CROSS" or "OUTER") newLine = false;
                if (word == "OUTER" && previousWord is "LEFT" or "RIGHT" or "FULL") newLine = false;
                if (word == "OUTER" && next != "APPLY" && previousWord is not ("LEFT" or "RIGHT" or "FULL")) newLine = false;
                if (word is "LEFT" or "RIGHT" && next == "(") newLine = false;
                if (word == "FROM" && previousWord == "DELETE") newLine = false;

                if (word is "ON")
                {
                    extraIndent = 4;
                }
                else if (word is "AND" or "OR")
                {
                    if (word == "AND" && betweenOpen)
                    {
                        newLine = false;
                        betweenOpen = false;
                    }
                    else
                    {
                        extraIndent = 4;
                    }
                }
            }

            if (word == "BETWEEN") betweenOpen = true;

            int indent = subqueryIndents.Count > 0 ? subqueryIndents.Peek() : 0;
            if (token.Text == ")" && brackets.Count > 0 && brackets.Pop())
            {
                indent = subqueryIndents.Pop() - 4;
                extraIndent = 0;
                newLine = true;
            }

            if (sb.Length == 0)
            {
                newLine = false;
            }

            if (newLine)
            {
                TrimTrailingSpaces(sb);
                sb.Append('\n').Append(' ', indent + extraIndent);
            }
            else if (previous is { } prev && NeedsSpace(prev, token))
            {
                sb.Append(' ');
            }

            sb.Append(token.Text);

            if (token.Text == "(")
            {
                bool subquery = next is "SELECT" or "WITH";
                brackets.Push(subquery);
                if (subquery)
                {
                    subqueryIndents.Push(CurrentLineIndent(sb) + 4);
                    forceNewLine = true;
                }
            }

            if (token.Kind == TokenKind.Comment && token.Text.StartsWith("--", StringComparison.Ordinal)) forceNewLine = true;
            if (token.Text == ";") forceNewLine = true;
            if (word is not null) previousWord = word;
            previous = token;
        }

        return sb.ToString().Trim();
    }

    private static bool NeedsSpace(Token previous, Token current)
    {
        string p = previous.Text;
        string c = current.Text;

        if (p is "(" or "." or "::" or "@") return false;
        if (c is ")" or "," or ";" or "." or "::") return false;
        if (c == "(" && previous.Kind == TokenKind.Word && !SpaceBeforeParen.Contains(p)) return false;
        if (c == "(" && previous.Kind == TokenKind.QuotedIdentifier) return false;
        return true;
    }

    private static int CurrentLineIndent(StringBuilder sb)
    {
        int lineStart = sb.Length;
        while (lineStart > 0 && sb[lineStart - 1] != '\n') lineStart--;

        int indent = 0;
        while (lineStart + indent < sb.Length && sb[lineStart + indent] == ' ') indent++;
        return indent;
    }

    private static void TrimTrailingSpaces(StringBuilder sb)
    {
        while (sb.Length > 0 && sb[^1] == ' ') sb.Length--;
    }
}
