using System.CommandLine;

namespace SqlFill.Cli;

public static class CliApp
{
    public static int Run(string[] args) => Parse(args).Invoke();

    public static ParseResult Parse(string[] args)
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

    public static RootCommand Build()
    {
        var root = new RootCommand(
            "Fill logged SQL parameter values into the SQL so the query can be run directly.\n\n" +
            "Examples:\n" +
            "  sqlfill \"SELECT * FROM T WHERE Id = @p0;@p0 = 5 [Type: Int32 (0:0:0)]\"\n" +
            "  Get-Clipboard | sqlfill            (PowerShell)\n" +
            "  sqlfill --clip                     (read the clipboard, copy the SQL back)\n" +
            "  sqlfill -s \"SELECT @p0\" -p \"@p0=N'x'\"\n" +
            "  sqlfill                            (paste interactively)");

        var shared = new SharedOptions();
        shared.AddTo(root);
        new FillCommand(shared).AddTo(root);
        root.Subcommands.Add(WatchCommand.Build(shared));
        root.Subcommands.Add(ConfigCommand.Build());
        return root;
    }
}
