namespace PocketPDF.Core.Pdf;

/// <summary>
/// Limits for one worker. File size is NOT memory use: PDFium builds its own structures from the bytes we hand it, so the
/// budget below multiplies the document bytes by <see cref="ParseOverheadFactor"/>. That factor and the managed reserve are
/// stated assumptions, not measurements (see docs/PHASE2B_STAGE1_STABILIZATION_REPORT.md); <see cref="Validate"/> refuses
/// any combination whose worst case does not fit inside <see cref="MaxProcessMemoryBytes"/>.
/// </summary>
public sealed record WorkerLimits
{
    public TimeSpan StartTimeout { get; init; } = TimeSpan.FromSeconds(15);
    public TimeSpan RequestTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan HealthTimeout { get; init; } = TimeSpan.FromSeconds(5);
    /// <summary>After the caller cancels, the worker may still answer within this time (the worker is then kept). Otherwise it is killed.</summary>
    public TimeSpan CancelGrace { get; init; } = TimeSpan.FromSeconds(1);
    public TimeSpan ShutdownTimeout { get; init; } = TimeSpan.FromSeconds(3);
    /// <summary>How long a request may wait for its turn before it is refused with Busy.</summary>
    public TimeSpan QueueTimeout { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Requests allowed to wait behind the running one. More are refused at once with Busy.</summary>
    public int MaxQueuedRequests { get; init; } = 4;
    /// <summary>At most this many failures inside <see cref="FailureWindow"/>, then no restart until the window passes.</summary>
    public int MaxFailures { get; init; } = 3;
    public TimeSpan FailureWindow { get; init; } = TimeSpan.FromMinutes(5);

    // Hard ceilings: no configuration may exceed these, whatever the other numbers say.
    public const long HardMaxFileBytes = 1L << 30;            // the engine copies a file into one buffer indexed by int
    public const long HardMaxProcessMemoryBytes = 16L << 30;
    public const int HardMaxOpenDocuments = 64;
    public const int HardMaxQueuedRequests = 1024;
    public const double HardMaxOverheadFactor = 16.0;

    /// <summary>Applied as a job-object limit where the platform supports it (Windows).</summary>
    public long MaxProcessMemoryBytes { get; init; } = 1L << 30;
    /// <summary>Largest single file. 64 MiB so that <see cref="MaxOpenDocuments"/> files always fit the aggregate budget.</summary>
    public long MaxFileBytes { get; init; } = 64L << 20;
    /// <summary>Total bytes of all open documents.</summary>
    public long MaxAggregateDocumentBytes { get; init; } = 256L << 20;
    public int MaxOpenDocuments { get; init; } = 4;
    /// <summary>Assumed worst-case PDFium memory per byte of file. Unmeasured; between 1 and <see cref="HardMaxOverheadFactor"/>.</summary>
    public double ParseOverheadFactor { get; init; } = 2.0;
    /// <summary>.NET runtime, buffers and JSON. Assumed. Must be positive.</summary>
    public long ManagedReserveBytes { get; init; } = 96L << 20;
    /// <summary>One render bitmap at the pixel limit. Reserved now; nothing renders in Stage 1. Must be positive. Shared-memory copies must fit in the remaining slack.</summary>
    public long RenderReserveBytes { get; init; } = RenderLimits.MaxBitmapBytes;

    /// <summary>
    /// Worst case = MaxAggregateDocumentBytes x ParseOverheadFactor + ManagedReserveBytes + RenderReserveBytes, computed without overflow.
    /// False when an input is invalid or the sum does not fit in a long.
    /// </summary>
    public bool TryComputeWorstCase(out long worstCase)
    {
        worstCase = 0;
        if (MaxAggregateDocumentBytes <= 0 || ManagedReserveBytes <= 0 || RenderReserveBytes <= 0) return false;
        if (double.IsNaN(ParseOverheadFactor) || double.IsInfinity(ParseOverheadFactor) || ParseOverheadFactor < 1) return false;
        var scaled = Math.Ceiling(MaxAggregateDocumentBytes * ParseOverheadFactor);   // a double, so it cannot wrap
        if (!(scaled < long.MaxValue / 4)) return false;
        try { worstCase = checked((long)scaled + ManagedReserveBytes + RenderReserveBytes); }
        catch (OverflowException) { return false; }
        return true;
    }

    /// <summary>The worst case the configuration can ask of one worker. Throws when it cannot be computed; <see cref="Validate"/> explains why.</summary>
    public long WorstCaseBytes => TryComputeWorstCase(out var w) ? w : throw new InvalidOperationException("The worst case cannot be computed; call Validate.");

    /// <summary>Throws ArgumentException when the limits are invalid or contradict each other. Nothing is clamped or corrected.</summary>
    public void Validate()
    {
        static void Need(bool ok, string message) { if (!ok) throw new ArgumentException(message); }
        Need(MaxFileBytes > 0 && MaxFileBytes <= HardMaxFileBytes, $"MaxFileBytes must be 1..{HardMaxFileBytes}.");
        Need(MaxAggregateDocumentBytes > 0, "MaxAggregateDocumentBytes must be positive.");
        Need(MaxOpenDocuments >= 1 && MaxOpenDocuments <= HardMaxOpenDocuments, $"MaxOpenDocuments must be 1..{HardMaxOpenDocuments}.");
        Need(MaxQueuedRequests >= 0 && MaxQueuedRequests <= HardMaxQueuedRequests, $"MaxQueuedRequests must be 0..{HardMaxQueuedRequests}.");
        Need(MaxFailures >= 1, "MaxFailures must be at least 1.");
        Need(!double.IsNaN(ParseOverheadFactor) && !double.IsInfinity(ParseOverheadFactor), "ParseOverheadFactor must be a finite number.");
        Need(ParseOverheadFactor >= 1 && ParseOverheadFactor <= HardMaxOverheadFactor, $"ParseOverheadFactor must be 1..{HardMaxOverheadFactor}.");
        Need(ManagedReserveBytes > 0, "ManagedReserveBytes must be positive.");
        Need(RenderReserveBytes > 0, "RenderReserveBytes must be positive.");
        Need(MaxProcessMemoryBytes > 0 && MaxProcessMemoryBytes <= HardMaxProcessMemoryBytes, $"MaxProcessMemoryBytes must be 1..{HardMaxProcessMemoryBytes}.");
        // Every admitted file must fit, and the allowed number of files of the largest size must fit too.
        Need(MaxFileBytes <= MaxAggregateDocumentBytes, "MaxFileBytes exceeds MaxAggregateDocumentBytes: one admitted file could not fit.");
        Need(MaxFileBytes <= MaxAggregateDocumentBytes / MaxOpenDocuments,
            "MaxOpenDocuments x MaxFileBytes exceeds MaxAggregateDocumentBytes: the configuration permits more than the aggregate budget.");
        Need(TryComputeWorstCase(out var worst), "The worst-case memory calculation overflows or has an invalid input.");
        Need(worst <= MaxProcessMemoryBytes, $"Worst case {worst >> 20} MiB exceeds the worker memory limit {MaxProcessMemoryBytes >> 20} MiB.");
        foreach (var t in new[] { StartTimeout, RequestTimeout, HealthTimeout, CancelGrace, ShutdownTimeout, QueueTimeout, FailureWindow })
            Need(t > TimeSpan.Zero && t <= TimeSpan.FromHours(1), "Every timeout must be between zero (exclusive) and one hour.");
    }
}
