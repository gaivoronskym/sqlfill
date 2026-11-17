using System.Text;
using Microsoft.SqlServer.TransactSql.ScriptDom;
using SqlFill.Core;

namespace SqlFill.Output;

/// <summary>Lays SQL out over several indented lines.</summary>
public static class SqlReformatter
{
    /// <summary>
    /// SQL Server uses Microsoft's own T-SQL formatter (ScriptDom). Other dialects, or SQL that ScriptDom
    /// cannot read, use a simpler built-in layout that only changes whitespace.
    /// </summary>
    public static string Format(string sql, Dialect dialect, List<string> warnings)
    {
        if (dialect == Dialect.MsSql)
        {
            if (TryScriptDom(sql, out string formatted, out string? error))
            {
                if (SqlLexer.Lex(sql, dialect).Any(t => t.Kind == TokenKind.Comment))
                    warnings.Add("The SQL Server formatter removed the comments from the SQL.");
                return formatted;
            }

            warnings.Add($"The SQL Server formatter could not read the SQL ({error}); used the basic layout instead.");
        }

        return BasicLayout(sql, dialect);
    }

    private static bool TryScriptDom(string sql, out string formatted, out string? error)
    {
        formatted = sql;
        error = null;

        var parser = new TSql160Parser(initialQuotedIdentifiers: true);
        var fragment = parser.Parse(new StringReader(sql), out IList<ParseError> errors);
        if (errors.Count > 0)
        {
            error = $"line {errors[0].Line}: {errors[0].Message}";
            return false;
        }

        var generator = new Sql160ScriptGenerator(new SqlScriptGeneratorOptions
        {
            KeywordCasing = KeywordCasing.Uppercase,
            IndentationSize = 4,
            IncludeSemicolons = true,
        });

        generator.GenerateScript(fragment, out string script);
        formatted = KeepDeclarationsTogether(script.Replace("\r\n", "\n").Trim());
        return true;
    }

    /// <summary>ScriptDom puts a blank line after every statement; remove it between consecutive DECLAREs.</summary>
    private static string KeepDeclarationsTogether(string script)
    {
        var lines = script.Split('\n').ToList();
        for (int i = lines.Count - 2; i > 0; i--)
        {
            if (lines[i].Trim().Length == 0
                && lines[i - 1].TrimStart().StartsWith("DECLARE ", StringComparison.OrdinalIgnoreCase)
                && lines[i + 1].TrimStart().StartsWith("DECLARE ", StringComparison.OrdinalIgnoreCase))
            {
                lines.RemoveAt(i);
            }
        }

        return string.Join('\n', lines);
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

    /// <summary>A simple layout: each clause on its own line, AND/OR/ON indented, subqueries indented further.</summary>
    public static string BasicLayout(string sql, Dialect dialect)
    {
        var tokens = SqlLexer.Lex(sql, dialect).Where(t => t.Kind != TokenKind.Whitespace).ToList();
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
