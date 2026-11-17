using System.Text;
using SqlFill.Core;
using SqlFill.Dialects;

namespace SqlFill.Output;

/// <summary>Colours SQL for the terminal with ANSI escape codes. Text is never wrapped or changed.</summary>
public sealed class AnsiSqlHighlighter(ISqlLexer lexer, ISqlKeywords keywords) : ISqlHighlighter
{
    private const string Reset = "\u001b[0m";
    private const string Keyword = "\u001b[1;94m";
    private const string StringLiteral = "\u001b[32m";
    private const string NumberLiteral = "\u001b[35m";
    private const string Comment = "\u001b[90;3m";
    private const string Placeholder = "\u001b[1;30;43m";
    private const string SystemVariable = "\u001b[36m";
    private const string Name = "\u001b[37m";

    public string Highlight(string sql, ISqlDialect dialect)
    {
        var sb = new StringBuilder(sql.Length * 2);
        foreach (var token in lexer.Lex(sql, dialect))
        {
            string? colour = token.Kind switch
            {
                TokenKind.Word when keywords.IsKeyword(token.Text) => Keyword,
                TokenKind.Word when token.Text.Equals("NULL", StringComparison.OrdinalIgnoreCase) => Keyword,
                TokenKind.String => StringLiteral,
                TokenKind.Number => NumberLiteral,
                TokenKind.Comment => Comment,
                // A placeholder still in the output had no value: make it stand out.
                TokenKind.Parameter => Placeholder,
                TokenKind.SystemVariable => SystemVariable,
                TokenKind.QuotedIdentifier => Name,
                _ => null,
            };

            if (colour is null)
            {
                sb.Append(token.Text);
            }
            else
            {
                // Keep colours from running over line breaks inside multi-line tokens.
                sb.Append(colour).Append(token.Text.Replace("\n", Reset + "\n" + colour)).Append(Reset);
            }
        }

        return sb.ToString();
    }
}
