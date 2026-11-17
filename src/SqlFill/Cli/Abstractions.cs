using System.CommandLine;
using System.Data.Common;
using System.Globalization;
using SqlFill.Core;
using SqlFill.Dialects;

namespace SqlFill.Cli;

/// <summary>The system clipboard (<c>--clip</c>, <c>--copy</c>).</summary>
public interface IClipboard
{
    string Read();

    void Write(string text);
}

/// <summary>Connects to a database and runs SQL (<c>--exec</c>).</summary>
public interface IQueryRunner
{
    /// <summary>The connection string, or the value of <c>env:NAME</c>.</summary>
    string ResolveConnectionString(string value);

    /// <summary>"server / database" for messages; never the password.</summary>
    string Describe(string connectionString);

    DbConnection Connect(ISqlDialect dialect, string connectionString);

    RunResult Run(DbConnection connection, string sql, int maxRows, int timeoutSeconds);
}

/// <summary>Finds SQL that can change data, so <c>--exec</c> can ask first.</summary>
public interface IChangingSqlDetector
{
    /// <summary>The first keyword that can change data or the database, or null for read-only SQL.</summary>
    string? FindChangingKeyword(string sql, ISqlDialect dialect);
}

/// <summary>Reads, checks and writes the per-user settings file.</summary>
public interface IUserConfigStore
{
    IReadOnlyList<string> Keys { get; }

    string FilePath { get; }

    UserConfig Load();

    void Save(UserConfig config);

    void Reset();

    /// <summary>Checks a value and stores it in <paramref name="config"/>; a null value removes the setting.</summary>
    void Set(UserConfig config, string key, string? value);
}

/// <summary>Reads culture names given with <c>--culture</c>.</summary>
public interface ICultureResolver
{
    CultureInfo Get(string name);
}

/// <summary>Creates the <see cref="Terminal"/> for a colour setting.</summary>
public interface ITerminalFactory
{
    ColorMode ParseColorMode(string? text);

    Terminal Create(ColorMode mode);
}

/// <summary>Writes results: styled on a terminal, plain when piped.</summary>
public interface IResultRenderer
{
    /// <summary>All queries as one plain text, ready to run.</summary>
    string PlainSql(IReadOnlyList<FilledQuery> queries);

    void Sql(Terminal term, IReadOnlyList<FilledQuery> queries, ISqlDialect dialect);

    void Warnings(Terminal term, IReadOnlyList<FilledQuery> queries);

    void DryRun(Terminal term, IReadOnlyList<FilledQuery> queries);

    void Results(Terminal term, RunResult result, string? title);
}

/// <summary>Follows a growing log file and hands over complete records (<c>watch</c>).</summary>
public interface ILogFollower
{
    Task FollowAsync(string path, bool fromStart, Action<string> onRecord, CancellationToken cancellation);
}

/// <summary>A command under <c>sqlfill</c>, such as <c>watch</c> or <c>config</c>. Register one to add a command.</summary>
public interface ISubcommand
{
    Command Build(SharedOptions shared);
}
