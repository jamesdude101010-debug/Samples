namespace PocketPDF.Core.Documents;

public static class PathRules
{
    /// <summary>Windows paths are case-insensitive.</summary>
    public static StringComparer Comparer { get; } =
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;

    public static bool Same(string a, string b) => Comparer.Equals(a, b);
}
