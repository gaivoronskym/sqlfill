using SqlFill.Core;

namespace SqlFill.Cli;

public sealed class TerminalFactory : ITerminalFactory
{
    public ColorMode ParseColorMode(string? text) => text?.Trim().ToLowerInvariant() switch
    {
        null or "" or "auto" => ColorMode.Auto,
        "always" or "yes" or "on" => ColorMode.Always,
        "never" or "no" or "off" => ColorMode.Never,
        _ => throw new FillException($"Unknown colour setting '{text}'. Use auto, always or never."),
    };

    public Terminal Create(ColorMode mode) => new(mode);
}
