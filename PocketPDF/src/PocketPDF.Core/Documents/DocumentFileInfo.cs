namespace PocketPDF.Core.Documents;

/// <summary>File-system facts plus the version text in the header. The document itself is not parsed.</summary>
public sealed record DocumentFileInfo(
    string FullPath, string FileName, long SizeBytes,
    DateTimeOffset CreatedUtc, DateTimeOffset ModifiedUtc, string HeaderVersion, bool IsReadOnly);
