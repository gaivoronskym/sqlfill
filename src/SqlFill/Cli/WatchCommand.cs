using System.CommandLine;
using System.Text;
using SqlFill.Core;
using SqlFill.Output;
using SqlFill.Parsing;
using Spectre.Console;

namespace SqlFill.Cli;

/// <summary><c>sqlfill watch app.log</c>: follow a log file and print each query, filled in, as it is logged.</summary>
public static class WatchCommand
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>A record is complete when the next one starts, or when nothing new has arrived for this long.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(600);

    public static Command Build(SharedOptions shared)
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
            var term = new Terminal(shared.ColorMode(result, configColor: null));
            try
            {
                var config = UserConfig.Load();
                term = new Terminal(shared.ColorMode(result, config.Color));
                var options = shared.Resolve(result, config);
                string path = Path.GetFullPath(result.GetValue(file)!);
                if (!File.Exists(path)) throw new FillException($"File not found: {path}");

                term.Note($"Watching {path} ({Names.Display(options.Dialect)}). Press Ctrl+C to stop.");
                int count = 0;
                await FollowAsync(path, result.GetValue(fromStart), record => count += Print(term, record, options), cancellation);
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
    private static int Print(Terminal term, string record, FillOptions options)
    {
        if (InputReader.Detect(record) is null) return 0;

        List<FilledQuery> queries;
        try
        {
            queries = FillEngine.FillLog(record, options);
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
            Console.Out.WriteLine(term.ColorOut ? SqlHighlighter.Highlight(sql, options.Dialect) : sql);
            if (!term.StdoutIsTerminal) Console.Out.WriteLine();
            Console.Out.Flush();

            foreach (var warning in query.Warnings) term.Warning(warning);
        }

        return queries.Count;
    }

    /// <summary>
    /// Reads new text as it is appended and hands over complete log records. Copes with the file being
    /// truncated or replaced (log rotation) by starting again from its beginning.
    /// </summary>
    public static async Task FollowAsync(string path, bool fromStart, Action<string> onRecord, CancellationToken cancellation)
    {
        var pending = new StringBuilder();
        string partialLine = "";
        DateTime lastData = DateTime.UtcNow;
        bool first = true;

        void Flush()
        {
            if (pending.ToString().Trim().Length > 0) onRecord(pending.ToString());
            pending.Clear();
        }

        while (!cancellation.IsCancellationRequested)
        {
            FileStream stream;
            try
            {
                stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            }
            catch (FileNotFoundException)
            {
                // Rotated away and not created again yet.
                if (!await Delay(cancellation)) break;
                continue;
            }

            using (stream)
            using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true))
            {
                if (first && !fromStart) stream.Seek(0, SeekOrigin.End);
                first = false;

                while (!cancellation.IsCancellationRequested)
                {
                    string text = await reader.ReadToEndAsync(cancellation).ConfigureAwait(false);
                    if (text.Length > 0)
                    {
                        lastData = DateTime.UtcNow;
                        var lines = (partialLine + text).Replace("\r\n", "\n").Split('\n');
                        partialLine = lines[^1];
                        foreach (var line in lines[..^1])
                        {
                            if (LogText.IsRecordStart(line)) Flush();
                            pending.Append(line).Append('\n');
                        }
                    }
                    else if (DateTime.UtcNow - lastData > QuietPeriod)
                    {
                        if (partialLine.Length > 0)
                        {
                            if (LogText.IsRecordStart(partialLine)) Flush();
                            pending.Append(partialLine).Append('\n');
                            partialLine = "";
                        }

                        Flush();
                    }

                    // Truncated, or a new file was put in its place.
                    var info = new FileInfo(path);
                    if (!info.Exists || info.Length < stream.Position) break;

                    if (!await Delay(cancellation)) break;
                }
            }

            Flush();
            partialLine = "";
        }

        Flush();
    }

    private static async Task<bool> Delay(CancellationToken cancellation)
    {
        try
        {
            await Task.Delay(PollInterval, cancellation).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }
}
