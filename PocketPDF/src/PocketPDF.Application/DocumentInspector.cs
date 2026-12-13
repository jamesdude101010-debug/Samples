using System.Text;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Documents;

namespace PocketPDF.Application;

/// <summary>Validates a path and reads file facts off the UI thread. Reads at most the first 1 KB; it does not parse the PDF.</summary>
public sealed class DocumentInspector(IAppLog log) : IDocumentInspector
{
    private const int HeaderWindow = 1024;

    public Task<FileCheckResult> InspectAsync(string path, CancellationToken cancellationToken = default) =>
        Task.Run(() => Inspect(path, cancellationToken), cancellationToken);

    private FileCheckResult Inspect(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(path) || path.Contains('\0') || !Path.IsPathFullyQualified(path))
            return new(path ?? "", FileCheckStatus.InvalidPath);
        try
        {
            var full = Path.GetFullPath(path);
            // Refuse device paths such as \\.\ which are not ordinary files.
            if (full.StartsWith(@"\\.\", StringComparison.Ordinal)) return new(path, FileCheckStatus.InvalidPath);
            if (Directory.Exists(full)) return new(path, FileCheckStatus.IsFolder);
            if (!string.Equals(Path.GetExtension(full), ".pdf", StringComparison.OrdinalIgnoreCase))
                return new(path, FileCheckStatus.NotPdfExtension);
            var file = new FileInfo(full);
            if (!file.Exists) return new(path, FileCheckStatus.NotFound);

            using var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (stream.Length == 0) return new(path, FileCheckStatus.Empty);
            var buffer = new byte[(int)Math.Min(HeaderWindow, stream.Length)];
            stream.ReadExactly(buffer);
            var version = ReadHeaderVersion(buffer);
            if (version is null) return new(path, FileCheckStatus.NotPdfContent);

            return new(path, FileCheckStatus.Ok, new DocumentFileInfo(
                full, file.Name, stream.Length,
                new DateTimeOffset(file.CreationTimeUtc, TimeSpan.Zero), new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
                version, file.IsReadOnly));
        }
        catch (UnauthorizedAccessException ex) { return Fail(path, FileCheckStatus.AccessDenied, ex); }
        catch (FileNotFoundException) { return new(path, FileCheckStatus.NotFound); }
        catch (DirectoryNotFoundException) { return new(path, FileCheckStatus.NotFound); }
        catch (IOException ex) { return Fail(path, FileCheckStatus.Unreadable, ex); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return Fail(path, FileCheckStatus.InvalidPath, ex); }
    }

    private FileCheckResult Fail(string path, FileCheckStatus status, Exception ex)
    {
        log.Error($"File check failed: {status}", ex);
        return new(path, status);
    }

    private static string? ReadHeaderVersion(ReadOnlySpan<byte> bytes)
    {
        var start = bytes.IndexOf("%PDF-"u8);
        if (start < 0) return null;
        var rest = bytes[(start + 5)..];
        if (rest.Length < 3 || !char.IsAsciiDigit((char)rest[0]) || rest[1] != '.' || !char.IsAsciiDigit((char)rest[2])) return null;
        return Encoding.ASCII.GetString(rest[..3]);
    }
}
