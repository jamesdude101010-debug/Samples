using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Printing;
using System.Windows.Controls;
using PocketPDF.Core.Abstractions;
using PocketPDF.Presentation.Printing;

namespace PocketPDF.Desktop.Printing;

/// <summary>
/// Sends a job to a Windows print queue on its own STA thread, so the UI stays responsive for the whole job. Pages come from <see cref="PdfDocumentPaginator"/>
/// one at a time; nothing is written to a file by PocketPDF (the spooler holds the job while it prints). Cancelling stops the page requests and removes the
/// half-submitted job from the queue. The log gets the kind of failure only: no file names, page contents or document text.
/// NOT VERIFIED: written without a Windows machine; never compiled and never run against a real printer, Microsoft Print to PDF or a spooler.
/// </summary>
public sealed class WindowsPrintJobService(IAppLog log) : IPrintJobService
{
    public Task<PrintResult> PrintAsync(PrintJobRequest request, IProgress<int> progress, CancellationToken ct)
    {
        var done = new TaskCompletionSource<PrintResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try { done.SetResult(Run(request, progress, ct)); }
            catch (Exception ex) { done.SetException(ex); }
        }) { IsBackground = true, Name = "PocketPDF print job" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return done.Task;
    }

    private PrintResult Run(PrintJobRequest request, IProgress<int> progress, CancellationToken ct)
    {
        var s = request.Settings;
        if (string.IsNullOrEmpty(s.PrinterName)) return new PrintResult(PrintOutcome.Failed, "No printer is selected.");
        ct.ThrowIfCancellationRequested();

        var found = PrinterQueues.Find(s.PrinterName);
        if (found is null) return new PrintResult(PrintOutcome.Failed, $"The printer \"{s.PrinterName}\" is no longer installed. Choose another printer.");
        using var server = found.Value.Server;
        using var queue = found.Value.Queue;

        var before = JobIds(queue);
        var cancelled = false;
        try
        {
            var ticket = BuildTicket(queue, request, out var problem);
            if (problem is not null) return new PrintResult(PrintOutcome.Failed, problem);

            var paginator = new PdfDocumentPaginator(request.Source, request.Capabilities.MarginsFor(s.Paper), ct, n => progress.Report(n));
            var dialog = new PrintDialog { PrintQueue = queue, PrintTicket = ticket };
            dialog.PrintDocument(paginator, request.JobName);   // synchronous: returns when the last page has been handed to the spooler
            return new PrintResult(PrintOutcome.Submitted, IsFilePrinter(s.PrinterName)
                ? $"Sent to {s.PrinterName}. Windows asks where to save the file; if you cancel that window no file is created."
                : $"Sent to {s.PrinterName}. Check the printer's queue if nothing comes out.");
        }
        catch (Exception ex) when (ct.IsCancellationRequested || ex is OperationCanceledException)
        {
            cancelled = true;   // WPF may wrap the exception thrown from the paginator, so the token decides
            return new PrintResult(PrintOutcome.Cancelled);
        }
        catch (PrintException ex) { return new PrintResult(PrintOutcome.Failed, ex.Message); }
        catch (Exception ex) when (ex is PrintSystemException or PrintQueueException or PrintingCanceledException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception or System.Xml.XmlException or IOException or UnauthorizedAccessException)
        {
            log.Error($"A print job failed ({ex.GetType().Name}, HRESULT 0x{ex.HResult:X8})");
            return new PrintResult(PrintOutcome.Failed, Explain(queue));
        }
        finally
        {
            if (cancelled || ct.IsCancellationRequested) RemoveNewJobs(queue, before, request.JobName);
        }
    }

    private static PrintTicket BuildTicket(PrintQueue queue, PrintJobRequest request, out string? problem)
    {
        problem = null;
        var s = request.Settings;
        var delta = new PrintTicket
        {
            CopyCount = Math.Max(1, request.SheetCopiesRequested),
            PageOrientation = request.Source.Landscape ? PageOrientation.Landscape : PageOrientation.Portrait,
            OutputColor = s.Color == PrintColorMode.Grayscale ? OutputColor.Grayscale : OutputColor.Color,
            Duplexing = s.Duplex switch { DuplexMode.LongEdge => Duplexing.TwoSidedLongEdge, DuplexMode.ShortEdge => Duplexing.TwoSidedShortEdge, _ => Duplexing.OneSided },
        };
        if (request.SheetCopiesRequested > 1) delta.Collation = s.Collate ? Collation.Collated : Collation.Uncollated;
        var media = MediaName(s.Paper);
        if (media is { } name) delta.PageMediaSize = new PageMediaSize(name);

        var result = queue.MergeAndValidatePrintTicket(queue.DefaultPrintTicket, delta);
        var validated = result.ValidatedPrintTicket;
        // The driver may silently change a request it cannot honour. Duplex and color change what comes out of the printer, so they are not allowed to differ without telling the user.
        if (validated.Duplexing is { } d && d != delta.Duplexing) problem = "The printer driver did not accept two-sided printing for this job. Choose One-sided or another printer.";
        else if (validated.OutputColor is { } c && c != delta.OutputColor) problem = "The printer driver did not accept the color setting for this job. Choose another color option or printer.";
        return validated;
    }

    private static PageMediaSizeName? MediaName(PaperSize p) => p.Name switch
    {
        "A3" => PageMediaSizeName.ISOA3, "A4" => PageMediaSizeName.ISOA4, "A5" => PageMediaSizeName.ISOA5,
        "Letter" => PageMediaSizeName.NorthAmericaLetter, "Legal" => PageMediaSizeName.NorthAmericaLegal, "Tabloid" => PageMediaSizeName.NorthAmericaTabloid,
        _ => null,   // "Printer default": the driver's own paper
    };

    private static bool IsFilePrinter(string name) => name.Contains("Print to PDF", StringComparison.OrdinalIgnoreCase) || name.Contains("XPS Document Writer", StringComparison.OrdinalIgnoreCase);

    private static string Explain(PrintQueue queue)
    {
        var (status, text) = WindowsPrinterService.Describe(queue);
        return status switch
        {
            PrinterStatus.Offline => $"{queue.Name} is offline. Turn it on or reconnect it, then try again.",
            PrinterStatus.PaperProblem => $"{queue.Name} has a paper problem (out of paper or a jam). Fix it, then try again.",
            PrinterStatus.NeedsAttention => $"{queue.Name} needs attention ({text}). Check the printer, then try again.",
            PrinterStatus.Error => $"{queue.Name} reported an error. Check the printer, then try again.",
            _ => "Windows could not print the document. Nothing was sent, or the job was removed. Check the printer and try again.",
        };
    }

    private static HashSet<int> JobIds(PrintQueue queue)
    {
        var ids = new HashSet<int>();
        try { foreach (var job in queue.GetPrintJobInfoCollection()) { ids.Add(job.JobIdentifier); job.Dispose(); } }
        catch (Exception ex) when (ex is PrintSystemException or PrintQueueException or InvalidOperationException) { }
        return ids;
    }

    /// <summary>Deletes jobs with this document name that were not in the queue before this job started, so a cancelled job cannot print half a document later.</summary>
    private void RemoveNewJobs(PrintQueue queue, HashSet<int> before, string jobName)
    {
        try
        {
            queue.Refresh();
            foreach (var job in queue.GetPrintJobInfoCollection())
            {
                using (job)
                    if (!before.Contains(job.JobIdentifier) && string.Equals(job.Name, jobName, StringComparison.Ordinal)) job.Cancel();
            }
        }
        catch (Exception ex) when (ex is PrintSystemException or PrintQueueException or InvalidOperationException)
        {
            log.Warn($"A cancelled print job could not be removed from the queue ({ex.GetType().Name}). Check the printer's queue.");
        }
    }
}
