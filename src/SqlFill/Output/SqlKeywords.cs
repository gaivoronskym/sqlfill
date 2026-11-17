namespace SqlFill.Output;

/// <summary>Common keywords across SQL Server, PostgreSQL, MySQL, SQLite and Oracle.</summary>
public sealed class SqlKeywords : ISqlKeywords
{
    private static readonly HashSet<string> Keywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "ADD", "ALL", "ALTER", "AND", "ANY", "APPLY", "AS", "ASC", "BEGIN", "BETWEEN", "BY", "CALL", "CASE", "CAST",
        "COMMIT", "CONSTRAINT", "CREATE", "CROSS", "CURRENT", "DECLARE", "DEFAULT", "DELETE", "DESC", "DISTINCT",
        "DROP", "ELSE", "END", "ESCAPE", "EXCEPT", "EXEC", "EXECUTE", "EXISTS", "FALSE", "FETCH", "FIRST", "FOR",
        "FROM", "FULL", "GO", "GROUP", "HAVING", "IF", "ILIKE", "IN", "INDEX", "INNER", "INSERT", "INTERSECT",
        "INTO", "IS", "JOIN", "KEY", "LEFT", "LIKE", "LIMIT", "MERGE", "NEXT", "NOT", "NULL", "OFFSET", "ON",
        "ONLY", "OR", "ORDER", "OUTER", "OUTPUT", "OVER", "PARTITION", "PERCENT", "PRIMARY", "RETURN", "RETURNING",
        "RIGHT", "ROLLBACK", "ROW", "ROWS", "SELECT", "SET", "TABLE", "THEN", "TIES", "TOP", "TRAN", "TRANSACTION",
        "TRUE", "TRUNCATE", "UNION", "UNIQUE", "UPDATE", "USING", "VALUES", "VIEW", "WHEN", "WHERE", "WHILE", "WITH",
    };

    public bool IsKeyword(string word) => Keywords.Contains(word);
}
