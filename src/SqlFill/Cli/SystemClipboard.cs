using SqlFill.Core;
using TextCopy;

namespace SqlFill.Cli;

/// <summary>The system clipboard, through TextCopy (Windows, macOS; Linux needs xsel or wl-clipboard).</summary>
public sealed class SystemClipboard : IClipboard
{
    public string Read()
    {
        try
        {
            return ClipboardService.GetText() ?? "";
        }
        catch (Exception ex)
        {
            throw new FillException($"Could not read the clipboard: {ex.Message}{LinuxHint()}");
        }
    }

    public void Write(string text)
    {
        try
        {
            ClipboardService.SetText(text);
        }
        catch (Exception ex)
        {
            throw new FillException($"Could not copy to the clipboard: {ex.Message}{LinuxHint()}");
        }
    }

    private static string LinuxHint() =>
        OperatingSystem.IsLinux() ? " On Linux, install xsel or wl-clipboard." : "";
}
