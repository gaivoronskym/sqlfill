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
        services.AddSingleton<ISqlDialectProvider, SqlDialectProvider>();

        // Text helpers used by the parsers.
        services.AddSingleton<ILogRecordSplitter, LogRecordSplitter>();
        services.AddSingleton<ISqlTextCleaner, SqlTextCleaner>();
        services.AddSingleton<ISqlListSplitter, SqlListSplitter>();
        services.AddSingleton<IDbTypeResolver, DbTypeResolver>();

        // One parser per log format. To support another ORM, add its class here.
        services.AddLogParser<NHibernateLogParser>(readsParameterLists: true);
        services.AddLogParser<EfCoreLogParser>(readsParameterLists: true);
        services.AddLogParser<SpExecuteSqlLogParser>(readsParameterLists: false);
        services.AddSingleton<IParameterListParser, LiteralParamsParser>();
        services.AddSingleton<ILogReader, LogReader>();
        services.AddSingleton<IParameterListReader, ParameterListReader>();
        services.AddSingleton<IInputFormatParser, InputFormatParser>();

        // Filling.
        services.AddSingleton<ISqlLexer, SqlLexer>();
        services.AddSingleton<ILiteralFormatter, LiteralFormatter>();
        services.AddSingleton<IParameterReplacer, ParameterReplacer>();
        services.AddSingleton<ISqlFiller, SqlFiller>();

        // Output. Formatters are tried in this order; the basic layout is the fallback for everything.
        services.AddSingleton<ISqlFormatter, ScriptDomSqlFormatter>();
        services.AddSingleton<BasicSqlFormatter>();
        services.AddSingleton<ISqlReformatter, SqlReformatter>();
        services.AddSingleton<ISqlKeywords, SqlKeywords>();
        services.AddSingleton<ISqlHighlighter, AnsiSqlHighlighter>();

        return services;
    }

    /// <summary>The command-line interface: terminal, clipboard, settings, --exec, watch and the commands.</summary>
    public static IServiceCollection AddSqlFillCli(this IServiceCollection services)
    {
        services.AddSingleton<ITerminalFactory, TerminalFactory>();
        services.AddSingleton<ICultureResolver, CultureResolver>();
        services.AddSingleton<IUserConfigStore, UserConfigStore>();
        services.AddSingleton<IClipboard, SystemClipboard>();
        services.AddSingleton<IResultRenderer, ConsoleResultRenderer>();
        services.AddSingleton<IQueryRunner, QueryRunner>();
        services.AddSingleton<IChangingSqlDetector, ChangingSqlDetector>();
        services.AddSingleton<ILogFollower, LogFollower>();
        services.AddSingleton<InteractiveSession>();

        // Commands hold their own option objects, so each command tree gets new instances.
        services.AddTransient<SharedOptions>();
        services.AddTransient<FillCommand>();
        services.AddTransient<ISubcommand, WatchCommand>();
        services.AddTransient<ISubcommand, ConfigCommand>();
        services.AddTransient<CliApp>();

        return services;
    }

    /// <summary>Registers one parser instance as an <see cref="ILogParser"/> and, if it reads them, an <see cref="IParameterListParser"/>.</summary>
    public static IServiceCollection AddLogParser<TParser>(this IServiceCollection services, bool readsParameterLists)
        where TParser : class, ILogParser
    {
        services.AddSingleton<TParser>();
        services.AddSingleton<ILogParser>(provider => provider.GetRequiredService<TParser>());
        if (readsParameterLists)
        {
            services.AddSingleton(provider => (IParameterListParser)provider.GetRequiredService<TParser>());
        }

        return services;
    }
}
