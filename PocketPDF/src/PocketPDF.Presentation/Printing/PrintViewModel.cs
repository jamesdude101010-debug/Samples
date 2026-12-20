using System.Collections.ObjectModel;
using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Mvvm;

namespace PocketPDF.Presentation.Printing;

public enum PrintDialogState { LoadingPrinters, Ready, NoPrinters, Printing, Done, Failed }

/// <summary>
/// The print dialog for one document in one tab. Everything here runs on the UI thread and awaits; rendering happens in the worker and the page
/// source, never in this class. Settings changes re-validate at once and re-draw the preview after a short pause, dropping any preview that is out of date.
/// </summary>
public sealed class PrintViewModel : ObservableObject, IDisposable
{
    public const int PreviewDpi = 110;
    private readonly IPdfDocumentService _pdf;
    private readonly PdfDocumentHandle _handle;
    private readonly IPrinterService _printers;
    private readonly IPrintJobService _jobs;
    private readonly int _pageCount;
    private readonly int _currentPage;
    private readonly string _documentName;
    private PrinterCapabilities _caps = PrinterCapabilities.Basic;
    private CancellationTokenSource? _previewCts, _jobCts, _loadCts;
    private int _previewVersion, _capsVersion;
    private bool _disposed;
    private readonly IUiDispatcher _ui;
    private int _reported;          // highest page count reported by the job, written from any thread
    private int _notifyPending;     // 1 while a UI update for _reported is queued

    public PrintViewModel(IPdfDocumentService pdf, PdfDocumentHandle handle, string documentName, int pageCount, int currentPage, IPrinterService printers, IPrintJobService jobs, IUiDispatcher? ui = null)
    {
        _ui = ui ?? InlineDispatcher.Instance;
        _pdf = pdf; _handle = handle; _documentName = documentName; _pageCount = Math.Max(1, pageCount); _currentPage = Math.Clamp(currentPage, 1, _pageCount); _printers = printers; _jobs = jobs;
        PrintCommand = new RelayCommand(() => _ = PrintAsync(), () => CanPrint);
        CancelCommand = new RelayCommand(Cancel, () => State != PrintDialogState.Done);
        RefreshPrintersCommand = new RelayCommand(() => _ = LoadPrintersAsync(), () => State is PrintDialogState.Ready or PrintDialogState.NoPrinters or PrintDialogState.Failed);
        PreviousPreviewCommand = new RelayCommand(() => PreviewIndex--, () => PreviewIndex > 0);
        NextPreviewCommand = new RelayCommand(() => PreviewIndex++, () => PreviewIndex < PreviewCount - 1);
    }

    // ---- timing hooks (tests make them tiny) ----
    public TimeSpan PreviewDelay { get; set; } = TimeSpan.FromMilliseconds(250);
    public TimeSpan PrinterQueryTimeout { get; set; } = TimeSpan.FromSeconds(20);

    // ---- commands / events ----
    public RelayCommand PrintCommand { get; }
    public RelayCommand CancelCommand { get; }
    public RelayCommand RefreshPrintersCommand { get; }
    public RelayCommand PreviousPreviewCommand { get; }
    public RelayCommand NextPreviewCommand { get; }
    /// <summary>Raised when the dialog should close; the argument is true when a job was submitted.</summary>
    public event Action<bool>? CloseRequested;

    // ---- document facts ----
    public string Title => $"Print {_documentName}";
    public int PageCount => _pageCount;
    public int CurrentPageNumber => _currentPage;

    // ---- state ----
    private PrintDialogState _state = PrintDialogState.LoadingPrinters;
    public PrintDialogState State { get => _state; private set { if (SetProperty(ref _state, value)) { OnPropertyChanged(nameof(IsBusy)); OnPropertyChanged(nameof(IsPrinting)); OnPropertyChanged(nameof(CanEdit)); OnPropertyChanged(nameof(CanPrint)); OnPropertyChanged(nameof(CancelText)); RaiseCommands(); } } }
    public bool IsPrinting => State == PrintDialogState.Printing;
    public bool IsBusy => State is PrintDialogState.LoadingPrinters or PrintDialogState.Printing;
    public bool CanEdit => State is PrintDialogState.Ready or PrintDialogState.NoPrinters or PrintDialogState.Failed;
    public string CancelText => State == PrintDialogState.Printing ? "Cancel printing" : "Close";

    private string? _message;
    /// <summary>Plain-language status or error for the user: printer problems, job result. Never a path, password or stack trace.</summary>
    public string? Message { get => _message; private set { if (SetProperty(ref _message, value)) OnPropertyChanged(nameof(HasMessage)); } }
    public bool HasMessage => !string.IsNullOrEmpty(_message);

    private bool _messageIsError;
    public bool MessageIsError { get => _messageIsError; private set => SetProperty(ref _messageIsError, value); }

    // ---- printers ----
    public ObservableCollection<PrinterInfo> Printers { get; } = [];
    private PrinterInfo? _printer;
    public PrinterInfo? SelectedPrinter
    {
        get => _printer;
        set { if (SetProperty(ref _printer, value)) { OnPropertyChanged(nameof(PrinterWarning)); OnPropertyChanged(nameof(HasPrinterWarning)); _ = LoadCapabilitiesAsync(value); } }
    }
    public string? PrinterWarning => _printer is null ? null : _printer.LooksUnavailable ? $"{_printer.Name} looks unavailable ({_printer.StatusText ?? _printer.Status.ToString()}). You can still try, but the job may wait or fail."
        : _printer.Status is PrinterStatus.PaperProblem or PrinterStatus.NeedsAttention ? $"{_printer.Name} needs attention ({_printer.StatusText ?? _printer.Status.ToString()})." : null;
    public bool HasPrinterWarning => PrinterWarning is not null;

    public PrinterCapabilities Capabilities { get => _caps; private set { _caps = value; OnPropertyChanged(); OnPropertyChanged(nameof(Papers)); OnPropertyChanged(nameof(DuplexChoices)); OnPropertyChanged(nameof(DuplexOptions)); OnPropertyChanged(nameof(CanColor)); OnPropertyChanged(nameof(CanDuplex)); OnPropertyChanged(nameof(CanCollate)); OnPropertyChanged(nameof(MaxCopies)); } }
    public IReadOnlyList<PaperSize> Papers => _caps.Papers;
    public IReadOnlyList<DuplexMode> DuplexChoices => _caps.Duplex;
    public bool CanColor => _caps.SupportsColor;
    public bool CanDuplex => _caps.SupportsDuplex;
    public bool CanCollate => _caps.SupportsCollate && CopiesValue > 1;
    public int MaxCopies => Math.Max(1, _caps.MaxCopies);

    // ---- drop-down contents ----
    public IReadOnlyList<Choice<PageSelectionMode>> ModeChoices { get; } =
    [
        new("All pages", PageSelectionMode.All), new("Current page", PageSelectionMode.Current), new("Page range…", PageSelectionMode.Range),
        new("Odd pages only", PageSelectionMode.Odd), new("Even pages only", PageSelectionMode.Even),
    ];
    public IReadOnlyList<Choice<PrintOrientation>> OrientationChoices { get; } =
        [new("Automatic (from the first page)", PrintOrientation.Auto), new("Portrait", PrintOrientation.Portrait), new("Landscape", PrintOrientation.Landscape)];
    public IReadOnlyList<Choice<PrintColorMode>> ColorChoices { get; } = [new("Color", PrintColorMode.Color), new("Grayscale", PrintColorMode.Grayscale)];
    public IReadOnlyList<Choice<PrintScaling>> ScalingChoices { get; } =
        [new("Fit to page", PrintScaling.Fit), new("Actual size (100%)", PrintScaling.ActualSize), new("Shrink oversized pages only", PrintScaling.ShrinkOversized)];
    /// <summary>Only the two-sided modes the selected printer reported.</summary>
    public IReadOnlyList<Choice<DuplexMode>> DuplexOptions => _caps.Duplex.Select(d => new Choice<DuplexMode>(d switch
    {
        DuplexMode.LongEdge => "Two-sided, flip on long edge", DuplexMode.ShortEdge => "Two-sided, flip on short edge", _ => "One-sided",
    }, d)).ToList();
    public bool IsFit => _scaling == PrintScaling.Fit;
    public bool HasPageRangeError => PageRangeError is not null;
    public bool HasCopiesError => CopiesError is not null;

    // ---- settings (each change re-validates and schedules a preview) ----
    private PageSelectionMode _mode = PageSelectionMode.All;
    public PageSelectionMode Mode { get => _mode; set { if (SetProperty(ref _mode, value)) { OnPropertyChanged(nameof(IsRangeMode)); Changed(); } } }
    public bool IsRangeMode => _mode == PageSelectionMode.Range;
    public bool CanChooseCurrent => _pageCount >= 1;

    private string _rangeText = "";
    public string RangeText { get => _rangeText; set { if (SetProperty(ref _rangeText, value)) Changed(); } }

    private string _copiesText = "1";
    public string CopiesText { get => _copiesText; set { if (SetProperty(ref _copiesText, value)) { OnPropertyChanged(nameof(CanCollate)); Changed(); } } }
    public int CopiesValue => int.TryParse(_copiesText?.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;

    private bool _collate = true;
    public bool Collate { get => _collate; set { if (SetProperty(ref _collate, value)) Changed(); } }

    private PrintOrientation _orientation = PrintOrientation.Auto;
    public PrintOrientation Orientation { get => _orientation; set { if (SetProperty(ref _orientation, value)) Changed(); } }

    private PaperSize _paper = PaperSize.A4;
    public PaperSize Paper { get => _paper; set { if (value is not null && SetProperty(ref _paper, value)) Changed(); } }

    private PrintColorMode _color = PrintColorMode.Color;
    public PrintColorMode Color { get => _color; set { if (SetProperty(ref _color, value)) Changed(); } }

    private DuplexMode _duplex = DuplexMode.Off;
    public DuplexMode Duplex { get => _duplex; set { if (SetProperty(ref _duplex, value)) Changed(); } }

    private PrintScaling _scaling = PrintScaling.Fit;
    public PrintScaling Scaling { get => _scaling; set { if (SetProperty(ref _scaling, value)) { OnPropertyChanged(nameof(IsFit)); Changed(); } } }

    private bool _center = true;
    public bool Center { get => _center; set { if (SetProperty(ref _center, value)) Changed(); } }

    private bool _autoRotate = true;
    public bool AutoRotate { get => _autoRotate; set { if (SetProperty(ref _autoRotate, value)) Changed(); } }

    public PrintSettings Settings => new()
    {
        PrinterName = _printer?.Name, Mode = _mode, RangeText = _rangeText, Copies = CopiesValue, Collate = _collate && _caps.SupportsCollate || _collate && !_caps.DriverHandlesCopies,
        Orientation = _orientation, Paper = _paper, Color = _caps.SupportsColor ? _color : PrintColorMode.Grayscale,
        Duplex = _caps.SupportsDuplex ? _duplex : DuplexMode.Off, Scaling = _scaling, Center = _center, AutoRotate = _autoRotate,
    };

    // ---- validation ----
    public PageSelection Selection => PageSelector.Resolve(_mode, _rangeText, _currentPage, _pageCount);
    public string? PageRangeError => _mode == PageSelectionMode.Range ? Selection.Error : null;
    public string? CopiesError => CopiesValue < 1 ? "Enter a number of copies, 1 or more." : CopiesValue > MaxCopies ? $"This printer supports up to {MaxCopies} {(MaxCopies == 1 ? "copy" : "copies")}." : null;
    public string? ValidationError => SelectedPrinter is null ? "No printer is selected." : PageRangeError ?? Selection.Error ?? CopiesError;
    public bool CanPrint => State is PrintDialogState.Ready or PrintDialogState.Failed && ValidationError is null;
    public string Summary
    {
        get
        {
            var sel = Selection;
            if (!sel.IsValid) return "";
            var n = sel.Pages.Count; var copies = Math.Max(1, CopiesValue);
            var sides = Settings.Duplex != DuplexMode.Off ? (n + 1) / 2 : n;
            return $"{n} {(n == 1 ? "page" : "pages")}, {copies} {(copies == 1 ? "copy" : "copies")}, about {sides * copies} {(sides * copies == 1 ? "sheet" : "sheets")}";
        }
    }

    // ---- preview ----
    private PdfBitmap? _previewBitmap;
    public PdfBitmap? PreviewBitmap { get => _previewBitmap; private set => SetProperty(ref _previewBitmap, value); }
    private PagePlacement? _previewPlacement;
    public PagePlacement? PreviewPlacement { get => _previewPlacement; private set => SetProperty(ref _previewPlacement, value); }
    private double _sheetW = PaperSize.A4.WidthPoints, _sheetH = PaperSize.A4.HeightPoints;
    public double PreviewSheetWidth { get => _sheetW; private set => SetProperty(ref _sheetW, value); }
    public double PreviewSheetHeight { get => _sheetH; private set => SetProperty(ref _sheetH, value); }
    private PrintMargins _previewMargins = PrintMargins.None;
    public PrintMargins PreviewMargins { get => _previewMargins; private set => SetProperty(ref _previewMargins, value); }
    private int _previewIndex;
    public int PreviewIndex { get => _previewIndex; set { var v = Math.Clamp(value, 0, Math.Max(0, PreviewCount - 1)); if (SetProperty(ref _previewIndex, v)) { OnPropertyChanged(nameof(PreviewLabel)); RaisePreviewNav(); SchedulePreview(); } } }
    public int PreviewCount => Selection.IsValid ? Selection.Pages.Count : 0;
    public string PreviewLabel => PreviewCount == 0 ? "No pages" : $"Page {Selection.Pages[Math.Min(_previewIndex, PreviewCount - 1)]} (preview {Math.Min(_previewIndex, PreviewCount - 1) + 1} of {PreviewCount})";
    private bool _previewLoading;
    public bool PreviewLoading { get => _previewLoading; private set => SetProperty(ref _previewLoading, value); }
    private string? _previewError;
    public string? PreviewError { get => _previewError; private set => SetProperty(ref _previewError, value); }
    /// <summary>True when the page runs past the printable area (Actual size on a small sheet): the preview shows it clipped and the dialog says so.</summary>
    public bool PreviewClipped => _previewPlacement?.Clipped == true;

    // ---- progress ----
    private int _done, _total;
    public int PagesDone { get => _done; private set { if (SetProperty(ref _done, value)) OnPropertyChanged(nameof(ProgressText)); } }
    public int PagesTotal { get => _total; private set { if (SetProperty(ref _total, value)) OnPropertyChanged(nameof(ProgressText)); } }
    public string ProgressText => _total == 0 ? "" : $"Sending page {Math.Min(_done + 1, _total)} of {_total} to the printer";

    // ---- lifecycle ----
    public async Task InitializeAsync()
    {
        await LoadPrintersAsync();
    }

    public async Task LoadPrintersAsync()
    {
        _loadCts?.Cancel();
        var cts = _loadCts = new CancellationTokenSource(PrinterQueryTimeout);
        State = PrintDialogState.LoadingPrinters; Message = null; MessageIsError = false;
        IReadOnlyList<PrinterInfo> list;
        try { list = await _printers.GetPrintersAsync(cts.Token); }
        catch (OperationCanceledException) when (!_disposed)
        {
            if (!ReferenceEquals(_loadCts, cts)) return;
            Fail("Windows did not answer when asked for the list of printers. Check the Print Spooler service and try Refresh."); State = PrintDialogState.NoPrinters; return;
        }
        catch (PrintException ex) { Fail(ex.Message); State = PrintDialogState.NoPrinters; return; }
        catch (Exception) { Fail("The list of printers could not be read."); State = PrintDialogState.NoPrinters; return; }
        if (_disposed || !ReferenceEquals(_loadCts, cts)) return;
        var previous = _printer?.Name;
        Printers.Clear();
        foreach (var p in list.OrderByDescending(p => p.IsDefault).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase)) Printers.Add(p);
        if (Printers.Count == 0)
        {
            _printer = null; OnPropertyChanged(nameof(SelectedPrinter));
            Capabilities = PrinterCapabilities.Basic;
            Fail("No printers are installed. Add a printer in Windows Settings (Bluetooth & devices > Printers & scanners), then choose Refresh."); State = PrintDialogState.NoPrinters;
            Changed(); return;
        }
        State = PrintDialogState.Ready;
        _printer = null; // force reload even when the same name comes back
        SelectedPrinter = Printers.FirstOrDefault(p => p.Name == previous) ?? Printers.FirstOrDefault(p => p.IsDefault && !p.LooksUnavailable) ?? Printers.FirstOrDefault(p => !p.LooksUnavailable) ?? Printers.First();
    }

    private async Task LoadCapabilitiesAsync(PrinterInfo? printer)
    {
        var version = ++_capsVersion;
        if (printer is null) { Capabilities = PrinterCapabilities.Basic; Changed(); return; }
        PrinterCapabilities caps;
        try
        {
            using var cts = new CancellationTokenSource(PrinterQueryTimeout);
            caps = await _printers.GetCapabilitiesAsync(printer.Name, cts.Token);
        }
        catch (Exception ex) when (ex is OperationCanceledException or PrintException or InvalidOperationException or System.ComponentModel.Win32Exception or IOException)
        {
            if (version != _capsVersion || _disposed) return;
            caps = PrinterCapabilities.Basic;
            Fail($"{printer.Name} did not report its features, so only basic options are offered.");
            Message = _message; // keep as a notice
        }
        catch (Exception)
        {
            if (version != _capsVersion || _disposed) return;
            caps = PrinterCapabilities.Basic;
            Fail($"{printer.Name} did not report its features, so only basic options are offered.");
        }
        if (version != _capsVersion || _disposed) return;
        if (caps.Papers.Count == 0) caps = caps with { Papers = PrinterCapabilities.Basic.Papers };
        Capabilities = caps;
        // Keep choices the driver does not offer from lingering.
        var paper = caps.Papers.FirstOrDefault(p => p.Name == _paper.Name) ?? caps.DefaultPaper ?? caps.Papers[0];
        if (!caps.SupportsColor) Color = PrintColorMode.Grayscale;
        if (!caps.SupportsDuplex) Duplex = DuplexMode.Off; else if (!caps.Duplex.Contains(_duplex)) Duplex = DuplexMode.Off;
        _paper = paper; OnPropertyChanged(nameof(Paper));
        PreviewMargins = caps.MarginsFor(paper);
        if (CopiesValue > MaxCopies) CopiesText = MaxCopies.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!ReferenceEquals(_loadCts, null) && State == PrintDialogState.LoadingPrinters) State = PrintDialogState.Ready;
        if (State is PrintDialogState.Failed) State = PrintDialogState.Ready;
        Changed();
    }

    private void Fail(string message) { Message = message; MessageIsError = true; }

    private void Changed()
    {
        if (_disposed) return;
        OnPropertyChanged(nameof(Selection)); OnPropertyChanged(nameof(PageRangeError)); OnPropertyChanged(nameof(CopiesError)); OnPropertyChanged(nameof(HasPageRangeError)); OnPropertyChanged(nameof(HasCopiesError));
        OnPropertyChanged(nameof(ValidationError)); OnPropertyChanged(nameof(CanPrint)); OnPropertyChanged(nameof(Summary));
        OnPropertyChanged(nameof(PreviewCount)); OnPropertyChanged(nameof(PreviewLabel)); OnPropertyChanged(nameof(CanCollate)); OnPropertyChanged(nameof(Settings));
        if (_previewIndex >= PreviewCount) { _previewIndex = Math.Max(0, PreviewCount - 1); OnPropertyChanged(nameof(PreviewIndex)); }
        RaiseCommands();
        SchedulePreview();
    }

    private void RaiseCommands() { PrintCommand.RaiseCanExecuteChanged(); CancelCommand.RaiseCanExecuteChanged(); RefreshPrintersCommand.RaiseCanExecuteChanged(); RaisePreviewNav(); }
    private void RaisePreviewNav() { PreviousPreviewCommand.RaiseCanExecuteChanged(); NextPreviewCommand.RaiseCanExecuteChanged(); }

    // ---- preview rendering: one page, debounced, latest request wins ----
    private void SchedulePreview()
    {
        if (_disposed) return;
        _previewCts?.Cancel();
        var sel = Selection;
        if (!sel.IsValid || _printer is null) { PreviewBitmap = null; PreviewPlacement = null; PreviewError = null; PreviewLoading = false; return; }
        var cts = _previewCts = new CancellationTokenSource();
        _ = RenderPreviewAsync(++_previewVersion, sel.Pages[Math.Min(_previewIndex, sel.Pages.Count - 1)], Settings, cts.Token);
    }

    /// <summary>Test hook: completes when the most recent preview request has finished (or been replaced).</summary>
    public Task PreviewIdle => _previewTask;
    private Task _previewTask = Task.CompletedTask;

    private Task RenderPreviewAsync(int version, int page, PrintSettings s, CancellationToken ct) => _previewTask = RenderPreviewCoreAsync(version, page, s, ct);

    private async Task RenderPreviewCoreAsync(int version, int page, PrintSettings s, CancellationToken ct)
    {
        PreviewLoading = true; PreviewError = null;
        try
        {
            if (PreviewDelay > TimeSpan.Zero) await Task.Delay(PreviewDelay, ct);
            var size = await _pdf.GetPageSizeAsync(_handle, page - 1);
            // The sheet is shaped by the first page of the whole print job, as in the real job, so the preview matches what will come out.
            var firstPage = Selection.Pages[0];
            var first = firstPage == page ? size : await _pdf.GetPageSizeAsync(_handle, firstPage - 1);
            if (ct.IsCancellationRequested || version != _previewVersion) return;
            var (sw, sh, landscape) = PrintLayout.Sheet(s.Paper, s.Orientation, first.WidthPoints, first.HeightPoints);
            var margins = _caps.MarginsFor(s.Paper);
            var placement = PrintLayout.Place(size.WidthPoints, size.HeightPoints, sw, sh, landscape, margins, s.Scaling, s.Center, s.AutoRotate);
            var bitmap = await _pdf.RenderPageAsync(_handle, page - 1, PrintLayout.EngineScale(placement, Math.Min(PreviewDpi, Math.Max(36, PrintLayout.RenderDpi(placement)))), placement.QuarterTurns);
            if (ct.IsCancellationRequested || version != _previewVersion) return;
            PreviewSheetWidth = sw; PreviewSheetHeight = sh; PreviewMargins = margins; PreviewPlacement = placement; PreviewBitmap = bitmap;
            OnPropertyChanged(nameof(PreviewClipped));
        }
        catch (OperationCanceledException) { }
        catch (PdfWorkerException ex)
        {
            if (version == _previewVersion) { PreviewBitmap = null; PreviewError = PdfPrintPageSource.Translate(ex).Message; }
        }
        catch (Exception)
        {
            if (version == _previewVersion) { PreviewBitmap = null; PreviewError = "The preview could not be drawn."; }
        }
        finally { if (version == _previewVersion) PreviewLoading = false; }
    }

    // ---- printing ----
    public async Task PrintAsync()
    {
        if (!CanPrint || _printer is null) return;
        var settings = Settings;
        var selection = Selection;
        var caps = _caps;
        var plan = PrintPlan.Build(selection.Pages, settings.Copies, settings.Collate, caps.DriverHandlesCopies, out var planError);
        if (planError is not null) { Fail(planError); return; }
        _previewCts?.Cancel();
        var cts = _jobCts = new CancellationTokenSource();
        Message = null; MessageIsError = false; Volatile.Write(ref _reported, 0); PagesDone = 0; PagesTotal = plan.Count;
        State = PrintDialogState.Printing;
        PrintResult result;
        try
        {
            var source = await PdfPrintPageSource.CreateAsync(_pdf, _handle, plan, settings, caps);
            var request = new PrintJobRequest(_documentName, settings, caps, source, caps.DriverHandlesCopies ? settings.Copies : 1);
            var progress = new ProgressSink(this);
            result = await _jobs.PrintAsync(request, progress, cts.Token);
        }
        catch (OperationCanceledException) { result = new PrintResult(PrintOutcome.Cancelled); }
        catch (PrintException ex) { result = new PrintResult(PrintOutcome.Failed, ex.Message); }
        catch (PdfWorkerException ex) { result = new PrintResult(PrintOutcome.Failed, PdfPrintPageSource.Translate(ex).Message); }
        catch (Exception) { result = new PrintResult(PrintOutcome.Failed, "Printing failed. Nothing was sent to the printer, or the job was removed."); }
        finally { if (_jobCts == cts) _jobCts = null; cts.Dispose(); }
        ApplyProgress();   // final value, on the caller's (UI) thread, whatever happened to queued updates

        switch (result.Outcome)
        {
            case PrintOutcome.Submitted:
                Message = result.Message ?? $"Sent to {_printer?.Name}. Check the printer's queue if nothing comes out."; MessageIsError = false;
                State = PrintDialogState.Done; CloseRequested?.Invoke(true); break;
            case PrintOutcome.Cancelled:
                Message = "Printing was cancelled. No pages were sent to the printer."; MessageIsError = false; State = PrintDialogState.Ready; SchedulePreview(); break;
            default:
                Fail(result.Message ?? "Printing failed."); State = PrintDialogState.Failed; SchedulePreview(); break;
        }
    }

    /// <summary>
    /// Receives progress from the job thread (the STA print thread in the app). The value is recorded at once with an atomic maximum, so it is never lost
    /// and never goes backwards however the reports are scheduled; only the UI-bound property update is handed to the dispatcher, one pending update at a time.
    /// </summary>
    private sealed class ProgressSink(PrintViewModel owner) : IProgress<int>
    {
        public void Report(int pagesDone) => owner.OnReported(pagesDone);
    }

    private void OnReported(int n)
    {
        int current;
        do { current = Volatile.Read(ref _reported); if (n <= current) return; }
        while (Interlocked.CompareExchange(ref _reported, n, current) != current);
        if (Interlocked.Exchange(ref _notifyPending, 1) == 0) _ui.Post(ApplyProgress);
    }

    private void ApplyProgress()
    {
        Volatile.Write(ref _notifyPending, 0);   // cleared first: a report that arrives from here on queues a new update
        if (_disposed) return;
        var n = Volatile.Read(ref _reported);
        if (n > PagesDone) PagesDone = n;
    }

    public void Cancel()
    {
        if (State == PrintDialogState.Printing) { _jobCts?.Cancel(); Message = "Cancelling…"; return; }
        _loadCts?.Cancel();
        CloseRequested?.Invoke(false);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _previewCts?.Cancel(); _jobCts?.Cancel(); _loadCts?.Cancel();
        _previewCts?.Dispose();
        PreviewBitmap = null;
    }
}
