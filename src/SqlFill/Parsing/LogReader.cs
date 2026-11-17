using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Splits pasted text into log records and hands each one to the registered parser that recognises it.
/// Records no parser recognises (other log lines) are skipped.
/// </summary>
public sealed class LogReader(IEnumerable<ILogParser> parsers, ILogRecordSplitter splitter) : ILogReader
{
    public const string NotRecognised =
        "Could not find a query with parameters in the input. SqlFill reads NHibernate logs ('... [Type: Int32 (0:0:0)]'), " +
        "EF Core logs ('[Parameters=[...]]') and 'exec sp_executesql' calls. To fill your own SQL, use --sql with --params.";

    private readonly IReadOnlyList<ILogParser> _parsers = parsers.ToList();

    public ILogParser? Detect(string text) => _parsers.FirstOrDefault(p => p.CanParse(text));

    public IReadOnlyList<ParsedQuery> ReadAll(string text, InputFormat from)
    {
        var records = splitter.Split(text);
        var queries = new List<ParsedQuery>();
        FillException? firstError = null;

        foreach (var record in records)
        {
            var detected = Detect(record);

            // With --from, the chosen parser reads every record that holds a query (or the only record).
            ILogParser? parser = from == InputFormat.Auto
                ? detected
                : detected is not null || records.Count == 1 ? Get(from) : null;
            if (parser is null) continue;

            try
            {
                queries.AddRange(parser.ParseQueries(record));
            }
            catch (FillException ex)
            {
                if (records.Count == 1) throw;
                firstError ??= ex;
            }
        }

        if (queries.Count == 0) throw firstError ?? new FillException(NotRecognised);
        return queries;
    }

    private ILogParser Get(InputFormat format)
    {
        if (format == InputFormat.Params)
            throw new FillException("'--from params' needs the SQL too: use --sql with --params.");

        return _parsers.FirstOrDefault(p => p.Format == format) ?? throw new FillException(NotRecognised);
    }
}
