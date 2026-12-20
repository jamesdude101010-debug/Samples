using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Viewer;

namespace PocketPDF.Presentation.Printing;

/// <summary>Lists the installed printers and asks a printer driver what it can do. Windows implementation lives in the App project; calls may be slow (network printers) so they are asynchronous.</summary>
public interface IPrinterService
{
    Task<IReadOnlyList<PrinterInfo>> GetPrintersAsync(CancellationToken ct = default);
    Task<PrinterCapabilities> GetCapabilitiesAsync(string printerName, CancellationToken ct = default);
}

public enum PrintOutcome { Submitted, Cancelled, Failed }

/// <summary>The result of a job. <see cref="Message"/> is plain language for the user and never contains a path, a password or a stack trace.</summary>
public sealed record PrintResult(PrintOutcome Outcome, string? Message = null);

/// <summary>One page as the printer will receive it: pixels from the worker and where they go on the sheet.</summary>
public sealed record PrintedPage(PdfBitmap Bitmap, PagePlacement Placement);

/// <summary>
/// The pages of one print job, produced one at a time from the worker. Called from a background thread by the print system, never from the UI thread;
/// each call blocks only that thread. Only one rendered page is alive at a time, so memory does not grow with the length of the document.
/// </summary>
public interface IPrintPageSource
{
    int Count { get; }
    double SheetWidthPoints { get; }
    double SheetHeightPoints { get; }
    bool Landscape { get; }
    PrintedPage GetPage(int index, CancellationToken ct);
}

public sealed record PrintJobRequest(string JobName, PrintSettings Settings, PrinterCapabilities Capabilities, IPrintPageSource Source, int SheetCopiesRequested);

public interface IPrintJobService
{
    /// <summary>Renders and spools the pages. <paramref name="progress"/> receives the number of pages handed over so far. Must honour <paramref name="ct"/> between pages and clean up a half-submitted job.</summary>
    Task<PrintResult> PrintAsync(PrintJobRequest request, IProgress<int> progress, CancellationToken ct);
}

/// <summary>Shows the print dialog and returns when it is closed (true when a job was submitted). Implemented by the App project.</summary>
public interface IPrintDialogHost
{
    Task<bool> ShowAsync(PrintViewModel dialog);
}

/// <summary>
/// Runs an action on the thread that owns the UI. Platform-independent code never captures a SynchronizationContext itself: the App supplies the real
/// dispatcher, and without one (tests, other platforms) actions run at once on the calling thread.
/// </summary>
public interface IUiDispatcher
{
    void Post(Action action);
}

public sealed class InlineDispatcher : IUiDispatcher
{
    public static readonly InlineDispatcher Instance = new();
    public void Post(Action action) => action();
}

public sealed record PrintingServices(IPrinterService Printers, IPrintJobService Jobs, IPrintDialogHost Host, IUiDispatcher? Ui = null);

/// <summary>A failure with a message that can be shown as it is.</summary>
public sealed class PrintException(string userMessage, Exception? inner = null) : Exception(userMessage, inner);

/// <summary>The real page source: asks the worker for page sizes and renders each page at printer resolution just when it is wanted.</summary>
public sealed class PdfPrintPageSource : IPrintPageSource
{
    private readonly IPdfDocumentService _pdf;
    private readonly PdfDocumentHandle _handle;
    private readonly IReadOnlyList<int> _plan;           // 1-based pages in print order
    private readonly PrintSettings _settings;
    private readonly PrinterCapabilities _caps;
    private readonly PrintMargins _margins;

    private PdfPrintPageSource(IPdfDocumentService pdf, PdfDocumentHandle handle, IReadOnlyList<int> plan, PrintSettings settings, PrinterCapabilities caps, double sheetW, double sheetH, bool landscape)
    {
        _pdf = pdf; _handle = handle; _plan = plan; _settings = settings; _caps = caps; _margins = caps.MarginsFor(settings.Paper);
        SheetWidthPoints = sheetW; SheetHeightPoints = sheetH; Landscape = landscape;
    }

    public int Count => _plan.Count;
    public double SheetWidthPoints { get; }
    public double SheetHeightPoints { get; }
    public bool Landscape { get; }

    public static async Task<PdfPrintPageSource> CreateAsync(IPdfDocumentService pdf, PdfDocumentHandle handle, IReadOnlyList<int> plan, PrintSettings settings, PrinterCapabilities caps)
    {
        if (plan.Count == 0) throw new PrintException("No pages are selected.");
        PdfPageSize first;
        try { first = await pdf.GetPageSizeAsync(handle, plan[0] - 1).ConfigureAwait(false); }
        catch (PdfWorkerException ex) { throw Translate(ex); }
        var (w, h, landscape) = PrintLayout.Sheet(settings.Paper, settings.Orientation, first.WidthPoints, first.HeightPoints);
        return new PdfPrintPageSource(pdf, handle, plan, settings, caps, w, h, landscape);
    }

    public PrintedPage GetPage(int index, CancellationToken ct)
    {
        if ((uint)index >= (uint)_plan.Count) throw new PrintException("The printer asked for a page that is not part of this job.");
        ct.ThrowIfCancellationRequested();
        try
        {
            // The engine calls are never cancelled in flight (the client would restart the worker, which other tabs share); cancellation is checked between pages.
            var size = _pdf.GetPageSizeAsync(_handle, _plan[index] - 1).GetAwaiter().GetResult();
            var placement = PrintLayout.Place(size.WidthPoints, size.HeightPoints, SheetWidthPoints, SheetHeightPoints, Landscape, _margins, _settings.Scaling, _settings.Center, _settings.AutoRotate);
            var dpi = PrintLayout.RenderDpi(placement);
            if (dpi <= 0) throw new PrintException($"Page {_plan[index]} is too large to print at this size. Choose Fit or Shrink oversized pages.");
            var bitmap = _pdf.RenderPageAsync(_handle, _plan[index] - 1, PrintLayout.EngineScale(placement, dpi), placement.QuarterTurns).GetAwaiter().GetResult();
            ct.ThrowIfCancellationRequested();
            return new PrintedPage(bitmap, placement);
        }
        catch (PdfWorkerException ex) { throw Translate(ex); }
    }

    internal static PrintException Translate(PdfWorkerException ex) => new(ex.Code switch
    {
        PdfErrorCode.UnknownDocument => "The document is no longer open, so it cannot be printed.",
        PdfErrorCode.RenderTooLarge => "A page is too large to print at this size. Choose Fit or Shrink oversized pages.",
        PdfErrorCode.InvalidPage => "A selected page does not exist in this document.",
        _ when ViewerMessages.IsEngineFailure(ex.Code) => "The PDF engine stopped while preparing the pages. Nothing was printed. Try again.",
        _ => "A page could not be prepared for printing.",
    }, ex);
}
