using SqlFill.Core;
using SqlFill.Dialects;

namespace SqlFill.Cli;

/// <summary>
/// Looks for keywords that can change data or the database. Words inside strings, quoted names and comments
/// are ignored. Errs on the side of asking: a REPLACE() function also counts.
/// </summary>
public sealed class ChangingSqlDetector(ISqlLexer lexer) : IChangingSqlDetector
{
    private static readonly HashSet<string> ChangingWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "INSERT", "UPDATE", "DELETE", "MERGE", "UPSERT", "REPLACE", "TRUNCATE", "DROP", "ALTER", "CREATE",
        "RENAME", "GRANT", "REVOKE", "DENY", "EXEC", "EXECUTE", "CALL", "COPY", "BULK", "BACKUP", "RESTORE",
        "DBCC", "SHUTDOWN", "KILL",
    };

    public string? FindChangingKeyword(string sql, ISqlDialect dialect)
    {
        bool sawSelect = false;
        foreach (var token in lexer.Lex(sql, dialect))
        {
            if (token.Kind != TokenKind.Word) continue;
            if (ChangingWords.Contains(token.Text)) return token.Text.ToUpperInvariant();
            if (token.Text.Equals("SELECT", StringComparison.OrdinalIgnoreCase)) sawSelect = true;

            // SELECT ... INTO new_table creates a table.
            if (sawSelect && token.Text.Equals("INTO", StringComparison.OrdinalIgnoreCase)) return "SELECT INTO";
        }

        return null;
    }
}
