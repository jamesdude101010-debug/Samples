namespace SwiftFetch.TestServer;

public enum UnknownLengthMode { Chunked, CloseDelimited }

/// <summary>Describes how one URL path behaves. Properties are read per request, so tests may mutate them while running.</summary>
public sealed class ServedResource
{
    public long Length { get; set; }
    public int Seed { get; set; } = 1;
    /// <summary>Overrides generated content (small files).</summary>
    public byte[]? Content { get; set; }

    // --- protocol behaviour
    public bool SupportsRange { get; set; } = true;
    /// <summary>If > 0, Range is honoured only for the first N requests; later requests get the full body with 200.</summary>
    public int HonorRangeForFirstRequests { get; set; }
    public bool AdvertiseAcceptRanges { get; set; } = true;
    public bool UnknownLength { get; set; }
    public UnknownLengthMode UnknownMode { get; set; } = UnknownLengthMode.Chunked;
    public string? ETag { get; set; }
    public DateTimeOffset? LastModified { get; set; }
    public string ContentType { get; set; } = "application/octet-stream";
    /// <summary>Raw Content-Disposition header value.</summary>
    public string? ContentDisposition { get; set; }
    public int? StatusOverride { get; set; }
    public string? RedirectTo { get; set; }
    public int RedirectStatus { get; set; } = 302;

    // --- access control
    public string? RequireUser { get; set; }
    public string? RequirePassword { get; set; }
    public string? RequireReferer { get; set; }
    public string? RequireCookie { get; set; }

    // --- performance shaping
    public long BytesPerSecond { get; set; }
    /// <summary>Per-request throttle chosen from the request's range start (null = use BytesPerSecond).</summary>
    public Func<long, long>? BytesPerSecondForStart { get; set; }
    public TimeSpan FirstByteDelay { get; set; }

    // --- fault injection (counters are per resource, first-N semantics)
    public int FailFirstRequests { get; set; }
    public int FailStatus { get; set; } = 503;
    public int DropFirstRequests { get; set; }
    public long DropAfterBodyBytes { get; set; }
    public int StallFirstRequests { get; set; }
    public long StallAfterBodyBytes { get; set; }
    /// <summary>Requests beyond this many in flight get 503 (0 = unlimited).</summary>
    public int MaxConcurrentRequests { get; set; }

    // --- counters
    internal int RequestCounter;
    internal int DropCounter;
    internal int StallCounter;
    internal int Active;
    internal int MaxActive;
    public int MaxObservedConcurrency => Volatile.Read(ref MaxActive);
    public int TotalRequests => Volatile.Read(ref RequestCounter);

    public long EffectiveLength => Content?.LongLength ?? Length;
}

public sealed record RequestLogEntry(
    DateTime TimeUtc,
    string Method,
    string Path,
    string? Range,
    string? IfRange,
    string? Referer,
    string? Cookie,
    bool HasAuthorization,
    string? UserAgent)
{
    public int Status { get; set; }
    public long BodyBytesSent { get; set; }

    /// <summary>Start offset of a "bytes=a-b" range, or -1.</summary>
    public long RangeStart
    {
        get
        {
            if (Range is null || !Range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase)) return -1;
            var spec = Range[6..];
            int dash = spec.IndexOf('-');
            return dash > 0 && long.TryParse(spec[..dash], out var v) ? v : -1;
        }
    }
}
