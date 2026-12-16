using System.Globalization;
using SwiftFetch.App.Core.Formatting;
using SwiftFetch.Engine.Model;

namespace SwiftFetch.App.Core.Rows;

/// <summary>Column order of the main list in the reference: File Name, Q, Size, Status, Time left, Transfer rate, Last Try Date, Description.</summary>
public static class ListColumns
{
    public static readonly IReadOnlyList<(string Header, string FullHeader)> All = new[]
    {
        ("File Name", "File Name"), ("Q", "Queue"), ("Size", "Size"), ("Status", "Status"),
        ("Time left", "Time left"), ("Transfer rate", "Transfer rate"), ("Last Try ...", "Last Try Date"), ("Description", "Description")
    };
}

public sealed record DownloadRowText(string FileName, string Queue, string Size, string Status, string TimeLeft, string Rate, string LastTry, string Description);

public static class RowFormatter
{
    public static DownloadRowText Format(DownloadRecord r, DownloadProgress? p, TimeZoneInfo? tz = null)
    {
        long done = p?.BytesDownloaded ?? r.BytesDownloaded;
        long total = p?.TotalBytes ?? r.TotalSize;
        string status = r.State switch
        {
            DownloadState.Completed => "Complete",                                  // observed
            DownloadState.Downloading => UiFormat.ListPercent(done, total),         // UNVERIFIED
            DownloadState.Connecting => "Connecting...",                            // UNVERIFIED
            DownloadState.Finalizing => "Building file...",                         // UNVERIFIED
            DownloadState.Queued => "Queued",                                       // UNVERIFIED
            DownloadState.Failed => "Error",                                        // UNVERIFIED
            _ => done > 0 ? UiFormat.ListPercent(done, total) : ""                   // paused
        };
        bool running = r.State == DownloadState.Downloading;
        var when = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(r.StartedUtc ?? r.CreatedUtc, DateTimeKind.Utc), tz ?? TimeZoneInfo.Local);
        return new DownloadRowText(
            r.FileName,
            r.QueueId.HasValue ? "Q" : "",
            r.State == DownloadState.Completed ? UiFormat.Size(r.TotalSize >= 0 ? r.TotalSize : done) : UiFormat.Size(total),
            status,
            running ? UiFormat.TimeLeft(p?.Eta) : "",
            running ? UiFormat.Rate(p?.BytesPerSecond ?? 0) : "",
            when.ToString("MMM dd HH:mm:ss", CultureInfo.InvariantCulture),         // UNVERIFIED (reference column is truncated: "Dec 01 0…")
            r.Description ?? "");
    }
}

public readonly record struct SegmentBarCell(double Start, double Width, double Written, bool Active);
public sealed record SegmentRowText(int Number, string Downloaded, string Info);

public sealed record DownloadStatusText(
    string Title, string Address, string Status, string FileSize, string Downloaded, string Rate, string TimeLeft,
    string ResumeCapability, IReadOnlyList<SegmentRowText> Connections, IReadOnlyList<SegmentBarCell> Bar, double OverallFraction);

/// <summary>Text of the "Download status" dialog (reference D9): labels, "Receiving data...", "Send GET...", "(unknown)".</summary>
public static class StatusDialogFormatter
{
    public const int MinVisibleConnectionRows = 7;      // the reference list shows rows 1–7 even when unused

    public static DownloadStatusText Format(DownloadRecord r, DownloadProgress p, bool resumeKnown)
    {
        long done = p.BytesDownloaded, total = p.TotalBytes;
        string status = p.State switch
        {
            DownloadState.Downloading => "Receiving data...",                       // observed
            DownloadState.Connecting => "Connecting...",                            // UNVERIFIED
            DownloadState.Finalizing => "Building file...",                         // UNVERIFIED
            DownloadState.Completed => "Download complete",                         // UNVERIFIED
            DownloadState.Paused => "Paused",                                       // UNVERIFIED
            DownloadState.Failed => r.ErrorMessage ?? "Error",
            _ => "Queued"
        };
        string resume = !resumeKnown ? "(unknown)" : r.AcceptsRanges ? "Yes" : "No";   // "(unknown)" observed; Yes/No UNVERIFIED wording

        var rows = new List<SegmentRowText>();
        var bar = new List<SegmentBarCell>();
        foreach (var s in p.Segments)
        {
            string info = s.Active ? (s.Written > 0 ? "Receiving data..." : "Send GET...") : "";   // both strings observed
            rows.Add(new SegmentRowText(s.Index + 1, UiFormat.Size(s.Written, 3), info));
            if (total > 0)
            {
                long len = s.End >= 0 ? s.End - s.Start + 1 : Math.Max(0, total - s.Start);
                bar.Add(new SegmentBarCell((double)s.Start / total, (double)len / total, (double)s.Written / total, s.Active));
            }
        }
        for (int i = rows.Count; i < MinVisibleConnectionRows; i++) rows.Add(new SegmentRowText(i + 1, "", ""));

        return new DownloadStatusText(
            UiFormat.DialogTitle(r.FileName, done, total), r.Url, status,
            total >= 0 ? UiFormat.Size(total, 3) : "", UiFormat.DownloadedWithPercent(done, total),
            UiFormat.Rate(p.BytesPerSecond), UiFormat.TimeLeft(p.Eta), resume, rows, bar, p.Fraction ?? 0);
    }
}
