using System.Data;

namespace SqlFill.Parsing;

public sealed class DbTypeResolver : IDbTypeResolver
{
    public DbType? Resolve(string typeName)
    {
        string name = typeName.Trim();
        int dot = name.LastIndexOf('.');
        if (dot >= 0) name = name[(dot + 1)..];

        // Enum.TryParse also accepts numbers ("5"); those are not type names.
        return !int.TryParse(name, out _) && Enum.TryParse<DbType>(name, ignoreCase: true, out var type) ? type : null;
    }
}
