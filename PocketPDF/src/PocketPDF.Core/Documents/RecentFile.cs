namespace PocketPDF.Core.Documents;

public sealed record RecentFile(string Path, long SizeBytes, DateTimeOffset LastOpenedUtc, bool IsPinned = false);
