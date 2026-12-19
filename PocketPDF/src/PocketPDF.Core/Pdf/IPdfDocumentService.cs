using System.Diagnostics;

namespace PocketPDF.Core.Pdf;

public sealed class PdfWorkerException(PdfErrorCode code, string message) : Exception(message)
{
    public PdfErrorCode Code { get; } = code;
}

/// <summary>Identifies a document in one worker generation. A restart invalidates every handle.</summary>
public readonly record struct PdfDocumentHandle(int Generation, int DocumentId);

public sealed record PdfDocumentInfo(PdfDocumentHandle Handle, int PageCount);

/// <summary>A page's size in PDF points (1/72 inch), after the page's own rotation.</summary>
public readonly record struct PdfPageSize(double WidthPoints, double HeightPoints);

/// <summary>
/// A rendered page: tightly packed BGRA, opaque white where the page draws nothing. <see cref="Stride"/> is always Width x 4.
/// The constructor refuses any description that does not match its pixel buffer, so a bitmap that exists is internally consistent.
/// </summary>
public sealed class PdfBitmap
{
    public int Width { get; }
    public int Height { get; }
    public int Stride { get; }
    public byte[] Bgra { get; }

    public PdfBitmap(int width, int height, int stride, byte[] bgra)
    {
        ArgumentNullException.ThrowIfNull(bgra);
        if (!RenderLimits.ValidateBitmap(width, height, stride, bgra.Length, RenderLimits.MaxBitmapBytes) || bgra.Length != (long)stride * height)
            throw new ArgumentException("The bitmap description does not match its pixel buffer.");
        (Width, Height, Stride, Bgra) = (width, height, stride, bgra);
    }
}

public enum WorkerState { NotStarted, Ready, Busy, Failed, Starting, Stopping, Stopped }

public sealed record WorkerHealth(WorkerState State, int Generation, int OpenDocuments, long NativeBytes, int ProcessId, int FailuresInWindow);

/// <summary>The only way the application reaches PDFium. Implementations never load PDFium in the calling process.</summary>
public interface IPdfDocumentService : IAsyncDisposable
{
    Task<WorkerHealth> CheckHealthAsync(CancellationToken ct = default);
    /// <summary>Opens a file read-only. The password is sent once to the worker and is not stored.</summary>
    Task<PdfDocumentInfo> OpenAsync(string path, string? password, CancellationToken ct = default);
    /// <summary>Closes the document. A handle from an earlier generation is already gone, so this does nothing for it.</summary>
    Task CloseAsync(PdfDocumentHandle handle, CancellationToken ct = default);
    /// <summary>Size of a page in points. Throws PdfWorkerException (InvalidPage, UnknownDocument, ...).</summary>
    Task<PdfPageSize> GetPageSizeAsync(PdfDocumentHandle handle, int pageIndex, CancellationToken ct = default);
    /// <summary>
    /// Renders one page. Scale is output pixels per PDF point (1.0 = 72 dpi); quarter turns rotate clockwise. The size is decided
    /// by <see cref="RenderLimits.TryPlan"/> before anything is allocated; pixels come back through shared memory, never the pipe.
    /// </summary>
    /// <summary>Finds text on one page. The answer holds match rectangles only. Throws PdfWorkerException (InvalidRequest for a bad query, InvalidPage, UnknownDocument, ...).</summary>
    Task<PdfPageSearchResult> SearchPageAsync(PdfDocumentHandle handle, int pageIndex, string query, PdfSearchOptions options = PdfSearchOptions.None, CancellationToken ct = default);
    /// <summary>Reads the document's bookmarks (outline). A document without one gives <see cref="PdfOutline.Empty"/>. Throws PdfWorkerException (UnknownDocument, ProtocolError, ...).</summary>
    Task<PdfOutline> GetOutlineAsync(PdfDocumentHandle handle, CancellationToken ct = default);
    Task<PdfBitmap> RenderPageAsync(PdfDocumentHandle handle, int pageIndex, double scale, int quarterTurns = 0, CancellationToken ct = default);
}

/// <summary>Puts a worker process under operating-system resource limits. A resource limit is not a security sandbox.</summary>
public interface IWorkerProcessLimiter
{
    /// <summary>Throws when the limit cannot be applied; the caller then does not use the process. Dispose ends the limit.</summary>
    IDisposable Apply(Process process, WorkerLimits limits);
}

/// <summary>Worker side. Single-threaded by contract: PDFium is not thread-safe.</summary>
public interface IPdfEngine : IDisposable
{
    void Initialize(string libraryPath, string? expectedSha256);
    (int DocumentId, int PageCount) Open(string path, string? password, long maxFileBytes, int maxDocuments, long maxAggregateBytes);
    void Close(int documentId);
    int OpenDocuments { get; }
    long NativeBytes { get; }
    bool Ready { get; }
    /// <summary>Page size in points. Throws PdfEngineException(UnknownDocument | InvalidPage | RenderFailed).</summary>
    (double WidthPoints, double HeightPoints) GetPageSize(int documentId, int pageIndex);
    /// <summary>
    /// Draws the page into <paramref name="destination"/>, a buffer of <paramref name="destinationBytes"/> bytes owned by the caller.
    /// The description is validated with <see cref="RenderLimits.ValidateBitmap"/> before PDFium is called.
    /// </summary>
    /// <summary>Text search on one page. The query is validated with <see cref="SearchLimits"/> first.</summary>
    PdfPageSearchResult SearchPage(int documentId, int pageIndex, string query, int options);
    /// <summary>One slice of the outline starting at entry <paramref name="start"/>, at most <see cref="OutlineLimits.MaxChunkBytes"/> of estimated JSON. Throws PdfEngineException(UnknownDocument | EngineNotInitialized).</summary>
    PdfOutlineChunk GetOutlineChunk(int documentId, int start);
    void RenderInto(int documentId, int pageIndex, nint destination, long destinationBytes, int width, int height, int stride, int quarterTurns);
}

public sealed class PdfEngineException(PdfErrorCode code) : Exception(code.ToString())
{
    public PdfErrorCode Code { get; } = code;
}
