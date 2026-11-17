using System.CommandLine;
using SqlFill.Core;

namespace SqlFill.Cli;

/// <summary>Options that control how values are read and written. Defaults come from the user settings.</summary>
public sealed class SharedOptions
{
    public Option<string?> Dialect { get; } = new("--dialect", "-d")
    {
        Description = $"Database the SQL is for: {string.Join(", ", Names.Dialects)}. Default: mssql.",
        Recursive = true,
    };

    public Option<string?> From { get; } = new("--from", "-f")
    {
        Description = $"Kind of log: {string.Join(", ", Names.Formats)}. Default: auto.",
        Recursive = true,
    };

    public Option<string?> Culture { get; } = new("--culture")
    {
        Description = "How the log writes numbers and dates, e.g. de-DE when it shows 1,5. Default: ISO, then this PC's format.",
        Recursive = true,
    };

    public Option<bool> Lenient { get; } = new("--lenient")
    {
        Description = "Insert values SqlFill cannot read as written, with a warning, instead of stopping.",
        Recursive = true,
    };

    public Option<bool> Declare { get; } = new("--declare")
    {
        Description = "Keep the placeholders and put a DECLARE for each value above the query (SQL Server only).",
        Recursive = true,
    };

    public Option<bool> Reformat { get; } = new("--reformat", "-r")
    {
        Description = "Lay the SQL out over several indented lines.",
        Recursive = true,
    };

    public Option<string?> Color { get; } = new("--color")
    {
        Description = "Colours in the output: auto, always or never. Default: auto (only on a terminal; NO_COLOR is respected).",
        Recursive = true,
    };

    public void AddTo(Command command)
    {
        foreach (var option in new Option[] { Dialect, From, Culture, Lenient, Declare, Reformat, Color })
            command.Options.Add(option);
    }

    public ColorMode ColorMode(ParseResult result, string? configColor)
    {
        try
        {
            return Terminal.ParseColorMode(result.GetValue(Color) ?? configColor);
        }
        catch (FillException)
        {
            return Cli.ColorMode.Auto;
        }
    }

    public FillOptions Resolve(ParseResult result, UserConfig config)
    {
        Terminal.ParseColorMode(result.GetValue(Color) ?? config.Color);

        string? culture = result.GetValue(Culture) ?? config.Culture;
        return new FillOptions
        {
            Dialect = Names.ParseDialect(result.GetValue(Dialect) ?? config.Dialect ?? "mssql"),
            From = Names.ParseFormat(result.GetValue(From) ?? config.From ?? "auto"),
            Culture = culture is null ? null : UserConfig.ParseCulture(culture),
            Lenient = Flag(result, Lenient, config.Lenient),
            Declare = Flag(result, Declare, config.Declare),
            Reformat = Flag(result, Reformat, config.Reformat),
        };
    }

    /// <summary>A flag given on the command line wins; otherwise the setting; otherwise off.</summary>
    public static bool Flag(ParseResult result, Option<bool> option, bool? configured) =>
        result.GetResult(option) is not null ? result.GetValue(option) : configured ?? false;
}
