using PocketPDF.Core.Documents;

namespace PocketPDF.Core.Abstractions;

public interface IDocumentInspector
{
    Task<FileCheckResult> InspectAsync(string path, CancellationToken cancellationToken = default);
}
