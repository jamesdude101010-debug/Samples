using System.Diagnostics;

namespace PocketPDF.Core.Pdf;

public sealed class PdfWorkerException(PdfErrorCode code, string message) : Exception(message)
{
    public PdfErrorCode Code { get; } = code;
}

/// <summary>Identifies a document in one worker generation. A restart invalidates every handle.</summary>
public readonly record struct PdfDocumentHandle(int Generation, int DocumentId);

public sealed record PdfDocumentInfo(PdfDocumentHandle Handle, int PageCount);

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
}

public sealed class PdfEngineException(PdfErrorCode code) : Exception(code.ToString())
{
    public PdfErrorCode Code { get; } = code;
}
