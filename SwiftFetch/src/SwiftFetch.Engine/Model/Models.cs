namespace SwiftFetch.Engine.Model;

public enum DownloadState
{
    /// <summary>Waiting for a free download slot.</summary>
    Queued,
    /// <summary>Probing the server / opening connections.</summary>
    Connecting,
    Downloading,
    /// <summary>All bytes received; verifying and moving the file into place.</summary>
    Finalizing,
    /// <summary>Stopped by the user (or not started yet / interrupted by shutdown).</summary>
    Paused,
    Completed,
    Failed
}

public enum DuplicatePolicy
{
    /// <summary>"name.ext" becomes "name (1).ext", "name (2).ext", ...</summary>
    AutoRename,
    Overwrite
}

/// <summary>Persisted state of one byte range of a download. End is inclusive; -1 means "until EOF" (unknown size).</summary>
public readonly record struct SegmentInfo(int Index, long Start, long End, long Written)
{
    public long Length => End < 0 ? -1 : End - Start + 1;
    public bool IsComplete => End >= 0 && Written >= Length;
}

/// <summary>What a caller supplies to start a download.</summary>
public sealed class DownloadRequest
{
    public required string Url { get; init; }
    public string? Referrer { get; init; }
    public string? UserAgent { get; init; }
    /// <summary>Raw value of the Cookie header (only sent to the original host).</summary>
    public string? Cookies { get; init; }
    public IReadOnlyDictionary<string, string>? Headers { get; init; }
    public string? Username { get; init; }
    public string? Password { get; init; }
    /// <summary>Overrides the engine's default directory.</summary>
    public string? DestinationDirectory { get; init; }
    /// <summary>If set the name is fixed (not replaced by Content-Disposition / redirect name).</summary>
    public string? FileName { get; init; }
    public string? Description { get; init; }
    /// <summary>Hex SHA-256; verified after download when set.</summary>
    public string? ExpectedSha256 { get; init; }
    /// <summary>0 = engine default.</summary>
    public int MaxConnections { get; init; }
    /// <summary>Per-download limit in bytes/second, 0 = unlimited.</summary>
    public long SpeedLimitBytesPerSecond { get; init; }
    public DuplicatePolicy DuplicatePolicy { get; init; } = DuplicatePolicy.AutoRename;
    public long? CategoryId { get; init; }
    public long? QueueId { get; init; }
    public int Priority { get; init; }
    /// <summary>false = add to the list in the Paused state ("Download Later").</summary>
    public bool StartImmediately { get; init; } = true;
}

/// <summary>The persisted form of a download (one row in <c>downloads</c> plus its segments).</summary>
public sealed class DownloadRecord
{
    public long Id { get; set; }
    public string Url { get; set; } = "";
    public string? ResolvedUrl { get; set; }
    public string? Referrer { get; set; }
    public string? UserAgent { get; set; }
    public string? Cookies { get; set; }
    public Dictionary<string, string>? Headers { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string Directory { get; set; } = "";
    public string FileName { get; set; } = "";
    public bool FileNameLocked { get; set; }
    public bool NameResolved { get; set; }
    public string? PartPath { get; set; }
    public string? FinalPath { get; set; }
    /// <summary>-1 = unknown.</summary>
    public long TotalSize { get; set; } = -1;
    public bool AcceptsRanges { get; set; }
    public string? ETag { get; set; }
    public string? LastModified { get; set; }
    public string? ContentType { get; set; }
    public DownloadState State { get; set; } = DownloadState.Paused;
    public string? ErrorMessage { get; set; }
    public int RetryCount { get; set; }
    public int MaxConnections { get; set; }
    public long SpeedLimit { get; set; }
    public DuplicatePolicy DuplicatePolicy { get; set; }
    public string? ExpectedSha256 { get; set; }
    public string? Description { get; set; }
    public long? CategoryId { get; set; }
    public long? QueueId { get; set; }
    public int Priority { get; set; }
    public long BytesDownloaded { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime? StartedUtc { get; set; }
    public DateTime? CompletedUtc { get; set; }
    public List<SegmentInfo> Segments { get; set; } = new();

    public DownloadRecord Clone()
    {
        var c = (DownloadRecord)MemberwiseClone();
        c.Segments = new List<SegmentInfo>(Segments);
        c.Headers = Headers is null ? null : new Dictionary<string, string>(Headers);
        return c;
    }
}

public readonly record struct SegmentProgress(int Index, long Start, long End, long Written, bool Active);

/// <summary>Immutable progress snapshot handed to UI code.</summary>
public sealed record DownloadProgress(
    long Id,
    DownloadState State,
    long BytesDownloaded,
    long TotalBytes,
    double BytesPerSecond,
    TimeSpan? Eta,
    int ActiveConnections,
    IReadOnlyList<SegmentProgress> Segments)
{
    /// <summary>0..1, or null while the total size is unknown.</summary>
    public double? Fraction => TotalBytes > 0 ? Math.Min(1.0, (double)BytesDownloaded / TotalBytes) : null;
}
