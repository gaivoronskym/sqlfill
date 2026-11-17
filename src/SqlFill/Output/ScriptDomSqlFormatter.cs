using Microsoft.SqlServer.TransactSql.ScriptDom;
using SqlFill.Core;
using SqlFill.Dialects;

namespace SqlFill.Output;

/// <summary>Microsoft's own T-SQL formatter (ScriptDom), for Transact-SQL dialects.</summary>
public sealed class ScriptDomSqlFormatter(ISqlLexer lexer) : ISqlFormatter
{
    public string DisplayName => "SQL Server formatter";

    public bool Supports(ISqlDialect dialect) => dialect.Syntax.TransactSql;

    public bool TryFormat(string sql, ISqlDialect dialect, ICollection<string> warnings, out string formatted, out string? error)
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

        if (lexer.Lex(sql, dialect).Any(t => t.Kind == TokenKind.Comment))
            warnings.Add($"The {DisplayName} removed the comments from the SQL.");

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
}
