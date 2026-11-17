using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>Finds the queries in pasted log text, whichever supported log it comes from.</summary>
public static class InputReader
{
    public const string NotRecognised =
        "Could not find a query with parameters in the input. SqlFill reads NHibernate logs ('... [Type: Int32 (0:0:0)]'), " +
        "EF Core logs ('[Parameters=[...]]') and 'exec sp_executesql' calls. To fill your own SQL, use --sql with --params.";

    /// <summary>The format of a record, or null when it holds no query SqlFill can read.</summary>
    public static InputFormat? Detect(string text)
    {
        if (EfCoreParser.LooksLike(text)) return InputFormat.EfCore;
        if (SpExecuteSqlParser.LooksLike(text)) return InputFormat.SpExecuteSql;
        if (NHibernateParser.LooksLike(text)) return InputFormat.NHibernate;
        return null;
    }

    public static List<ParsedQuery> ParseRecord(string record, InputFormat format) => format switch
    {
        InputFormat.NHibernate => NHibernateParser.ParseRecord(record),
        InputFormat.EfCore => EfCoreParser.ParseRecord(record),
        InputFormat.SpExecuteSql => SpExecuteSqlParser.ParseRecord(record),
        InputFormat.Params => throw new FillException("'--from params' needs the SQL too: use --sql with --params."),
        _ => throw new FillException(NotRecognised),
    };

    /// <summary>
    /// Reads every query in the text. Records that hold no query (other log lines) are skipped.
    /// When nothing can be read, the first error is reported.
    /// </summary>
    public static List<ParsedQuery> ParseAll(string text, InputFormat from)
    {
        var records = LogText.SplitRecords(text);
        var queries = new List<ParsedQuery>();
        FillException? firstError = null;

        foreach (var record in records)
        {
            var detected = Detect(record);
            InputFormat? format = from == InputFormat.Auto ? detected : (detected is not null || records.Count == 1 ? from : null);
            if (format is null) continue;

            try
            {
                queries.AddRange(ParseRecord(record, format.Value));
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
}
