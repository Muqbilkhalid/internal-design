using System.Reflection;

namespace Platform.Persistence;

/// <summary>The embedded schema scripts (<c>Sql/*.sql</c>), in file-name order.</summary>
public static class SqlScripts
{
    private const string Prefix = "Platform.Persistence.Sql.";

    /// <summary>Returns the text of every script, ordered by name (01_, 02_, ...).</summary>
    public static IReadOnlyList<string> InOrder()
    {
        var assembly = typeof(SqlScripts).Assembly;
        return assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)
            .Select(n => Read(assembly, n))
            .ToList();
    }

    private static string Read(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException("Missing embedded script " + name);
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
