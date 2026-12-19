using PocketPDF.Core.Pdf;

namespace PocketPDF.Presentation.Viewer;

/// <summary>User-facing text for engine errors. Never contains a path, a password, page text or a stack trace.</summary>
public static class ViewerMessages
{
    /// <summary>True when the engine itself is gone (crash, timeout, not startable), so the document must be opened again.</summary>
    public static bool IsEngineFailure(PdfErrorCode code) => code is PdfErrorCode.WorkerCrashed or PdfErrorCode.Timeout or PdfErrorCode.WorkerUnavailable
        or PdfErrorCode.ProtocolError or PdfErrorCode.UnknownDocument or PdfErrorCode.EngineNotInitialized or PdfErrorCode.EngineLoadFailed
        or PdfErrorCode.IntegrityCheckFailed or PdfErrorCode.IntegrityHashInvalid or PdfErrorCode.JobLimitNotApplied or PdfErrorCode.Internal or PdfErrorCode.SharedMemoryFailed;

    /// <summary>Failures where trying again can succeed without changing anything: the file may be released, appear, or the engine may have room again.</summary>
    public static bool IsRetryable(PdfErrorCode code) => code is PdfErrorCode.FileLocked or PdfErrorCode.FileUnreadable or PdfErrorCode.FileNotFound or PdfErrorCode.AccessDenied
        or PdfErrorCode.Busy or PdfErrorCode.TooManyDocuments or PdfErrorCode.ResourceExhausted or PdfErrorCode.WorkerCrashed or PdfErrorCode.Timeout or PdfErrorCode.UnknownDocument;

    /// <summary>A short heading for the failure card.</summary>
    public static string TitleFor(PdfErrorCode code) => code switch
    {
        PdfErrorCode.FileNotFound => "File not found",
        PdfErrorCode.FileLocked => "File is in use",
        PdfErrorCode.AccessDenied => "Access denied",
        PdfErrorCode.FileUnreadable => "The file can't be read",
        PdfErrorCode.FileTooLarge or PdfErrorCode.TooManyPages => "Document is too large",
        PdfErrorCode.NotPdfOrDamaged => "Can't open this file",
        PdfErrorCode.UnsupportedSecurity => "Unsupported protection",
        PdfErrorCode.TooManyDocuments or PdfErrorCode.ResourceExhausted or PdfErrorCode.Busy => "The PDF engine is full",
        _ when IsEngineFailure(code) => "The PDF engine stopped",
        _ => "Can't open this document",
    };

    public static string ForOpen(PdfErrorCode code) => code switch
    {
        PdfErrorCode.FileLocked => "Another program is using this file and does not allow it to be read. Close it there, then choose Try again.",
        PdfErrorCode.AccessDenied => "Windows did not allow PocketPDF to read this file. Check the file's permissions, or that it is a file and not a folder.",
        PdfErrorCode.TooManyPages => "This document claims more pages than the viewer will open, so it was not opened. It may be damaged. The file has not been changed.",
        PdfErrorCode.FileNotFound => "The file could not be found. It may have been moved or deleted.",
        PdfErrorCode.FileUnreadable => "The file could not be read. It may be on a disconnected drive or have been removed while opening.",
        PdfErrorCode.FileTooLarge => "The file is larger than the viewer's size limit, so it was not opened. The file has not been changed.",
        PdfErrorCode.NotPdfOrDamaged => "This file could not be displayed. It may be damaged or not a valid PDF. The file has not been changed.",
        PdfErrorCode.UnsupportedSecurity => "This PDF uses a kind of protection the viewer does not support.",
        PdfErrorCode.TooManyDocuments => "Too many documents are open in the PDF engine. Close another document and try again.",
        PdfErrorCode.ResourceExhausted => "There is not enough memory budget in the PDF engine for this document. Close another document and try again.",
        PdfErrorCode.Busy => "The PDF engine is busy. Try again in a moment.",
        _ when IsEngineFailure(code) => ForEngineFailure(code),
        _ => "The document could not be opened.",
    };

    public static string ForEngineFailure(PdfErrorCode code) => code switch
    {
        PdfErrorCode.WorkerCrashed => "The PDF engine stopped unexpectedly. Your file has not been changed. Choose Reopen to continue.",
        PdfErrorCode.Timeout => "The PDF engine took too long and was stopped. Your file has not been changed. Choose Reopen to continue.",
        PdfErrorCode.EngineLoadFailed or PdfErrorCode.IntegrityCheckFailed or PdfErrorCode.IntegrityHashInvalid or PdfErrorCode.JobLimitNotApplied
            => "The PDF engine could not start safely, so no pages can be shown. The file has not been changed.",
        PdfErrorCode.WorkerUnavailable => "The PDF engine is not available, so no pages can be shown. The file has not been changed.",
        _ => "The PDF engine lost this document. Your file has not been changed. Choose Reopen to continue.",
    };

    public static string ForPage(PdfErrorCode code) => code switch
    {
        PdfErrorCode.RenderTooLarge => "This page is too large to display.",
        PdfErrorCode.InvalidPage => "This page does not exist.",
        _ => "This page could not be displayed.",
    };
}
