using SqlFill.Core;
using SqlFill.Output;
using Spectre.Console;

namespace SqlFill.Cli;

/// <summary>Writes results: styled on a terminal, plain SQL when piped.</summary>
public static class Render
{
    /// <summary>All queries as one plain text, ready to run: queries are separated by a blank line and end with ';'.</summary>
    public static string PlainSql(IReadOnlyList<FilledQuery> queries) =>
        queries.Count == 1
            ? queries[0].Sql
            : string.Join("\n\n", queries.Select(q => Terminated(q.Sql)));

    public static void Sql(Terminal term, IReadOnlyList<FilledQuery> queries, Dialect dialect)
    {
        if (!term.StdoutIsTerminal)
        {
            string plain = PlainSql(queries);
            Console.Out.WriteLine(term.ColorOut ? SqlHighlighter.Highlight(plain, dialect) : plain);
            Console.Out.Flush();
            return;
        }

        for (int i = 0; i < queries.Count; i++)
        {
            var q = queries[i];
            string count = q.Parameters.Count == 1 ? "1 parameter" : $"{q.Parameters.Count} parameters";
            string position = queries.Count > 1 ? $" · query {i + 1} of {queries.Count}" : "";
            term.Out.Write(new Rule($"[grey]{Markup.Escape(q.Source)} · {Names.Display(dialect)} · {count}{position}[/]")
            {
                Justification = Justify.Left,
                Style = Style.Parse("grey"),
            });

            string sql = queries.Count > 1 ? Terminated(q.Sql) : q.Sql;
            Console.Out.WriteLine(term.ColorOut ? SqlHighlighter.Highlight(sql, dialect) : sql);
            if (i < queries.Count - 1) Console.Out.WriteLine();
        }

        Console.Out.Flush();
    }

    public static void Warnings(Terminal term, IReadOnlyList<FilledQuery> queries)
    {
        for (int i = 0; i < queries.Count; i++)
        {
            string prefix = queries.Count > 1 ? $"Query {i + 1}: " : "";
            foreach (var warning in queries[i].Warnings) term.Warning(prefix + warning);
        }
    }

    private static string Terminated(string sql)
    {
        string trimmed = sql.TrimEnd();
        return trimmed.EndsWith(';') ? trimmed : trimmed + ";";
    }
}
