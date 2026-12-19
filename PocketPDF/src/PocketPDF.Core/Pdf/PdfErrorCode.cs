namespace PocketPDF.Core.Pdf;

/// <summary>Stable error codes shared by the worker and the host. They never carry paths, passwords or document text.</summary>
public enum PdfErrorCode
{
    None = 0,
    FileNotFound,
    FileUnreadable,
    FileTooLarge,
    /// <summary>Not a PDF, or damaged beyond what PDFium accepts. PDFium does not tell these apart.</summary>
    NotPdfOrDamaged,
    /// <summary>PDFium reports the same code for a missing and a wrong password.</summary>
    PasswordRequiredOrIncorrect,
    PasswordRequired,
    PasswordIncorrect,
    UnsupportedSecurity,
    TooManyDocuments,
    /// <summary>The worker's memory budget has no room for this document (aggregate limit).</summary>
    ResourceExhausted,
    /// <summary>The host queue is full or the wait for the worker took too long. Nothing was sent to the worker.</summary>
    Busy,
    UnknownDocument,
    InvalidRequest,
    EngineNotInitialized,
    EngineAlreadyInitialized,
    EngineLoadFailed,
    IntegrityCheckFailed,
    Timeout,
    Cancelled,
    WorkerCrashed,
    WorkerUnavailable,
    ProtocolError,
    Internal,
    /// <summary>The expected library hash is missing or is not 64 hexadecimal characters.</summary>
    IntegrityHashInvalid,
    /// <summary>The worker is not inside a job object with the required limits, so it refuses untrusted input.</summary>
    JobLimitNotApplied,
    /// <summary>The page index is outside the document.</summary>
    InvalidPage,
    /// <summary>The requested bitmap exceeds the pixel, side or byte limit (or the scale is not usable). Nothing was allocated.</summary>
    RenderTooLarge,
    /// <summary>The shared-memory buffer could not be created or opened, or is not the size the request needs.</summary>
    SharedMemoryFailed,
    /// <summary>PDFium could not load or draw the page.</summary>
    RenderFailed,
    /// <summary>The file is open in another program in a way that forbids reading it (a sharing or lock violation).</summary>
    FileLocked,
    /// <summary>Windows refused access to the file (permissions, or the path is not a file).</summary>
    AccessDenied,
    /// <summary>The document claims more pages than <see cref="DocumentLimits.MaxPages"/>; it is refused before any page is touched.</summary>
    TooManyPages,
}
