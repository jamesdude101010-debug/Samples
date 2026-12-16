using System.Text.RegularExpressions;

namespace SwiftFetch.App.Core.Settings;

public static class Wildcard
{
    /// <summary>Case-insensitive match of a pattern with * (any run) and ? (one char).</summary>
    public static bool IsMatch(string pattern, string text) =>
        Regex.IsMatch(text, "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}

/// <summary>Decides whether a download seen by the browser integration / clipboard monitor should start automatically (File types tab).</summary>
public static class CaptureFilter
{
    private static string[] Tokens(string s) => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    public static bool IsExcludedSite(Uri url, AppSettings s) =>
        Tokens(s.ExcludedSites).Any(p => Wildcard.IsMatch(p, url.Host));

    public static bool IsExcludedAddress(Uri url, AppSettings s) =>
        s.ExcludedAddresses.Any(p => Wildcard.IsMatch(p, url.AbsoluteUri));

    public static bool IsAutoStartType(string fileName, AppSettings s)
    {
        var ext = Path.GetExtension(fileName).TrimStart('.');
        return ext.Length > 0 && Tokens(s.AutoStartFileTypes).Any(p => Wildcard.IsMatch(p, ext));
    }

    public static bool ShouldAutoStart(Uri url, string? fileName, AppSettings s)
    {
        if (url.Scheme is not ("http" or "https")) return false;
        if (IsExcludedSite(url, s) || IsExcludedAddress(url, s)) return false;
        var name = fileName ?? Uri.UnescapeDataString(url.AbsolutePath.Split('/').Last());
        return IsAutoStartType(name, s);
    }
}
