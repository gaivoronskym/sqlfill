using System.CommandLine;

namespace SqlFill.Cli;

public static class CliApp
{
    // Arguments starting with '@' are parameter names here, not response files.
    public static int Run(string[] args) =>
        Build().Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null }).Invoke();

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
        root.Subcommands.Add(ConfigCommand.Build());
        return root;
    }
}
