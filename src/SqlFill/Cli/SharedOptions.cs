using System.CommandLine;
using SqlFill.Core;
using SqlFill.Dialects;

namespace SqlFill.Cli;

/// <summary>
/// Options that control how values are read and written, shared by all commands.
/// Defaults come from the user settings. One instance belongs to one command tree.
/// </summary>
public sealed class SharedOptions
{
    private readonly IDialectCatalog _dialects;
    private readonly IInputFormats _formats;
    private readonly ICultures _cultures;
    private readonly ITerminals _terminals;

    public SharedOptions(IDialectCatalog dialects, IInputFormats formats, ICultures cultures, ITerminals terminals)
    {
        _dialects = dialects;
        _formats = formats;
        _cultures = cultures;
        _terminals = terminals;

        Dialect = new Option<string?>("--dialect", "-d")
        {
            Description = $"Database the SQL is for: {string.Join(", ", dialects.All.Select(d => d.Name))}. Default: {dialects.Default.Name}.",
            Recursive = true,
        };

        From = new Option<string?>("--from", "-f")
        {
            Description = $"Kind of log: {string.Join(", ", formats.Names)}. Default: auto.",
            Recursive = true,
        };
    }

    public Option<string?> Dialect { get; }

    public Option<string?> From { get; }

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

    /// <summary>The terminal for the colour setting; falls back to automatic when the setting cannot be read.</summary>
    public Terminal Terminal(ParseResult result, string? configColor)
    {
        ColorMode mode;
        try
        {
            mode = _terminals.ModeNamed(result.GetValue(Color) ?? configColor);
        }
        catch (FillException)
        {
            mode = ColorMode.Auto;
        }

        return _terminals.For(mode);
    }

    public FillOptions Resolve(ParseResult result, UserConfig config)
    {
        _terminals.ModeNamed(result.GetValue(Color) ?? config.Color);

        string? culture = result.GetValue(Culture) ?? config.Culture;
        return new FillOptions
        {
            Dialect = _dialects.Named(result.GetValue(Dialect) ?? config.Dialect ?? _dialects.Default.Name),
            From = _formats.Named(result.GetValue(From) ?? config.From ?? "auto"),
            Culture = culture is null ? null : _cultures.Named(culture),
            Lenient = Flag(result, Lenient, config.Lenient),
            Declare = Flag(result, Declare, config.Declare),
            Reformat = Flag(result, Reformat, config.Reformat),
        };
    }

    /// <summary>A flag given on the command line wins; otherwise the setting; otherwise off.</summary>
    private static bool Flag(ParseResult result, Option<bool> option, bool? configured) =>
        result.GetResult(option) is not null ? result.GetValue(option) : configured ?? false;
}
