using System.Globalization;

namespace SwiftFetch.App.Core.Formatting;

/// <summary>
/// Text formats observed in the reference screenshots (IDM 6.43): list "208.35  MB", dialog "208.355  MB",
/// "1.842  MB ( 0.88 % )", "1.140  MB/sec", "3 min 1 sec". The value/unit gap is two spaces in the reference rendering.
/// Formats for cases the screenshots do not show (bytes, hours, GB …) are marked UNVERIFIED and follow the same pattern.
/// </summary>
public static class UiFormat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly string[] Units = { "KB", "MB", "GB", "TB" };

    /// <summary>Negative = unknown size → empty text.</summary>
    public static string Size(long bytes, int decimals = 2)
    {
        if (bytes < 0) return "";
        if (bytes < 1024) return $"{bytes}  Bytes";                       // UNVERIFIED
        double v = bytes; int i = -1;
        while (v >= 1024 && i < Units.Length - 1) { v /= 1024; i++; }
        return v.ToString("F" + decimals, Inv) + "  " + Units[i];
    }

    public static string Rate(double bytesPerSecond)
    {
        if (bytesPerSecond <= 0) return "";
        double v = bytesPerSecond / 1024; string unit = "KB/sec";
        if (v >= 1024) { v /= 1024; unit = "MB/sec"; }
        return v.ToString("F3", Inv) + "  " + unit;
    }

    public static string TimeLeft(TimeSpan? t)
    {
        if (t is null) return "";
        long s = (long)Math.Round(t.Value.TotalSeconds);
        if (s < 60) return $"{s} sec";
        if (s < 3600) return $"{s / 60} min {s % 60} sec";
        return $"{s / 3600} hour {(s % 3600) / 60} min";                  // UNVERIFIED wording for >= 1 h
    }

    /// <summary>"1.842  MB ( 0.88 % )"</summary>
    public static string DownloadedWithPercent(long done, long total) =>
        total > 0 ? $"{Size(done, 3)} ( {Pct(done, total):F2} % )".Replace(",", ".") : Size(done, 3);

    public static double Pct(long done, long total) => total > 0 ? Math.Min(100.0, done * 100.0 / total) : 0;

    /// <summary>List "Status" cell while partially downloaded (UNVERIFIED: IDM shows a percentage there).</summary>
    public static string ListPercent(long done, long total) =>
        total > 0 ? Pct(done, total).ToString("F2", Inv) + "%" : "";

    /// <summary>Progress window title: "4% name.exe"; below 1 % only the name (observed at 0.88 %).</summary>
    public static string DialogTitle(string fileName, long done, long total)
    {
        int whole = (int)Math.Floor(Pct(done, total));
        return whole >= 1 ? $"{whole}% {fileName}" : fileName;
    }
}
