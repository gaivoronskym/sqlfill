using System.Runtime.InteropServices;
using SqlFill.Core;
using Spectre.Console;

namespace SqlFill.Cli;

public enum ColorMode
{
    Auto,
    Always,
    Never,
}

/// <summary>
/// Standard output and standard error, styled when they are a terminal and plain when they are piped or
/// redirected, so scripts always get clean SQL on standard output.
/// </summary>
public sealed class Terminal
{
    public Terminal(ColorMode mode)
    {
        StdoutIsTerminal = !Console.IsOutputRedirected;
        StderrIsTerminal = !Console.IsErrorRedirected;
        StdinIsTerminal = !Console.IsInputRedirected;

        bool noColor = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"))
            || Environment.GetEnvironmentVariable("TERM") == "dumb";

        ColorOut = mode == ColorMode.Always || (mode == ColorMode.Auto && StdoutIsTerminal && !noColor);
        ColorErr = mode == ColorMode.Always || (mode == ColorMode.Auto && StderrIsTerminal && !noColor);

        if (ColorOut || ColorErr) EnableWindowsAnsi();

        Out = Create(Console.Out, ColorOut, StdoutIsTerminal);
        Err = Create(Console.Error, ColorErr, StderrIsTerminal);
    }

    public bool StdoutIsTerminal { get; }

    public bool StderrIsTerminal { get; }

    public bool StdinIsTerminal { get; }

    public bool ColorOut { get; }

    public bool ColorErr { get; }

    /// <summary>Styled writer for standard output.</summary>
    public IAnsiConsole Out { get; }

    /// <summary>Styled writer for standard error (messages, warnings, errors).</summary>
    public IAnsiConsole Err { get; }

    public static ColorMode ParseColorMode(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        null or "" or "auto" => ColorMode.Auto,
        "always" or "yes" or "on" => ColorMode.Always,
        "never" or "no" or "off" => ColorMode.Never,
        _ => throw new FillException($"Unknown colour setting '{text}'. Use auto, always or never."),
    };

    public void Warning(string message) =>
        Err.MarkupLine($"[yellow]⚠ {Markup.Escape(message)}[/]");

    public void Error(string message) =>
        Err.MarkupLine($"[red bold]✖[/] [red]{Markup.Escape(message)}[/]");

    public void Success(string message) =>
        Err.MarkupLine($"[green]✔[/] {Markup.Escape(message)}");

    public void Note(string message) =>
        Err.MarkupLine($"[grey]{Markup.Escape(message)}[/]");

    private static IAnsiConsole Create(TextWriter writer, bool color, bool isTerminal)
    {
        var console = AnsiConsole.Create(new AnsiConsoleSettings
        {
            Ansi = color ? AnsiSupport.Yes : AnsiSupport.No,
            ColorSystem = color ? ColorSystemSupport.Detect : ColorSystemSupport.NoColors,
            Interactive = isTerminal ? InteractionSupport.Yes : InteractionSupport.No,
            Out = new AnsiConsoleOutput(writer),
        });

        // When redirected there is no real width; do not wrap messages at 80 columns.
        if (!isTerminal) console.Profile.Width = 4096;
        return console;
    }

    private static void EnableWindowsAnsi()
    {
        if (!OperatingSystem.IsWindows()) return;

        foreach (int handleId in new[] { StdOutputHandle, StdErrorHandle })
        {
            var handle = GetStdHandle(handleId);
            if (GetConsoleMode(handle, out uint mode))
            {
                SetConsoleMode(handle, mode | EnableVirtualTerminalProcessing);
            }
        }
    }

    private const int StdOutputHandle = -11;
    private const int StdErrorHandle = -12;
    private const uint EnableVirtualTerminalProcessing = 0x0004;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(int nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetConsoleMode(IntPtr hConsoleHandle, out uint lpMode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleMode(IntPtr hConsoleHandle, uint dwMode);
}
