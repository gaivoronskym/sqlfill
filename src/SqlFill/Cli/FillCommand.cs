using System.CommandLine;
using System.Data.Common;
using SqlFill.Core;
using Spectre.Console;
using SqlFill.Dialects;

namespace SqlFill.Cli;

/// <summary>The main command: read input, fill in the values, write the SQL.</summary>
public sealed class FillCommand(
    ISqlFiller filler,
    IResultRenderer renderer,
    IClipboard clipboard,
    IQueryRunner runner,
    IChangingSqlDetector changeDetector,
    IUserConfigStore configStore,
    ITerminalFactory terminals,
    InteractiveSession interactive)
{
    private readonly Argument<string?> _entry = new("entry")
    {
        Description = "A copied log entry (NHibernate, EF Core or sp_executesql). Use - to read it from standard input.",
        Arity = ArgumentArity.ZeroOrOne,
    };

    private readonly Option<string?> _sql = new("--sql", "-s")
    {
        Description = "SQL with placeholders, given on its own (use with --params).",
    };

    private readonly Option<string?> _sqlFile = new("--sql-file")
    {
        Description = "Read the SQL from a file (- for standard input).",
    };

    private readonly Option<string?> _params = new("--params", "-p")
    {
        Description = "Values for --sql: an NHibernate or EF Core parameter list, or @p0=1, @p1=N'text'.",
    };

    private readonly Option<string?> _paramsFile = new("--params-file")
    {
        Description = "Read the values for --sql from a file (- for standard input).",
    };

    private readonly Option<bool> _clip = new("--clip")
    {
        Description = "Read the input from the clipboard and copy the result back to it.",
    };

    private readonly Option<bool> _copy = new("--copy", "-c")
    {
        Description = "Copy the result to the clipboard.",
    };

    private readonly Option<string?> _output = new("--output", "-o")
    {
        Description = "Write the SQL to this file instead of standard output.",
    };

    private readonly Option<bool> _dryRun = new("--dry-run")
    {
        Description = "Show each parameter, its type, the logged value and the SQL value, instead of the SQL.",
    };

    private readonly Option<string?> _exec = new("--exec", "-x")
    {
        Description = "Run the filled SQL on this connection string and show the results (mssql, postgres, mysql, sqlite). " +
                      "Use env:NAME to read the connection string from an environment variable.",
    };

    private readonly Option<bool> _yes = new("--yes", "-y")
    {
        Description = "With --exec: run SQL that can change data without asking first.",
    };

    private readonly Option<int> _maxRows = new("--max-rows")
    {
        Description = "With --exec: the most rows to show per result.",
        DefaultValueFactory = _ => 100,
    };

    private readonly Option<int> _timeout = new("--timeout")
    {
        Description = "With --exec: seconds to wait for each query.",
        DefaultValueFactory = _ => 30,
    };

    public void AddTo(Command command, SharedOptions shared)
    {
        command.Arguments.Add(_entry);
        foreach (var option in new Option[] { _sql, _sqlFile, _params, _paramsFile, _clip, _copy, _output, _dryRun, _exec, _yes, _maxRows, _timeout })
            command.Options.Add(option);
        command.SetAction(result => Run(result, shared));
    }

    private int Run(ParseResult result, SharedOptions shared)
    {
        var term = shared.Terminal(result, configColor: null);
        try
        {
            var config = configStore.Load();
            term = shared.Terminal(result, config.Color);
            var options = shared.Resolve(result, config);

            string? sql = result.GetValue(_sql) ?? ReadFile(result.GetValue(_sqlFile));
            string? parameters = result.GetValue(_params) ?? ReadFile(result.GetValue(_paramsFile));
            bool clip = result.GetValue(_clip);

            List<FilledQuery> queries;
            if (sql is not null || parameters is not null)
            {
                if (sql is null && Console.IsInputRedirected) sql = Console.In.ReadToEnd();
                if (string.IsNullOrWhiteSpace(sql)) throw new FillException("--params needs the SQL too: give it with --sql, --sql-file, or on standard input.");
                if (parameters is null) throw new FillException("--sql needs the values too: give them with --params or --params-file.");
                queries = [filler.FillTemplate(sql, parameters, options)];
            }
            else
            {
                string? entry = result.GetValue(_entry);
                string? input = clip
                    ? clipboard.Read()
                    : entry == "-" ? Console.In.ReadToEnd()
                    : entry ?? (Console.IsInputRedirected ? Console.In.ReadToEnd() : null);

                if (input is null) return interactive.Run(term, options, copy: result.GetValue(_copy));
                if (string.IsNullOrWhiteSpace(input))
                    throw new FillException(clip ? "The clipboard is empty." : "The input is empty.");

                queries = filler.FillLog(input, options).ToList();
            }

            if (result.GetValue(_dryRun))
            {
                renderer.DryRun(term, queries);
                renderer.Warnings(term, queries);
                return 0;
            }

            if (result.GetValue(_exec) is { } exec)
            {
                return Execute(term, queries, options.Dialect, exec, result);
            }

            string? outputPath = result.GetValue(_output);
            if (outputPath is not null)
            {
                File.WriteAllText(outputPath, renderer.PlainSql(queries) + Environment.NewLine);
                term.Success($"Saved to {Path.GetFullPath(outputPath)}");
            }
            else
            {
                renderer.Sql(term, queries, options.Dialect);
            }

            renderer.Warnings(term, queries);

            if (clip || result.GetValue(_copy))
            {
                clipboard.Write(renderer.PlainSql(queries));
                term.Success("Copied to the clipboard.");
            }

            return 0;
        }
        catch (FillException ex)
        {
            term.Error(ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DbException or ArgumentException)
        {
            term.Error(ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// Runs the queries. SQL that can change data is shown first and needs a "y" (or --yes);
    /// without a terminal to ask on, it needs --yes.
    /// </summary>
    private int Execute(Terminal term, List<FilledQuery> queries, ISqlDialect dialect, string exec, ParseResult result)
    {
        if (dialect.ProviderFactory is null) throw new FillException($"--exec does not support {dialect.Name} yet.");

        string connectionString = runner.ResolveConnectionString(exec);
        string target = runner.Describe(connectionString);

        if (term.StdoutIsTerminal) renderer.Sql(term, queries, dialect);
        renderer.Warnings(term, queries);

        string? changing = queries.Select(q => changeDetector.FindChangingKeyword(q.Sql, dialect)).FirstOrDefault(k => k is not null);
        if (changing is not null && !result.GetValue(_yes))
        {
            if (!term.StdinIsTerminal)
                throw new FillException($"This SQL can change data ({changing}), and there is no terminal to ask on. Add --yes to run it.");

            if (!term.StdoutIsTerminal) renderer.Sql(terminals.Create(ColorMode.Never), queries, dialect);
            term.Err.Markup(
                $"[yellow]This SQL can change data ([bold]{Markup.Escape(changing)}[/]).[/] " +
                $"Run it on [bold]{Markup.Escape(target)}[/]? [grey](y/N)[/] ");
            string answer = (Console.ReadLine() ?? "").Trim();
            if (!answer.Equals("y", StringComparison.OrdinalIgnoreCase) && !answer.Equals("yes", StringComparison.OrdinalIgnoreCase))
            {
                term.Note("Not run.");
                return 1;
            }
        }

        using var connection = runner.Connect(dialect, connectionString);
        for (int i = 0; i < queries.Count; i++)
        {
            var run = runner.Run(connection, queries[i].Sql, result.GetValue(_maxRows), result.GetValue(_timeout));
            string? title = queries.Count > 1 ? $"query {i + 1} of {queries.Count}" : null;
            renderer.Results(term, run, title);
        }

        return 0;
    }

    private static string? ReadFile(string? path) => path switch
    {
        null => null,
        "-" => Console.In.ReadToEnd(),
        _ when !File.Exists(path) => throw new FillException($"File not found: {path}"),
        _ => File.ReadAllText(path),
    };
}
