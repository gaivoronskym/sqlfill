using System.CommandLine;

namespace SqlFill.Cli;

/// <summary>Builds the command tree from the registered commands and runs it.</summary>
public sealed class CliApp(SharedOptions shared, FillCommand fill, IEnumerable<ISubcommand> subcommands)
{
    public int Run(string[] args) => Parse(args).Invoke();

    public ParseResult Parse(string[] args)
    {
        var root = Build();

        // Arguments starting with '@' are parameter names here, not response files.
        var result = root.Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null });

        // System.CommandLine lists a parent's arguments in its subcommands' help. The log entry argument
        // belongs to the main command only, so hide it once a subcommand (watch, config) was chosen.
        // Parsing is already done, so this changes nothing but the help text.
        if (result.CommandResult.Command != root)
        {
            foreach (var argument in root.Arguments) argument.Hidden = true;
        }

        return result;
    }

    private RootCommand Build()
    {
        var root = new RootCommand(
            "Fill logged SQL parameter values into the SQL so the query can be run directly.\n\n" +
            "Examples:\n" +
            "  sqlfill \"SELECT * FROM T WHERE Id = @p0;@p0 = 5 [Type: Int32 (0:0:0)]\"\n" +
            "  Get-Clipboard | sqlfill            (PowerShell)\n" +
            "  sqlfill --clip                     (read the clipboard, copy the SQL back)\n" +
            "  sqlfill -s \"SELECT @p0\" -p \"@p0=N'x'\"\n" +
            "  sqlfill                            (paste interactively)");

        shared.AddTo(root);
        fill.AddTo(root, shared);
        foreach (var subcommand in subcommands) root.Subcommands.Add(subcommand.Build(shared));
        return root;
    }
}
