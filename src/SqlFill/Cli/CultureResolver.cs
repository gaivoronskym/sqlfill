using System.Globalization;
using SqlFill.Core;

namespace SqlFill.Cli;

public sealed class CultureResolver : ICultureResolver
{
    public CultureInfo Get(string name)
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
}
