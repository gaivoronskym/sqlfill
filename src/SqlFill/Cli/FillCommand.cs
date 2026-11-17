using System.CommandLine;
using SqlFill.Core;

namespace SqlFill.Cli;

/// <summary>The main command: read input, fill in the values, write the SQL.</summary>
public sealed class FillCommand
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

    private readonly SharedOptions _shared;

    public FillCommand(SharedOptions shared) => _shared = shared;

    public void AddTo(Command command)
    {
        command.Arguments.Add(_entry);
        foreach (var option in new Option[] { _sql, _sqlFile, _params, _paramsFile, _clip, _copy, _output })
            command.Options.Add(option);
        command.SetAction(Run);
    }

    private int Run(ParseResult result)
    {
        var term = new Terminal(_shared.ColorMode(result, configColor: null));
        try
        {
            var config = UserConfig.Load();
            term = new Terminal(_shared.ColorMode(result, config.Color));
            var options = _shared.Resolve(result, config);

            string? sql = result.GetValue(_sql) ?? ReadFile(result.GetValue(_sqlFile));
            string? parameters = result.GetValue(_params) ?? ReadFile(result.GetValue(_paramsFile));
            bool clip = result.GetValue(_clip);

            List<FilledQuery> queries;
            if (sql is not null || parameters is not null)
            {
                if (sql is null && Console.IsInputRedirected) sql = Console.In.ReadToEnd();
                if (string.IsNullOrWhiteSpace(sql)) throw new FillException("--params needs the SQL too: give it with --sql, --sql-file, or on standard input.");
                if (parameters is null) throw new FillException("--sql needs the values too: give them with --params or --params-file.");
                queries = [FillEngine.FillTemplate(sql, parameters, options)];
            }
            else
            {
                string? entry = result.GetValue(_entry);
                string? input = clip
                    ? ClipboardText.Read()
                    : entry == "-" ? Console.In.ReadToEnd()
                    : entry ?? (Console.IsInputRedirected ? Console.In.ReadToEnd() : null);

                if (input is null) return InteractiveMode.Run(term, options);
                if (string.IsNullOrWhiteSpace(input))
                    throw new FillException(clip ? "The clipboard is empty." : "The input is empty.");

                queries = FillEngine.FillLog(input, options);
            }

            string? outputPath = result.GetValue(_output);
            if (outputPath is not null)
            {
                File.WriteAllText(outputPath, Render.PlainSql(queries) + Environment.NewLine);
                term.Success($"Saved to {Path.GetFullPath(outputPath)}");
            }
            else
            {
                Render.Sql(term, queries, options.Dialect);
            }

            Render.Warnings(term, queries);

            if (clip || result.GetValue(_copy))
            {
                ClipboardText.Write(Render.PlainSql(queries));
                term.Success("Copied to the clipboard.");
            }

            return 0;
        }
        catch (FillException ex)
        {
            term.Error(ex.Message);
            return 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            term.Error(ex.Message);
            return 1;
        }
    }

    private static string? ReadFile(string? path) => path switch
    {
        null => null,
        "-" => Console.In.ReadToEnd(),
        _ when !File.Exists(path) => throw new FillException($"File not found: {path}"),
        _ => File.ReadAllText(path),
    };
}
