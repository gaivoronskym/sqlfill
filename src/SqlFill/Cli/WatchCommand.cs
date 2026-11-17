using System.CommandLine;
using SqlFill.Core;
using SqlFill.Output;
using SqlFill.Parsing;
using Spectre.Console;
using SqlFill.Dialects;

namespace SqlFill.Cli;

/// <summary><c>sqlfill watch app.log</c>: follow a log file and print each query, filled in, as it is logged.</summary>
public sealed class WatchCommand(
    ISqlFiller filler,
    ILogReader logReader,
    ILogFollower follower,
    ISqlHighlighter highlighter,
    IUserConfigStore configStore) : ISubcommand
{
    public Command Build(SharedOptions shared)
    {
        var file = new Argument<string>("file") { Description = "The log file to follow." };
        var fromStart = new Option<bool>("--from-start")
        {
            Description = "Also fill the queries already in the file, not only new ones.",
        };

        var command = new Command("watch", "Follow a log file and print each query, already filled in, as it is logged. Ctrl+C stops.")
        {
            file,
            fromStart,
        };

        command.SetAction(async (result, cancellation) =>
        {
            var term = shared.Terminal(result, configColor: null);
            try
            {
                var config = configStore.Load();
                term = shared.Terminal(result, config.Color);
                var options = shared.Resolve(result, config);
                string path = Path.GetFullPath(result.GetValue(file)!);
                if (!File.Exists(path)) throw new FillException($"File not found: {path}");

                term.Note($"Watching {path} ({options.Dialect.Name}). Press Ctrl+C to stop.");
                int count = 0;
                await follower.FollowAsync(path, result.GetValue(fromStart), record => count += Print(term, record, options), cancellation);
                term.Note(count == 1 ? "Stopped after 1 query." : $"Stopped after {count} queries.");
                return 0;
            }
            catch (FillException ex)
            {
                term.Error(ex.Message);
                return 1;
            }
        });

        return command;
    }

    /// <summary>Fills and prints the queries in one log record. Returns how many were printed.</summary>
    private int Print(Terminal term, string record, FillOptions options)
    {
        if (logReader.Detect(record) is null) return 0;

        IReadOnlyList<FilledQuery> queries;
        try
        {
            queries = filler.FillLog(record, options);
        }
        catch (FillException ex)
        {
            term.Warning($"Skipped a log entry: {ex.Message}");
            return 0;
        }

        foreach (var query in queries)
        {
            if (term.StdoutIsTerminal)
            {
                term.Out.Write(new Rule($"[grey]{DateTime.Now:HH:mm:ss} · {Markup.Escape(query.Source)}[/]")
                {
                    Justification = Justify.Left,
                    Style = Style.Parse("grey"),
                });
            }

            string sql = query.Sql.TrimEnd();
            if (!sql.EndsWith(';')) sql += ";";
            Console.Out.WriteLine(term.ColorOut ? highlighter.Highlight(sql, options.Dialect) : sql);
            if (!term.StdoutIsTerminal) Console.Out.WriteLine();
            Console.Out.Flush();

            foreach (var warning in query.Warnings) term.Warning(warning);
        }

        return queries.Count;
    }
}
