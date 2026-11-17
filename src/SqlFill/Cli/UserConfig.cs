namespace SqlFill.Cli;

/// <summary>
/// Per-user defaults. Options given on the command line always win.
/// Read and written by <see cref="IUserConfigStore"/>.
/// </summary>
public sealed class UserConfig
{
    public string? Dialect { get; set; }

    public string? From { get; set; }

    public string? Culture { get; set; }

    public bool? Lenient { get; set; }

    public bool? Declare { get; set; }

    public bool? Reformat { get; set; }

    public string? Color { get; set; }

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
}
