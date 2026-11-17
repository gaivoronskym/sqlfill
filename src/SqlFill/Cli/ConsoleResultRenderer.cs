using SqlFill.Core;
using SqlFill.Output;
using Spectre.Console;
using SqlFill.Dialects;

namespace SqlFill.Cli;

/// <summary>Writes results: styled on a terminal, plain SQL when piped.</summary>
public sealed class ConsoleResultRenderer(ISqlHighlighter highlighter) : IResultRenderer
{
    /// <summary>All queries as one plain text, ready to run: queries are separated by a blank line and end with ';'.</summary>
    public string PlainSql(IReadOnlyList<FilledQuery> queries) =>
        queries.Count == 1
            ? queries[0].Sql
            : string.Join("\n\n", queries.Select(q => Terminated(q.Sql)));

    public void Sql(Terminal term, IReadOnlyList<FilledQuery> queries, ISqlDialect dialect)
    {
        if (!term.StdoutIsTerminal)
        {
            string plain = PlainSql(queries);
            Console.Out.WriteLine(term.ColorOut ? highlighter.Highlight(plain, dialect) : plain);
            Console.Out.Flush();
            return;
        }

        for (int i = 0; i < queries.Count; i++)
        {
            var q = queries[i];
            string count = q.Parameters.Count == 1 ? "1 parameter" : $"{q.Parameters.Count} parameters";
            string position = queries.Count > 1 ? $" · query {i + 1} of {queries.Count}" : "";
            term.Out.Write(new Rule($"[grey]{Markup.Escape(q.Source)} · {dialect.Name} · {count}{position}[/]")
            {
                Justification = Justify.Left,
                Style = Style.Parse("grey"),
            });

            string sql = queries.Count > 1 ? Terminated(q.Sql) : q.Sql;
            Console.Out.WriteLine(term.ColorOut ? highlighter.Highlight(sql, dialect) : sql);
            if (i < queries.Count - 1) Console.Out.WriteLine();
        }

        Console.Out.Flush();
    }

    /// <summary>
    /// Shows each parameter with its type, the value as logged and the SQL value that will be inserted.
    /// A table on a terminal; tab-separated columns with a header when piped.
    /// </summary>
    public void DryRun(Terminal term, IReadOnlyList<FilledQuery> queries)
    {
        if (!term.StdoutIsTerminal)
        {
            Console.Out.WriteLine(string.Join('\t', queries.Count > 1 ? "query" : null, "parameter", "type", "logged value", "sql value", "used").TrimStart('\t'));
            for (int i = 0; i < queries.Count; i++)
            {
                foreach (var p in queries[i].Parameters)
                {
                    var cells = new[] { p.Parameter.Name, p.TypeDescription, Logged(p.Parameter), p.Literal, p.Used ? "yes" : "no" }
                        .Select(Tsv);
                    Console.Out.WriteLine((queries.Count > 1 ? $"{i + 1}\t" : "") + string.Join('\t', cells));
                }
            }

            return;
        }

        for (int i = 0; i < queries.Count; i++)
        {
            var q = queries[i];
            var table = new Table()
                .Border(TableBorder.Rounded)
                .BorderColor(Color.Grey)
                .Title(queries.Count > 1 ? $"[grey]{Markup.Escape(q.Source)} · query {i + 1} of {queries.Count}[/]" : $"[grey]{Markup.Escape(q.Source)}[/]")
                .AddColumn("[bold]Parameter[/]")
                .AddColumn("[bold]Type[/]")
                .AddColumn("[bold]Logged value[/]")
                .AddColumn("[bold]SQL value[/]")
                .AddColumn(new TableColumn("[bold]Used[/]").Centered());

            foreach (var p in q.Parameters)
            {
                table.AddRow(
                    $"[bold]{Markup.Escape(p.Parameter.Name)}[/]",
                    $"[grey]{Markup.Escape(p.TypeDescription)}[/]",
                    p.Parameter.IsNull ? "[grey]NULL[/]" : Markup.Escape(Logged(p.Parameter)),
                    $"[green]{Markup.Escape(p.Literal)}[/]",
                    p.Used ? "[green]✔[/]" : "[yellow]✖[/]");
            }

            if (q.Parameters.Count == 0) table.AddRow("[grey](no parameters)[/]", "", "", "", "");
            term.Out.Write(table);
        }
    }

    /// <summary>Query results: tables on a terminal, tab-separated columns with a header when piped.</summary>
    public void Results(Terminal term, RunResult result, string? title)
    {
        if (!term.StdoutIsTerminal)
        {
            foreach (var set in result.Sets)
            {
                Console.Out.WriteLine(string.Join('\t', set.Columns.Select(Tsv)));
                foreach (var row in set.Rows) Console.Out.WriteLine(string.Join('\t', row.Select(v => v is null ? "NULL" : Tsv(v))));
                Console.Out.WriteLine();
                if (set.TotalRows > set.Rows.Count) term.Note($"{set.TotalRows} rows; showed the first {set.Rows.Count} (use --max-rows to change).");
            }
        }
        else
        {
            foreach (var set in result.Sets)
            {
                var table = new Table().Border(TableBorder.Rounded).BorderColor(Color.Grey);
                if (title is not null) table.Title($"[grey]{Markup.Escape(title)}[/]");
                foreach (var column in set.Columns) table.AddColumn($"[bold]{Markup.Escape(column)}[/]");
                foreach (var row in set.Rows)
                    table.AddRow(row.Select(v => v is null ? "[grey]NULL[/]" : Markup.Escape(v)).ToArray());

                string rows = set.TotalRows == 1 ? "1 row" : $"{set.TotalRows} rows";
                table.Caption(set.TotalRows > set.Rows.Count
                    ? $"[grey]{rows}; showing the first {set.Rows.Count} (use --max-rows to change)[/]"
                    : $"[grey]{rows}[/]");
                term.Out.Write(table);
            }
        }

        if (result.RecordsAffected >= 0 && (result.Sets.Count == 0 || result.RecordsAffected > 0))
        {
            term.Success(result.RecordsAffected == 1 ? "1 row affected." : $"{result.RecordsAffected} rows affected.");
        }
        else if (result.Sets.Count == 0)
        {
            term.Success("Done.");
        }
    }

    private static string Logged(SqlParameter p) =>
        p.ValueHidden ? "? (hidden)" : p.Value is null ? "NULL" : p.WasQuoted ? $"'{p.Value}'" : p.Value;

    private static string Tsv(string text) =>
        text.Replace("\\", "\\\\").Replace("\t", "\\t").Replace("\r", "\\r").Replace("\n", "\\n");

    public void Warnings(Terminal term, IReadOnlyList<FilledQuery> queries)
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
