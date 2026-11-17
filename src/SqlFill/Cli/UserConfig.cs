using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using SqlFill.Core;

namespace SqlFill.Cli;

/// <summary>
/// Per-user defaults, stored in <c>%APPDATA%\sqlfill\config.json</c> (Windows) or <c>~/.config/sqlfill/config.json</c>.
/// Options given on the command line always win. <c>SQLFILL_CONFIG</c> can point to another file.
/// </summary>
public sealed class UserConfig
{
    public static readonly string[] Keys = ["dialect", "from", "culture", "lenient", "declare", "reformat", "color"];

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public string? Dialect { get; set; }

    public string? From { get; set; }

    public string? Culture { get; set; }

    public bool? Lenient { get; set; }

    public bool? Declare { get; set; }

    public bool? Reformat { get; set; }

    public string? Color { get; set; }

    public static string FilePath =>
        Environment.GetEnvironmentVariable("SQLFILL_CONFIG") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "sqlfill", "config.json");

    public static UserConfig Load()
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

    public void Save()
    {
        string path = FilePath;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, JsonOptions));
    }

    public IEnumerable<(string Key, string? Value)> Entries()
    {
        yield return ("dialect", Dialect);
        yield return ("from", From);
        yield return ("culture", Culture);
        yield return ("lenient", Lenient?.ToString().ToLowerInvariant());
        yield return ("declare", Declare?.ToString().ToLowerInvariant());
        yield return ("reformat", Reformat?.ToString().ToLowerInvariant());
        yield return ("color", Color);
    }

    /// <summary>Checks and stores a setting. A null value removes it.</summary>
    public void Set(string key, string? value)
    {
        switch (key.Trim().ToLowerInvariant())
        {
            case "dialect":
                Dialect = value is null ? null : Names.Display(Names.ParseDialect(value));
                break;
            case "from":
                From = value is null ? null : Names.Formats[(int)Names.ParseFormat(value)];
                break;
            case "culture":
                Culture = value is null ? null : ParseCulture(value).Name;
                break;
            case "lenient":
                Lenient = value is null ? null : ParseBool(key, value);
                break;
            case "declare":
                Declare = value is null ? null : ParseBool(key, value);
                break;
            case "reformat":
                Reformat = value is null ? null : ParseBool(key, value);
                break;
            case "color":
                Color = value is null ? null : Terminal.ParseColorMode(value).ToString().ToLowerInvariant();
                break;
            default:
                throw new FillException($"Unknown setting '{key}'. Settings: {string.Join(", ", Keys)}.");
        }
    }

    public static CultureInfo ParseCulture(string name)
    {
        try
        {
            return CultureInfo.GetCultureInfo(name.Trim(), predefinedOnly: true);
        }
        catch (CultureNotFoundException)
        {
            throw new FillException($"Unknown culture '{name}'. Use a name like en-US, de-DE or uk-UA.");
        }
    }

    private static bool ParseBool(string key, string value) => value.Trim().ToLowerInvariant() switch
    {
        "true" or "yes" or "on" or "1" => true,
        "false" or "no" or "off" or "0" => false,
        _ => throw new FillException($"'{key}' must be true or false."),
    };
}
