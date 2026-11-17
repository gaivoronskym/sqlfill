using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using SqlFill.Core;

namespace SqlFill.Parsing;

/// <summary>
/// Reads NHibernate SQL log entries:
/// <c>SELECT ... WHERE Name = @p0;@p0 = 'John' [Type: String (4000:0:0)], @p1 = 30 [Type: Int32 (0:0:0)]</c>.
/// </summary>
public static partial class NHibernateParser
{
    public const string Source = "NHibernate";

    public static bool LooksLike(string text) => text.Contains("[Type:", StringComparison.OrdinalIgnoreCase);

    /// <summary>Reads one record. Batched records (<c>command 0: ... command 1: ...</c>) give several queries.</summary>
    public static List<ParsedQuery> ParseRecord(string text)
    {
        var commands = BatchCommand().Split(text)
            .Where(LooksLike)
            .ToList();

        if (commands.Count == 0) commands.Add(text);
        return commands.Select(ParseCommand).ToList();
    }

    private static ParsedQuery ParseCommand(string text)
    {
        string trimmed = text.Trim();

        // The SQL ends at a ';' followed by a parameter list that reads cleanly to the end.
        for (int i = trimmed.IndexOf(';'); i >= 0; i = trimmed.IndexOf(';', i + 1))
        {
            string rest = trimmed[(i + 1)..];
            if (!ParameterStart().IsMatch(rest)) continue;
            if (TryParseParameterList(rest, out var parameters, out _))
            {
                return new ParsedQuery(LogText.StripPrefix(trimmed[..i]), parameters, Source);
            }
        }

        // Report the most useful error: try the last candidate list again to get its message.
        int last = trimmed.LastIndexOf(';');
        if (last >= 0 && !TryParseParameterList(trimmed[(last + 1)..], out _, out var error))
        {
            throw new FillException($"Could not read the NHibernate parameter list: {error}");
        }

        throw new FillException(
            "Could not find the NHibernate parameter list. It should follow the SQL after a ';', " +
            "like ';@p0 = 1 [Type: Int32 (0:0:0)]'.");
    }

    /// <summary>Reads a parameter list such as <c>@p0 = 1 [Type: Int32 (0:0:0)], @p1 = 'x' [Type: String (4000:0:0)]</c>.</summary>
    public static List<SqlParameter> ParseParameterList(string text)
    {
        if (!TryParseParameterList(text.Trim().TrimStart(';'), out var parameters, out var error))
            throw new FillException($"Could not read the NHibernate parameter list: {error}");
        return parameters;
    }

    public static bool TryParseParameterList(string text, out List<SqlParameter> parameters, out string error)
    {
        parameters = [];
        error = "";
        int pos = 0;
        int n = text.Length;

        void SkipSpace()
        {
            while (pos < n && char.IsWhiteSpace(text[pos])) pos++;
        }

        while (true)
        {
            SkipSpace();
            if (pos >= n) break;

            var name = ParameterName().Match(text, pos);
            if (!name.Success || name.Index != pos)
            {
                error = $"expected a parameter name at '{Excerpt(text, pos)}'.";
                return false;
            }

            pos += name.Length;
            SkipSpace();
            if (pos >= n || text[pos] != '=')
            {
                error = $"expected '=' after {name.Value}.";
                return false;
            }

            pos++;
            SkipSpace();

            string? value;
            bool quoted = false;

            if (pos < n && text[pos] == '\'')
            {
                // NHibernate does not escape quotes inside values, so the closing quote is
                // the one followed by the [Type: ...] tag.
                int close = -1;
                for (int j = pos + 1; j < n; j++)
                {
                    if (text[j] == '\'' && TypeTag().Match(text, j + 1) is { Success: true } m && m.Index == j + 1)
                    {
                        close = j;
                        break;
                    }
                }

                if (close < 0)
                {
                    error = $"the value of {name.Value} has no closing quote before its [Type: ...] tag.";
                    return false;
                }

                value = text[(pos + 1)..close];
                quoted = true;
                pos = close + 1;
            }
            else
            {
                int tag = text.IndexOf("[Type:", pos, StringComparison.OrdinalIgnoreCase);
                if (tag < 0)
                {
                    error = $"{name.Value} has no [Type: ...] tag.";
                    return false;
                }

                value = text[pos..tag].Trim();
                if (value.Equals("NULL", StringComparison.OrdinalIgnoreCase)) value = null;
                pos = tag;
            }

            var typeTag = TypeTag().Match(text, pos);
            if (!typeTag.Success || typeTag.Index != pos)
            {
                error = $"could not read the [Type: ...] tag of {name.Value}.";
                return false;
            }

            pos += typeTag.Length;

            string typeName = typeTag.Groups["type"].Value;
            var (size, precision, scale) = ReadMeta(typeTag.Groups["meta"].Value);

            parameters.Add(new SqlParameter
            {
                Name = name.Value,
                Value = value,
                WasQuoted = quoted,
                TypeName = typeName,
                DbType = ParseDbType(typeName),
                Size = size,
                Precision = precision,
                Scale = scale,
            });

            SkipSpace();
            if (pos >= n) break;
            if (text[pos] == ',')
            {
                pos++;
                continue;
            }

            error = $"expected ',' after {name.Value} at '{Excerpt(text, pos)}'.";
            return false;
        }

        if (parameters.Count == 0)
        {
            error = "the list is empty.";
            return false;
        }

        return true;
    }

    /// <summary>Maps an NHibernate/ADO.NET type name to <see cref="DbType"/>; null when unknown.</summary>
    public static DbType? ParseDbType(string typeName)
    {
        string name = typeName.Trim();
        int dot = name.LastIndexOf('.');
        if (dot >= 0) name = name[(dot + 1)..];
        return Enum.TryParse<DbType>(name, ignoreCase: true, out var type) && !int.TryParse(name, out _) ? type : null;
    }

    /// <summary>Reads <c>4000:0:0</c> (size:precision:scale) or an older single <c>4000</c>.</summary>
    private static (int? Size, byte? Precision, byte? Scale) ReadMeta(string meta)
    {
        var parts = meta.Split(':', StringSplitOptions.TrimEntries);
        int? size = parts.Length > 0 && int.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : null;
        byte? precision = parts.Length > 1 && byte.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : null;
        byte? scale = parts.Length > 2 && byte.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : null;
        return (size, precision, scale);
    }

    private static string Excerpt(string text, int pos)
    {
        string rest = text[Math.Min(pos, text.Length)..];
        return rest.Length > 30 ? rest[..30] + "..." : rest;
    }

    [GeneratedRegex(@"\bcommand\s+\d+\s*:", RegexOptions.IgnoreCase)]
    private static partial Regex BatchCommand();

    [GeneratedRegex(@"^\s*[@:]?\w+\s*=")]
    private static partial Regex ParameterStart();

    [GeneratedRegex(@"[@:]?\w+")]
    private static partial Regex ParameterName();

    [GeneratedRegex(@"\s*\[Type:\s*(?<type>[\w.]+)\s*(?:\((?<meta>[^)]*)\))?\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex TypeTag();
}
