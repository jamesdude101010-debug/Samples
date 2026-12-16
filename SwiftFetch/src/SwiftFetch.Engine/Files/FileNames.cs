using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;

namespace SwiftFetch.Engine.Http;

/// <summary>File-name derivation, sanitising and de-duplication.</summary>
public static partial class FileNames
{
    private static readonly HashSet<string> ReservedDeviceNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON","PRN","AUX","NUL","COM1","COM2","COM3","COM4","COM5","COM6","COM7","COM8","COM9",
        "LPT1","LPT2","LPT3","LPT4","LPT5","LPT6","LPT7","LPT8","LPT9"
    };

    public const int MaxNameLength = 200; // UTF-16 chars; well under the 255 limit so ".sfpart" suffixes still fit.

    [GeneratedRegex("filename\\*\\s*=\\s*(?<cs>[^']*)'[^']*'(?<v>[^;]+)", RegexOptions.IgnoreCase)]
    private static partial Regex ExtFilename();
    [GeneratedRegex("filename\\s*=\\s*(\"(?<q>(?:[^\"\\\\]|\\\\.)*)\"|(?<u>[^;]+))", RegexOptions.IgnoreCase)]
    private static partial Regex PlainFilename();

    public static string? FromContentDisposition(HttpResponseMessage m)
    {
        if (!m.Content.Headers.NonValidated.TryGetValues("Content-Disposition", out var values)) return null;
        return ParseContentDisposition(values.ToString());
    }

    public static string? ParseContentDisposition(string? header)
    {
        if (string.IsNullOrWhiteSpace(header)) return null;
        var ext = ExtFilename().Match(header);
        if (ext.Success)
        {
            try
            {
                var enc = ext.Groups["cs"].Value.Trim().ToLowerInvariant() switch
                {
                    "iso-8859-1" or "latin1" => Encoding.Latin1,
                    _ => Encoding.UTF8
                };
                var bytes = PercentDecodeToBytes(ext.Groups["v"].Value.Trim());
                var name = enc.GetString(bytes);
                if (!string.IsNullOrWhiteSpace(name)) return LastSegment(name);
            }
            catch (ArgumentException) { }
        }
        var plain = PlainFilename().Match(header);
        if (plain.Success)
        {
            var v = plain.Groups["q"].Success ? Regex.Unescape(plain.Groups["q"].Value) : plain.Groups["u"].Value.Trim();
            v = DecodeRfc2047(v);
            if (!string.IsNullOrWhiteSpace(v)) return LastSegment(v);
        }
        return null;
    }

    private static string DecodeRfc2047(string v)
    {
        var m = Regex.Match(v, @"^=\?(?<cs>[^?]+)\?(?<e>[BbQq])\?(?<t>[^?]*)\?=$");
        if (!m.Success) return v;
        try
        {
            var enc = Encoding.GetEncoding(m.Groups["cs"].Value);
            var bytes = m.Groups["e"].Value.ToUpperInvariant() == "B"
                ? Convert.FromBase64String(m.Groups["t"].Value)
                : PercentDecodeToBytes(m.Groups["t"].Value.Replace('_', ' ').Replace('=', '%'));
            return enc.GetString(bytes);
        }
        catch (Exception) { return v; }
    }

    private static byte[] PercentDecodeToBytes(string s)
    {
        var out_ = new List<byte>(s.Length);
        for (int i = 0; i < s.Length; i++)
        {
            if (s[i] == '%' && i + 2 < s.Length + 0 && Uri.IsHexDigit(s[i + 1]) && Uri.IsHexDigit(s[i + 2]))
            { out_.Add(Convert.ToByte(s.Substring(i + 1, 2), 16)); i += 2; }
            else out_.AddRange(Encoding.UTF8.GetBytes(s[i].ToString()));
        }
        return out_.ToArray();
    }

    public static string? FromUri(Uri uri)
    {
        var path = uri.AbsolutePath;
        var seg = path.Substring(path.LastIndexOf('/') + 1);
        if (string.IsNullOrEmpty(seg)) return null;
        try { seg = Uri.UnescapeDataString(seg); } catch (UriFormatException) { }
        return string.IsNullOrWhiteSpace(seg) ? null : seg;
    }

    private static string LastSegment(string name)
    {
        int i = Math.Max(name.LastIndexOf('/'), name.LastIndexOf('\\'));
        return i >= 0 ? name[(i + 1)..] : name;
    }

    /// <summary>Makes a name safe on Windows (and therefore everywhere): no reserved characters, device names or trailing dots/spaces; bounded length.</summary>
    public static string Sanitize(string? name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "download";
        var sb = new StringBuilder(name.Length);
        foreach (var ch in name)
            sb.Append(ch < 32 || "<>:\"/\\|?*".IndexOf(ch) >= 0 ? '_' : ch);
        var s = sb.ToString().Trim().TrimEnd('.', ' ');
        if (s.Length == 0) return "download";

        var stem = Path.GetFileNameWithoutExtension(s);
        if (ReservedDeviceNames.Contains(stem)) s = "_" + s;

        if (s.Length > MaxNameLength)
        {
            var ext = Path.GetExtension(s);
            if (ext.Length > 20) ext = ext[..20];
            var stemPart = Path.GetFileNameWithoutExtension(s);
            int keep = Math.Max(1, MaxNameLength - ext.Length);
            if (stemPart.Length > keep) stemPart = stemPart[..keep];
            // do not cut a surrogate pair in half
            if (stemPart.Length > 0 && char.IsHighSurrogate(stemPart[^1])) stemPart = stemPart[..^1];
            s = stemPart + ext;
        }
        return s;
    }

    /// <summary>Splits "a.tar.gz" into ("a", ".tar.gz") so counters land before the compound extension.</summary>
    public static (string Stem, string Ext) SplitName(string name)
    {
        var ext = Path.GetExtension(name);
        var stem = name[..^ext.Length];
        if (stem.EndsWith(".tar", StringComparison.OrdinalIgnoreCase))
        { ext = ".tar" + ext; stem = stem[..^4]; }
        return (stem, ext);
    }

    /// <summary>First of "name", "name (1)", "name (2)", ... for which <paramref name="isTaken"/> is false.</summary>
    public static string MakeUnique(string directory, string fileName, Func<string, bool> isTaken)
    {
        var first = Path.Combine(directory, fileName);
        if (!isTaken(first)) return first;
        var (stem, ext) = SplitName(fileName);
        for (int i = 1; i < 100_000; i++)
        {
            var candidate = Path.Combine(directory, $"{stem} ({i}){ext}");
            if (!isTaken(candidate)) return candidate;
        }
        throw new IOException("Could not find a free file name");
    }
}
