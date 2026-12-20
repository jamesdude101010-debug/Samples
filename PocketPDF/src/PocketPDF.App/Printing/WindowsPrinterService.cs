using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Printing;
using PocketPDF.Presentation.Printing;

namespace PocketPDF.Desktop.Printing;

/// <summary>
/// Lists Windows printers and reads what each driver says it can do (System.Printing). Every call can be slow or hang on a broken network printer, so
/// the work runs on a pool thread and the dialog gives up after its own timeout; an abandoned call finishes in the background and its result is discarded.
/// NOT VERIFIED: this class was written without a Windows machine and has not been compiled or run against a real printer.
/// </summary>
public sealed class WindowsPrinterService : IPrinterService
{
    private const double DipToPoint = 72.0 / 96.0;   // System.Printing sizes are in 1/96 inch

    public Task<IReadOnlyList<PrinterInfo>> GetPrintersAsync(CancellationToken ct = default) => Task.Run(() => Enumerate(ct), ct);

    public Task<PrinterCapabilities> GetCapabilitiesAsync(string printerName, CancellationToken ct = default) => Task.Run(() => Read(printerName, ct), ct);

    private static IReadOnlyList<PrinterInfo> Enumerate(CancellationToken ct)
    {
        try
        {
            using var server = new LocalPrintServer();
            string? defaultName = null;
            try { using var d = LocalPrintServer.GetDefaultPrintQueue(); defaultName = d.FullName; }
            catch (PrintSystemException) { }            // no default printer set
            catch (InvalidOperationException) { }

            var list = new List<PrinterInfo>();
            foreach (var queue in server.GetPrintQueues(PrinterQueues.Kinds))
            {
                ct.ThrowIfCancellationRequested();
                using (queue)
                {
                    var (status, text) = Describe(queue);
                    list.Add(new PrinterInfo(queue.FullName, string.Equals(queue.FullName, defaultName, StringComparison.OrdinalIgnoreCase), status, text));
                }
            }
            return list;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) when (ex is PrintSystemException or PrintQueueException or InvalidOperationException or System.ComponentModel.Win32Exception or UnauthorizedAccessException)
        {
            throw new PrintException("Windows could not list the printers. Check that the Print Spooler service is running.", ex);
        }
    }

    internal static (PrinterStatus Status, string? Text) Describe(PrintQueue queue)
    {
        try
        {
            queue.Refresh();
            var s = queue.QueueStatus;
            if (s.HasFlag(PrintQueueStatus.Offline) || s.HasFlag(PrintQueueStatus.NotAvailable) || queue.IsOffline) return (PrinterStatus.Offline, "Offline");
            if (s.HasFlag(PrintQueueStatus.Error)) return (PrinterStatus.Error, "Error");
            if (s.HasFlag(PrintQueueStatus.PaperOut) || s.HasFlag(PrintQueueStatus.PaperProblem) || s.HasFlag(PrintQueueStatus.PaperJam)) return (PrinterStatus.PaperProblem, "Paper problem");
            if (s.HasFlag(PrintQueueStatus.UserIntervention) || s.HasFlag(PrintQueueStatus.DoorOpen) || s.HasFlag(PrintQueueStatus.OutOfMemory)
                || s.HasFlag(PrintQueueStatus.TonerLow) || s.HasFlag(PrintQueueStatus.NoToner)) return (PrinterStatus.NeedsAttention, "Needs attention");
            if (s.HasFlag(PrintQueueStatus.Busy) || s.HasFlag(PrintQueueStatus.Printing) || s.HasFlag(PrintQueueStatus.Processing) || s.HasFlag(PrintQueueStatus.WarmingUp)) return (PrinterStatus.Busy, "Busy");
            return (PrinterStatus.Ready, "Ready");
        }
        catch (Exception ex) when (ex is PrintSystemException or PrintQueueException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return (PrinterStatus.Unknown, "Status unknown");   // some network printers refuse status queries; the printer may still work
        }
    }

    private static PrinterCapabilities Read(string name, CancellationToken ct)
    {
        var found = PrinterQueues.Find(name) ?? throw new PrintException($"The printer \"{name}\" is no longer installed.");
        using var server = found.Server;
        using var queue = found.Queue;
        ct.ThrowIfCancellationRequested();
        PrintCapabilities caps;
        try { caps = queue.GetPrintCapabilities(); }
        catch (Exception ex) when (ex is PrintSystemException or PrintQueueException or InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            throw new PrintException($"{name} did not report its features.", ex);
        }

        var papers = new List<PaperSize>();
        foreach (var media in caps.PageMediaSizeCapability)
        {
            var paper = Match(media);
            if (paper is not null && papers.All(p => p.Name != paper.Name)) papers.Add(paper);
        }
        PaperSize? defaultPaper = null;
        var ticket = queue.DefaultPrintTicket;
        if (ticket?.PageMediaSize is { } current) defaultPaper = Match(current);
        if (papers.Count == 0 && caps.OrientedPageMediaWidth is { } w && caps.OrientedPageMediaHeight is { } h && w > 0 && h > 0)
        {
            defaultPaper = new PaperSize("Printer default", Math.Min(w, h) * DipToPoint, Math.Max(w, h) * DipToPoint);
            papers.Add(defaultPaper);
        }
        defaultPaper = papers.FirstOrDefault(p => p.Name == defaultPaper?.Name) ?? papers.FirstOrDefault();

        var duplex = new List<DuplexMode> { DuplexMode.Off };
        foreach (var d in caps.DuplexingCapability)
        {
            if (d == Duplexing.TwoSidedLongEdge) duplex.Add(DuplexMode.LongEdge);
            else if (d == Duplexing.TwoSidedShortEdge) duplex.Add(DuplexMode.ShortEdge);
        }
        var color = caps.OutputColorCapability.Any(c => c == OutputColor.Color);
        var maxCopies = caps.MaxCopyCount ?? 0;
        var driverCopies = maxCopies > 1;
        var collate = driverCopies && caps.CollationCapability.Any(c => c == Collation.Collated);

        // The driver reports one imageable area, for the current paper. It is used for every paper size: an approximation that is documented in the manual checklist.
        PrinterMargins? margins = null;
        if (caps.PageImageableArea is { } area && caps.OrientedPageMediaWidth is { } pw && caps.OrientedPageMediaHeight is { } ph)
        {
            var left = Math.Max(0, area.OriginWidth) * DipToPoint; var top = Math.Max(0, area.OriginHeight) * DipToPoint;
            var right = Math.Max(0, pw - area.OriginWidth - area.ExtentWidth) * DipToPoint; var bottom = Math.Max(0, ph - area.OriginHeight - area.ExtentHeight) * DipToPoint;
            margins = new PrinterMargins(new Dictionary<string, PrintMargins>(), new PrintMargins(left, top, right, bottom));
        }

        // Copies: the driver's own count when it has one, otherwise the pages are repeated by PocketPDF (up to a sensible limit).
        return new PrinterCapabilities(papers, color, duplex, collate, driverCopies ? maxCopies : 99, margins, defaultPaper, driverCopies);
    }

    /// <summary>The standard size (A3, A4, A5, Letter, Legal, Tabloid) this media entry is, by name or by dimensions within 2 mm. Others are not offered.</summary>
    internal static PaperSize? Match(PageMediaSize media)
    {
        var byName = media.PageMediaSizeName switch
        {
            PageMediaSizeName.ISOA3 => PaperSize.A3, PageMediaSizeName.ISOA4 => PaperSize.A4, PageMediaSizeName.ISOA5 => PaperSize.A5,
            PageMediaSizeName.NorthAmericaLetter => PaperSize.Letter, PageMediaSizeName.NorthAmericaLegal => PaperSize.Legal,
            PageMediaSizeName.NorthAmericaTabloid => PaperSize.Tabloid, _ => null,
        };
        if (byName is not null) return byName;
        if (media.Width is not { } w || media.Height is not { } h) return null;
        var (shortSide, longSide) = (Math.Min(w, h) * DipToPoint, Math.Max(w, h) * DipToPoint);
        const double tolerance = 2 * 72 / 25.4;
        return PaperSize.Standard.FirstOrDefault(p => Math.Abs(p.WidthPoints - shortSide) <= tolerance && Math.Abs(p.HeightPoints - longSide) <= tolerance);
    }
}
