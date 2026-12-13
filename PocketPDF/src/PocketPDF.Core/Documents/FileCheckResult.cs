namespace PocketPDF.Core.Documents;

public sealed record FileCheckResult(string RequestedPath, FileCheckStatus Status, DocumentFileInfo? Info = null)
{
    public bool IsOk => Status == FileCheckStatus.Ok && Info is not null;

    /// <summary>Message that says what went wrong and what to do next.</summary>
    public string Message => Status switch
    {
        FileCheckStatus.Ok => "File is ready.",
        FileCheckStatus.InvalidPath => "The path is not valid. Choose the file again.",
        FileCheckStatus.NotFound => "The file was not found. It may have been moved, renamed or deleted, or its drive is disconnected.",
        FileCheckStatus.IsFolder => "Folders cannot be opened. Choose one or more PDF files.",
        FileCheckStatus.NotPdfExtension => "Only files ending in .pdf can be opened.",
        FileCheckStatus.Empty => "The file is empty. Get a new copy of it.",
        FileCheckStatus.NotPdfContent => "The file has no PDF header. It may be damaged or a different file type.",
        FileCheckStatus.TimedOut => "The file took too long to respond. Check the network or drive and try again.",
        FileCheckStatus.AccessDenied => "Access was denied. Check the file's permissions.",
        _ => "The file could not be read. Close other programs using it and try again.",
    };
}
