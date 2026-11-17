using System.Text.Json;
using System.Text.Json.Serialization;
using SqlFill.Core;
using SqlFill.Dialects;

namespace SqlFill.Cli;

/// <summary>
/// Stores the settings in <c>%APPDATA%\sqlfill\config.json</c> (Windows) or <c>~/.config/sqlfill/config.json</c>.
/// <c>SQLFILL_CONFIG</c> can point to another file.
/// </summary>
public sealed class UserConfigStore(
    ISqlDialectProvider dialects,
    IInputFormatParser formats,
    ICultureResolver cultures,
    ITerminalFactory terminals) : IUserConfigStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public IReadOnlyList<string> Keys { get; } = ["dialect", "from", "culture", "lenient", "declare", "reformat", "color"];

    public string FilePath =>
        Environment.GetEnvironmentVariable("SQLFILL_CONFIG") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "sqlfill", "config.json");

    public UserConfig Load()
    {
        string path = FilePath;
        if (!File.Exists(path)) return new UserConfig();

        try
        {
            return JsonSerializer.Deserialize<UserConfig>(File.ReadAllText(path), JsonOptions) ?? new UserConfig();
        }
        catch (JsonException ex)
        {
            throw new FillException($"Could not read the settings file {path}: {ex.Message} Fix it, or remove it with 'sqlfill config reset'.");
        }
    }

    public void Save(UserConfig config)
    {
        string path = FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(config, JsonOptions));
    }

    public void Reset()
    {
        if (File.Exists(FilePath)) File.Delete(FilePath);
    }

    public void Set(UserConfig config, string key, string? value)
    {
        switch (key.Trim().ToLowerInvariant())
        {
            case "dialect":
                config.Dialect = value is null ? null : dialects.Get(value).Name;
                break;
            case "from":
                config.From = value is null ? null : formats.NameOf(formats.Parse(value));
                break;
            case "culture":
                config.Culture = value is null ? null : cultures.Get(value).Name;
                break;
            case "lenient":
                config.Lenient = value is null ? null : ParseBool(key, value);
                break;
            case "declare":
                config.Declare = value is null ? null : ParseBool(key, value);
                break;
            case "reformat":
                config.Reformat = value is null ? null : ParseBool(key, value);
                break;
            case "color":
                config.Color = value is null ? null : terminals.ParseColorMode(value).ToString().ToLowerInvariant();
                break;
            default:
                throw new FillException($"Unknown setting '{key}'. Settings: {string.Join(", ", Keys)}.");
        }
    }

    private static bool ParseBool(string key, string value) => value.Trim().ToLowerInvariant() switch
    {
        "true" or "yes" or "on" or "1" => true,
        "false" or "no" or "off" or "0" => false,
        _ => throw new FillException($"'{key}' must be true or false."),
    };
}
