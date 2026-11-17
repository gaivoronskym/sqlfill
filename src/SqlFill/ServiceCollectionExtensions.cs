using Microsoft.Extensions.DependencyInjection;
using SqlFill.Cli;
using SqlFill.Core;
using SqlFill.Dialects;
using SqlFill.Output;
using SqlFill.Parsing;

namespace SqlFill;

/// <summary>Registers SqlFill's services. The one place where implementations are chosen.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Reading logs, filling values and laying out SQL: everything except the command line.</summary>
    public static IServiceCollection AddSqlFill(this IServiceCollection services)
    {
        // One dialect per database. To support another database, add its class here.
        services.AddSingleton<ISqlDialect, MsSqlDialect>();
        services.AddSingleton<ISqlDialect, PostgresDialect>();
        services.AddSingleton<ISqlDialect, MySqlDialect>();
        services.AddSingleton<ISqlDialect, SqliteDialect>();
        services.AddSingleton<ISqlDialect, OracleDialect>();
        services.AddSingleton<IDialectCatalog, DialectCatalog>();

        // Text helpers used by the log formats.
        services.AddSingleton<ILogRecords, LogRecords>();
        services.AddSingleton<ILogPrefix, LogPrefix>();
        services.AddSingleton<IIndentation, Indentation>();
        services.AddSingleton<ISqlArguments, SqlArguments>();
        services.AddSingleton<IDbTypeNames, DbTypeNames>();

        // One class per log format. To support another ORM, add its class here.
        services.AddLogFormat<NHibernateLog>(readsParameterLists: true);
        services.AddLogFormat<EfCoreLog>(readsParameterLists: true);
        services.AddLogFormat<SpExecuteSqlCall>(readsParameterLists: false);
        services.AddSingleton<IParameterNotation, SqlLiteralNotation>();
        services.AddSingleton<ILogFormats, KnownLogFormats>();
        services.AddSingleton<IParameterNotations, KnownParameterNotations>();
        services.AddSingleton<IInputFormats, InputFormats>();

        // Filling.
        services.AddSingleton<ISqlTokens, SqlTokens>();
        services.AddSingleton<ISqlLiterals, SqlLiterals>();
        services.AddSingleton<IPlaceholders, Placeholders>();
        services.AddSingleton<IFilledQueries, FilledQueries>();

        // Output. Layouts are tried in this order; the basic layout is the fallback for everything.
        services.AddSingleton<ISqlLayout, ScriptDomLayout>();
        services.AddSingleton<BasicLayout>();
        services.AddSingleton<ILayouts, PreferredLayout>();
        services.AddSingleton<ISqlKeywords, SqlKeywords>();
        services.AddSingleton<ISqlColours, AnsiColours>();

        return services;
    }

    /// <summary>The command-line interface: terminal, clipboard, settings, --exec, watch and the commands.</summary>
    public static IServiceCollection AddSqlFillCli(this IServiceCollection services)
    {
        services.AddSingleton<ITerminals, Terminals>();
        services.AddSingleton<ICultures, Cultures>();
        services.AddSingleton<IUserConfigStore, UserConfigStore>();
        services.AddSingleton<IClipboard, SystemClipboard>();
        services.AddSingleton<IResultView, ConsoleView>();
        services.AddSingleton<IDatabase, Database>();
        services.AddSingleton<IDataChanges, DataChanges>();
        services.AddSingleton<ILogTail, LogTail>();
        services.AddSingleton<InteractiveSession>();

        // Commands hold their own option objects, so each command tree gets new instances.
        services.AddTransient<SharedOptions>();
        services.AddTransient<FillCommand>();
        services.AddTransient<ISubcommand, WatchCommand>();
        services.AddTransient<ISubcommand, ConfigCommand>();
        services.AddTransient<CliApp>();

        return services;
    }

    /// <summary>Registers one log format instance as an <see cref="ILogFormat"/> and, if it reads them, an <see cref="IParameterNotation"/>.</summary>
    public static IServiceCollection AddLogFormat<TFormat>(this IServiceCollection services, bool readsParameterLists)
        where TFormat : class, ILogFormat
    {
        services.AddSingleton<TFormat>();
        services.AddSingleton<ILogFormat>(provider => provider.GetRequiredService<TFormat>());
        if (readsParameterLists)
        {
            services.AddSingleton(provider => (IParameterNotation)provider.GetRequiredService<TFormat>());
        }

        return services;
    }
}
