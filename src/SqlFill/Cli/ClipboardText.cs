using SqlFill.Core;
using TextCopy;

namespace SqlFill.Cli;

public static class ClipboardText
{
    public static string Read()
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

    public static void Write(string text)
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
