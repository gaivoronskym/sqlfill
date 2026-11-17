using SqlFill.Core;
using Spectre.Console;
using SqlFill.Dialects;

namespace SqlFill.Cli;

/// <summary>
/// Runs when <c>sqlfill</c> is started in a terminal with no input: paste a log entry, get the SQL back, repeat.
/// The SQL is copied to the clipboard only when <c>--copy</c> was given.
/// </summary>
public sealed class InteractiveSession(ISqlFiller filler, IResultRenderer renderer, IClipboard clipboard)
{
    public int Run(Terminal term, FillOptions options, bool copy)
    {
        string copyNote = copy
            ? "The SQL is also copied to the clipboard."
            : "[grey]Add --copy to also copy the SQL to the clipboard.[/]";

        term.Out.Write(new Panel(new Markup(
                "Paste a log entry from [bold]NHibernate[/], [bold]EF Core[/] or [bold]sp_executesql[/],\n" +
                $"then press [bold]Enter[/] on an empty line. {copyNote}\n" +
                "[grey]Type exit or press Ctrl+C to quit. Run sqlfill --help for all options.[/]"))
        {
            Header = new PanelHeader($" SqlFill · {options.Dialect.Name} "),
            Border = BoxBorder.Rounded,
            BorderStyle = Style.Parse("deepskyblue1"),
            Padding = new Padding(1, 0),
        });

        bool clipboardWorks = copy;
        while (true)
        {
            term.Out.WriteLine();
            term.Out.Markup("[deepskyblue1 bold]›[/] ");

            var lines = new List<string>();
            while (true)
            {
                string? line = Console.ReadLine();
                if (line is null) return 0;
                if (line.Trim().Length == 0)
                {
                    if (lines.Count == 0) continue;
                    break;
                }

                lines.Add(line);
            }

            string input = string.Join('\n', lines).Trim();
            if (input.Equals("exit", StringComparison.OrdinalIgnoreCase) || input.Equals("quit", StringComparison.OrdinalIgnoreCase))
                return 0;

            try
            {
                var results = filler.FillLog(input, options);
                term.Out.WriteLine();
                renderer.Sql(term, results, options.Dialect);
                renderer.Warnings(term, results);

                if (clipboardWorks)
                {
                    try
                    {
                        clipboard.Write(renderer.PlainSql(results));
                        term.Success("Copied to the clipboard.");
                    }
                    catch (FillException ex)
                    {
                        clipboardWorks = false;
                        term.Warning(ex.Message);
                    }
                }
            }
            catch (FillException ex)
            {
                term.Error(ex.Message);
            }
        }
    }
}
