using System.CommandLine;
using SqlFill.Core;
using Spectre.Console;

namespace SqlFill.Cli;

/// <summary><c>sqlfill config</c>: show and change the per-user defaults.</summary>
public static class ConfigCommand
{
    public static Command Build()
    {
        var config = new Command("config", "Show or change your default settings (used when an option is not given).");

        var show = new Command("show", "Show the current settings.");
        show.SetAction(_ => Guard(term =>
        {
            var settings = UserConfig.Load();
            if (term.StdoutIsTerminal)
            {
                var table = new Table().Border(TableBorder.Rounded).BorderColor(Color.Grey)
                    .AddColumn("[bold]Setting[/]").AddColumn("[bold]Value[/]");
                foreach (var (key, value) in settings.Entries())
                    table.AddRow(key, value is null ? "[grey](not set)[/]" : Markup.Escape(value));
                term.Out.Write(table);
                term.Out.MarkupLine($"[grey]{Markup.Escape(UserConfig.FilePath)}[/]");
            }
            else
            {
                foreach (var (key, value) in settings.Entries()) Console.Out.WriteLine($"{key}={value}");
            }
        }));

        var key = new Argument<string>("key") { Description = $"One of: {string.Join(", ", UserConfig.Keys)}." };
        var value = new Argument<string>("value") { Description = "The new value." };
        var set = new Command("set", "Change a setting, e.g. 'sqlfill config set dialect postgres'.") { key, value };
        set.SetAction(result => Guard(term =>
        {
            var settings = UserConfig.Load();
            settings.Set(result.GetValue(key)!, result.GetValue(value));
            settings.Save();
            term.Success($"{result.GetValue(key)} = {settings.Entries().First(e => e.Key == result.GetValue(key)!.ToLowerInvariant()).Value}");
        }));

        var unsetKey = new Argument<string>("key") { Description = $"One of: {string.Join(", ", UserConfig.Keys)}." };
        var unset = new Command("unset", "Remove a setting so the built-in default applies.") { unsetKey };
        unset.SetAction(result => Guard(term =>
        {
            var settings = UserConfig.Load();
            settings.Set(result.GetValue(unsetKey)!, null);
            settings.Save();
            term.Success($"{result.GetValue(unsetKey)} removed.");
        }));

        var reset = new Command("reset", "Remove all settings.");
        reset.SetAction(_ => Guard(term =>
        {
            if (File.Exists(UserConfig.FilePath)) File.Delete(UserConfig.FilePath);
            term.Success("All settings removed.");
        }));

        var path = new Command("path", "Print where the settings file is.");
        path.SetAction(_ => Guard(_ => Console.Out.WriteLine(UserConfig.FilePath)));

        foreach (var sub in new[] { show, set, unset, reset, path }) config.Subcommands.Add(sub);
        return config;
    }

    private static int Guard(Action<Terminal> action)
    {
        var term = new Terminal(ColorMode.Auto);
        try
        {
            action(term);
            return 0;
        }
        catch (Exception ex) when (ex is FillException or IOException or UnauthorizedAccessException)
        {
            term.Error(ex.Message);
            return 1;
        }
    }
}
