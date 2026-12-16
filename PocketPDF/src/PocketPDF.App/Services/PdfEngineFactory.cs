using System.IO;
using PocketPDF.Application;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Pdf;
using PocketPDF.Platform.Windows;

namespace PocketPDF.Desktop.Services;

/// <summary>
/// Creates the connection to the PDF worker process. PDFium is never loaded here: this only prepares to start
/// <c>worker\PocketPDF.Worker.exe</c> beside the application, which loads the pinned <c>pdfium.dll</c> after verifying its SHA-256.
/// If any of the three staged files is missing, no engine is created and the viewer says so (no pretend viewer).
/// </summary>
public static class PdfEngineFactory
{
    public const string WorkerFolder = "worker";

    /// <returns>The service, or null with <paramref name="reason"/> when the engine files are not present.</returns>
    public static IPdfDocumentService? TryCreate(string baseDirectory, IAppLog log, out string reason)
    {
        var folder = Path.Combine(baseDirectory, WorkerFolder);
        var worker = Path.Combine(folder, "PocketPDF.Worker.exe");
        var library = Path.Combine(folder, "pdfium.dll");
        var pinFile = Path.Combine(folder, "pdfium.sha256");
        foreach (var file in new[] { worker, library, pinFile })
            if (!File.Exists(file))
            {
                reason = $"{Path.GetFileName(file)} was not found in the worker folder";
                log.Warn($"PDF engine not available: {reason}");
                return null;
            }
        try
        {
            var pin = File.ReadAllText(pinFile).Trim();
            var options = new WorkerStartOptions(worker, library, pin);
            reason = "";
            return new PdfWorkerClient(options, new WorkerLimits(), log, new WindowsWorkerLimiter());
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            reason = "the worker files could not be prepared";
            log.Error("PDF engine could not be created", ex);
            return null;
        }
    }
}
