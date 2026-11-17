using System.Text.RegularExpressions;

namespace SqlFill.Core;

public enum TokenKind
{
    Whitespace,
    Word,
    String,
    QuotedIdentifier,
    Number,
    Comment,
    Parameter,
    SystemVariable,
    Punctuation,
}

public readonly record struct Token(TokenKind Kind, string Text);

/// <summary>
/// Splits SQL into tokens, so placeholders inside string literals, quoted names and comments are never touched.
/// Joining the token texts gives back the original SQL exactly.
/// </summary>
public static partial class SqlLexer
{
    public static List<Token> Lex(string sql, Dialect dialect)
    {
        var tokens = new List<Token>();
        int i = 0;
        int n = sql.Length;

        char Peek(int offset) => i + offset < n ? sql[i + offset] : '\0';
        bool AfterWordChar(int at) => at > 0 && IsWordChar(sql[at - 1]);

        while (i < n)
        {
            int start = i;
            char c = sql[i];
            TokenKind kind;

            if (char.IsWhiteSpace(c))
            {
                while (i < n && char.IsWhiteSpace(sql[i])) i++;
                kind = TokenKind.Whitespace;
            }
            else if ((c == '-' && Peek(1) == '-') || (c == '#' && dialect == Dialect.MySql))
            {
                while (i < n && sql[i] != '\n' && sql[i] != '\r') i++;
                kind = TokenKind.Comment;
            }
            else if (c == '/' && Peek(1) == '*')
            {
                int end = sql.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? n : end + 2;
                kind = TokenKind.Comment;
            }
            else if (IsStringPrefix(c) && Peek(1) == '\'' && !AfterWordChar(start))
            {
                i = SkipQuoted(sql, i + 1, '\'', dialect);
                kind = TokenKind.String;
            }
            else if (c == '\'')
            {
                i = SkipQuoted(sql, i, '\'', dialect);
                kind = TokenKind.String;
            }
            else if (c == '"')
            {
                i = SkipQuoted(sql, i, '"', dialect);
                kind = TokenKind.QuotedIdentifier;
            }
            else if (c == '`' && dialect == Dialect.MySql)
            {
                i = SkipQuoted(sql, i, '`', dialect);
                kind = TokenKind.QuotedIdentifier;
            }
            else if (c == '[' && dialect is Dialect.MsSql or Dialect.Sqlite)
            {
                i = SkipBracketed(sql, i);
                kind = TokenKind.QuotedIdentifier;
            }
            else if (c == '$' && char.IsDigit(Peek(1)))
            {
                i++;
                while (i < n && char.IsDigit(sql[i])) i++;
                kind = TokenKind.Parameter;
            }
            else if (c == '$' && dialect == Dialect.Postgres && TrySkipDollarQuoted(sql, i, out int dollarEnd))
            {
                i = dollarEnd;
                kind = TokenKind.String;
            }
            else if (c == '@' && Peek(1) == '@')
            {
                i += 2;
                while (i < n && IsWordChar(sql[i])) i++;
                kind = TokenKind.SystemVariable;
            }
            else if (c == '@' && IsWordStart(Peek(1)))
            {
                i++;
                while (i < n && IsWordChar(sql[i])) i++;
                kind = TokenKind.Parameter;
            }
            else if (c == ':' && Peek(1) == ':')
            {
                i += 2;
                kind = TokenKind.Punctuation;
            }
            else if (c == ':' && dialect != Dialect.MsSql && IsWordStart(Peek(1)) && !AfterWordChar(start))
            {
                i++;
                while (i < n && IsWordChar(sql[i])) i++;
                kind = TokenKind.Parameter;
            }
            else if (c == '?')
            {
                i++;
                kind = TokenKind.Parameter;
            }
            else if (char.IsDigit(c) || (c == '.' && char.IsDigit(Peek(1))))
            {
                i = SkipNumber(sql, i);
                kind = TokenKind.Number;
            }
            else if (IsWordStart(c) || (c == '#' && dialect == Dialect.MsSql))
            {
                i++;
                while (i < n && IsWordChar(sql[i])) i++;
                kind = TokenKind.Word;
            }
            else
            {
                i++;
                kind = TokenKind.Punctuation;
            }

            tokens.Add(new Token(kind, sql[start..i]));
        }

        return tokens;
    }

    public static bool IsWordStart(char c) => char.IsLetter(c) || c == '_';

    public static bool IsWordChar(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$' || c == '#';

    private static bool IsStringPrefix(char c) => c is 'N' or 'n' or 'E' or 'e' or 'X' or 'x' or 'B' or 'b';

    private static int SkipQuoted(string sql, int open, char quote, Dialect dialect)
    {
        int i = open + 1;
        while (i < sql.Length)
        {
            char c = sql[i];
            if (c == '\\' && quote == '\'' && dialect == Dialect.MySql)
            {
                i += 2;
                continue;
            }

            if (c == quote)
            {
                if (i + 1 < sql.Length && sql[i + 1] == quote)
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return sql.Length;
    }

    private static int SkipBracketed(string sql, int open)
    {
        int i = open + 1;
        while (i < sql.Length)
        {
            if (sql[i] == ']')
            {
                if (i + 1 < sql.Length && sql[i + 1] == ']')
                {
                    i += 2;
                    continue;
                }

                return i + 1;
            }

            i++;
        }

        return sql.Length;
    }

    private static bool TrySkipDollarQuoted(string sql, int start, out int end)
    {
        var tag = DollarTag().Match(sql, start);
        end = start;
        if (!tag.Success || tag.Index != start) return false;

        int close = sql.IndexOf(tag.Value, start + tag.Length, StringComparison.Ordinal);
        end = close < 0 ? sql.Length : close + tag.Length;
        return true;
    }

    private static int SkipNumber(string sql, int i)
    {
        int n = sql.Length;
        if (sql[i] == '0' && i + 1 < n && (sql[i + 1] == 'x' || sql[i + 1] == 'X'))
        {
            i += 2;
            while (i < n && Uri.IsHexDigit(sql[i])) i++;
            return i;
        }

        while (i < n && char.IsDigit(sql[i])) i++;
        if (i < n && sql[i] == '.')
        {
            i++;
            while (i < n && char.IsDigit(sql[i])) i++;
        }

        if (i < n && (sql[i] == 'e' || sql[i] == 'E'))
        {
            int j = i + 1;
            if (j < n && (sql[j] == '+' || sql[j] == '-')) j++;
            if (j < n && char.IsDigit(sql[j]))
            {
                i = j;
                while (i < n && char.IsDigit(sql[i])) i++;
            }
        }

        return i;
    }

    [GeneratedRegex(@"\$(?:[A-Za-z_][A-Za-z_0-9]*)?\$")]
    private static partial Regex DollarTag();
}
