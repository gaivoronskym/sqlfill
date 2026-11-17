using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// The registered log formats. Splits pasted text into log records and takes the queries from each record
/// with the format that matches it. Records no format matches (other log lines) are skipped.
/// </summary>
public sealed class KnownLogFormats(IEnumerable<ILogFormat> formats, ILogRecords logRecords) : ILogFormats
{
    public const string NotRecognised =
        "Could not find a query with parameters in the input. SqlFill reads NHibernate logs ('... [Type: Int32 (0:0:0)]'), " +
        "EF Core logs ('[Parameters=[...]]') and 'exec sp_executesql' calls. To fill your own SQL, use --sql with --params.";

    private readonly IReadOnlyList<ILogFormat> _formats = formats.ToList();

    public ILogFormat? Matching(string text) => _formats.FirstOrDefault(f => f.Matches(text));

    public IReadOnlyList<ParsedQuery> Queries(string text, InputFormat from)
    {
        var records = logRecords.Of(text);
        var queries = new List<ParsedQuery>();
        FillException? firstError = null;

        foreach (var record in records)
        {
            var matching = Matching(record);

            // With --from, the chosen format reads every record that holds a query (or the only record).
            ILogFormat? format = from == InputFormat.Auto
                ? matching
                : matching is not null || records.Count == 1 ? Chosen(from) : null;
            if (format is null) continue;

            try
            {
                queries.AddRange(format.Queries(record));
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

    /// <summary>The format chosen with <c>--from</c>.</summary>
    private ILogFormat Chosen(InputFormat from)
    {
        if (from == InputFormat.Params)
            throw new FillException("'--from params' needs the SQL too: use --sql with --params.");

        return _formats.FirstOrDefault(f => f.Format == from) ?? throw new FillException(NotRecognised);
    }
}
