using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Mvvm;

namespace PocketPDF.Presentation.Viewer;

public enum ViewerState { NotOpened, Opening, Ready, NeedsPassword, Failed, Closed, Locked }

/// <summary>
/// Everything the page viewer does, with no UI types: it talks to <see cref="IPdfDocumentService"/> (PDFium lives only in the worker),
/// lays pages out, keeps a bounded bitmap cache and renders only what is on or near the screen. One background pump sends one request
/// at a time and never cancels a request that is already running (cancelling one would cost the worker), it simply stops asking for
/// work that is no longer wanted. All state changes take <see cref="_lock"/>; in the app everything runs on the UI thread.
/// </summary>
public sealed partial class PdfViewerViewModel : ObservableObject, IAsyncDisposable
{
    public const double ThumbnailItemHeight = 168;
    public const int ThumbnailPixelWidth = 120;
    public const long PageCacheBytes = 256L * 1024 * 1024;
    public const long ThumbnailCacheBytes = 48L * 1024 * 1024;

    private readonly object _lock = new();
    private readonly IPdfDocumentService _service;
    private readonly string _path;
    private readonly IAppLog _log;
    private readonly TimeProvider _time;
    private readonly BitmapCache _cache = new(PageCacheBytes);
    private readonly BitmapCache _thumbCache = new(ThumbnailCacheBytes);
    private readonly HashSet<RenderKey> _failed = [];
    private readonly Dictionary<RenderKey, string> _failedText = [];
    private readonly Dictionary<int, PageSlotViewModel> _slots = [];
    private SemaphoreSlim _wake = new(0);
    private (double W, double H)?[] _sizes = [];
    private PdfDocumentHandle? _handle;
    private PageLayout _layout = new([], 0, 1, 0);
    private Task? _pump;
    private bool _disposed;
    private int _openVersion;

    private ViewerState _state = ViewerState.NotOpened;
    private string? _message;
    private int _pageCount, _currentIndex, _turns;
    private double _zoom = 1.0, _vpWidth, _vpHeight, _offset, _deviceScale = 1.0;
    private ZoomMode _zoomMode = ZoomMode.FitWidth;
    private ViewMode _viewMode = ViewMode.Continuous;
    private DateTimeOffset _renderNotBefore;
    private string _pageInput = "1";
    private int _thumbFirst, _thumbLast = -1;

    public PdfViewerViewModel(IPdfDocumentService service, string path, IAppLog log, TimeProvider? time = null)
    {
        (_service, _path, _log, _time) = (service, path, log, time ?? TimeProvider.System);
        InitializeOutlineCommands();
        NextPageCommand = new RelayCommand(() => GoToPage(CurrentPage + 1), () => IsReady && CurrentPage < PageCount);
        PreviousPageCommand = new RelayCommand(() => GoToPage(CurrentPage - 1), () => IsReady && CurrentPage > 1);
        FirstPageCommand = new RelayCommand(() => GoToPage(1), () => IsReady);
        LastPageCommand = new RelayCommand(() => GoToPage(PageCount), () => IsReady);
        ZoomInCommand = new RelayCommand(() => SetZoom(ViewerMath.NextZoomIn(Zoom), ZoomMode.Custom), () => IsReady);
        ZoomOutCommand = new RelayCommand(() => SetZoom(ViewerMath.NextZoomOut(Zoom), ZoomMode.Custom), () => IsReady);
        ActualSizeCommand = new RelayCommand(() => SetZoom(1.0, ZoomMode.Custom), () => IsReady);
        FitWidthCommand = new RelayCommand(() => SetZoom(Zoom, ZoomMode.FitWidth), () => IsReady);
        FitPageCommand = new RelayCommand(() => SetZoom(Zoom, ZoomMode.FitPage), () => IsReady);
        RotateRightCommand = new RelayCommand(() => Rotate(1), () => IsReady);
        RotateLeftCommand = new RelayCommand(() => Rotate(3), () => IsReady);
        ToggleViewModeCommand = new RelayCommand(() => SetViewMode(ViewMode == ViewMode.Continuous ? ViewMode.SinglePage : ViewMode.Continuous), () => IsReady);
        GoToInputCommand = new RelayCommand(GoToInput, () => IsReady);
        SearchCommand = new AsyncRelayCommand(_ => SearchAsync(), ex => _log.Error("Search failed unexpectedly", ex));
        NextMatchCommand = new RelayCommand(() => MoveMatch(1), () => MatchCount > 0);
        PreviousMatchCommand = new RelayCommand(() => MoveMatch(-1), () => MatchCount > 0);
        ClearSearchCommand = new RelayCommand(ClearSearch);
        SubmitPasswordCommand = new AsyncRelayCommand(p => SubmitPasswordAsync(p as string), ex => _log.Error("Opening a protected document failed unexpectedly", ex));
        CancelPasswordCommand = new RelayCommand(CancelPassword, () => _state == ViewerState.NeedsPassword);
        EnterPasswordCommand = new RelayCommand(EnterPassword, () => _state == ViewerState.Locked);
        CloseCommand = new RelayCommand(() => CloseRequested?.Invoke(this));
        ReopenCommand = new AsyncRelayCommand(_ => OpenAsync(null), ex => _log.Error("Reopening failed unexpectedly", ex));
    }

    // ---------------------------------------------------------------- state

    public ViewerState State { get => _state; private set { if (SetProperty(ref _state, value)) { OnPropertyChanged(nameof(IsReady)); OnPropertyChanged(nameof(IsBusy)); OnPropertyChanged(nameof(NeedsPassword)); OnPropertyChanged(nameof(IsLocked)); OnPropertyChanged(nameof(OpenFailed)); OnPropertyChanged(nameof(HasProblem)); OnPropertyChanged(nameof(CanReopen)); RaiseCommandStates(); } } }
    public bool IsReady => _state == ViewerState.Ready;
    /// <summary>The open document's handle while the viewer is ready; null otherwise. Printing uses it to ask the worker for pages without a second open.</summary>
    public PdfDocumentHandle? Handle { get { lock (_lock) return IsReady ? _handle : null; } }
    public bool IsBusy => _state == ViewerState.Opening;
    public bool NeedsPassword => _state == ViewerState.NeedsPassword;
    /// <summary>The user chose not to enter the password. The document stays closed; the tab offers to ask again or to close.</summary>
    public bool IsLocked => _state == ViewerState.Locked;
    /// <summary>The document could not be opened or the engine lost it (not the password and not the page-level errors).</summary>
    public bool OpenFailed => _state == ViewerState.Failed;
    public bool HasProblem => _state is ViewerState.Failed or ViewerState.NeedsPassword or ViewerState.Locked;
    /// <summary>A short heading for the message card (what happened), separate from the longer explanation in <see cref="Message"/>.</summary>
    public string? MessageTitle { get => _messageTitle; private set => SetProperty(ref _messageTitle, value); }
    private string? _messageTitle;
    /// <summary>The loading, password or error text for the current state. Null when pages are showing normally.</summary>
    public string? Message { get => _message; private set { if (SetProperty(ref _message, value)) OnPropertyChanged(nameof(HasMessage)); } }
    public bool HasMessage => _message is not null;
    /// <summary>True when the engine stopped (not when the file itself is bad), so reopening can help.</summary>
    public bool CanReopen => _state == ViewerState.Failed && _canReopen;
    private bool _canReopen;
    private bool _showThumbnails = true;
    public bool ShowThumbnails { get => _showThumbnails; set => SetProperty(ref _showThumbnails, value); }
    /// <summary>Label of the button that switches the view mode: it names the mode you would switch to.</summary>
    public string ViewModeText => IsContinuous ? "Single page" : "Continuous";

    public int PageCount { get => _pageCount; private set { if (SetProperty(ref _pageCount, value)) { OnPropertyChanged(nameof(PageCountText)); OnPropertyChanged(nameof(PageStatusText)); } } }
    public string PageCountText => PageCount.ToString(CultureInfo.CurrentCulture);
    /// <summary>1-based page number.</summary>
    public int CurrentPage => _currentIndex + 1;
    public string PageStatusText => PageCount == 0 ? "" : $"Page {CurrentPage} of {PageCount}";
    public string PageInput { get => _pageInput; set => SetProperty(ref _pageInput, value); }

    public double Zoom { get => _zoom; private set { if (SetProperty(ref _zoom, value)) { OnPropertyChanged(nameof(ZoomText)); } } }
    public string ZoomText => $"{Math.Round(Zoom * 100).ToString(CultureInfo.CurrentCulture)}%";
    public ZoomMode ZoomMode { get => _zoomMode; private set { if (SetProperty(ref _zoomMode, value)) { OnPropertyChanged(nameof(IsFitWidth)); OnPropertyChanged(nameof(IsFitPage)); } } }
    public bool IsFitWidth => ZoomMode == ZoomMode.FitWidth;
    public bool IsFitPage => ZoomMode == ZoomMode.FitPage;
    public ViewMode ViewMode { get => _viewMode; private set { if (SetProperty(ref _viewMode, value)) { OnPropertyChanged(nameof(IsContinuous)); OnPropertyChanged(nameof(ViewModeText)); } } }
    public bool IsContinuous => ViewMode == ViewMode.Continuous;
    /// <summary>Clockwise quarter turns applied to every page (0-3).</summary>
    public int RotationTurns => _turns;

    public double ExtentWidth { get; private set; }
    public double ExtentHeight { get; private set; }
    public ObservableCollection<PageSlotViewModel> Slots { get; } = [];
    public ObservableCollection<ThumbnailViewModel> Thumbnails { get; } = [];
    public double VerticalOffset => _offset;

    /// <summary>Raised when the viewer wants the scroll position changed (page navigation, zoom anchoring, search). The view applies it and reports back through <see cref="SetViewport"/>.</summary>
    public event Action<double>? ScrollRequested;
    /// <summary>Raised when the thumbnail strip should show this page.</summary>
    public event Action<double>? ThumbnailScrollRequested;

    public ICommand NextPageCommand { get; }
    public ICommand PreviousPageCommand { get; }
    public ICommand FirstPageCommand { get; }
    public ICommand LastPageCommand { get; }
    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand ActualSizeCommand { get; }
    public ICommand FitWidthCommand { get; }
    public ICommand FitPageCommand { get; }
    public ICommand RotateRightCommand { get; }
    public ICommand RotateLeftCommand { get; }
    public ICommand ToggleViewModeCommand { get; }
    public ICommand GoToInputCommand { get; }
    public ICommand SearchCommand { get; }
    public ICommand NextMatchCommand { get; }
    public ICommand PreviousMatchCommand { get; }
    public ICommand ClearSearchCommand { get; }
    public ICommand SubmitPasswordCommand { get; }
    public ICommand ReopenCommand { get; }
    /// <summary>Leaves the password prompt without opening the document.</summary>
    public ICommand CancelPasswordCommand { get; }
    /// <summary>Shows the password prompt again after it was cancelled.</summary>
    public ICommand EnterPasswordCommand { get; }
    /// <summary>Asks the owner of this viewer (the tab) to close it. Closing the document in the engine happens through <see cref="DisposeAsync"/>.</summary>
    public ICommand CloseCommand { get; }
    public event Action<PdfViewerViewModel>? CloseRequested;

    /// <summary>
    /// An empty password never goes to the engine: the prompt stays and says what is missing. Only one submission runs at a time, so a double
    /// click or a repeated Enter cannot open the document twice or use up attempts. The password lives in this call and the one below, and is neither stored nor logged.
    /// </summary>
    private async Task SubmitPasswordAsync(string? password)
    {
        if (_state != ViewerState.NeedsPassword) return;
        if (string.IsNullOrEmpty(password)) { MessageTitle = "Password required"; Message = "Enter the password to open this document."; return; }
        await OpenAsync(password);
    }

    private void CancelPassword()
    {
        lock (_lock)
        {
            if (_disposed || _state != ViewerState.NeedsPassword) return;
            MessageTitle = "Document is locked";
            Message = "This document is password protected and has not been opened. Nothing was changed.";
            State = ViewerState.Locked;
        }
    }

    private void EnterPassword()
    {
        lock (_lock)
        {
            if (_disposed || _state != ViewerState.Locked) return;
            MessageTitle = "Password required";
            Message = PasswordPrompt;
            State = ViewerState.NeedsPassword;
        }
    }

    private const string PasswordPrompt = "This PDF is password protected. Enter the password to view it. The password is used only to open this document and is not saved.";

    /// <summary>How long after a zoom or rotation change the viewer waits before it renders at the new scale. A burst of Ctrl+wheel steps renders once. Zero in tests.</summary>
    public TimeSpan RenderDebounce { get; set; } = TimeSpan.FromMilliseconds(150);

    /// <summary>Render requests sent so far (test and diagnostics aid).</summary>
    public int RenderRequests { get; private set; }

    private void RaiseCommandStates()
    {
        foreach (var c in new object[] { CancelPasswordCommand, EnterPasswordCommand, NextPageCommand, PreviousPageCommand, FirstPageCommand, LastPageCommand, ZoomInCommand, ZoomOutCommand, ActualSizeCommand, FitWidthCommand, FitPageCommand, RotateRightCommand, RotateLeftCommand, ToggleViewModeCommand, GoToInputCommand, NextMatchCommand, PreviousMatchCommand })
            (c as RelayCommand)?.RaiseCanExecuteChanged();
    }

    // ---------------------------------------------------------------- opening and closing

    /// <summary>Opens (or re-opens) the document. A wrong or missing password leaves the viewer asking for one; other failures show a plain message.</summary>
    public async Task OpenAsync(string? password = null)
    {
        int version;
        PdfDocumentHandle? old;
        lock (_lock)
        {
            if (_disposed) return;
            version = ++_openVersion;
            var oldWake = _wake; _wake = new SemaphoreSlim(0); oldWake.Release();   // an earlier render loop wakes, sees it is out of date and ends
            old = _handle; _handle = null;
            ResetDocumentState();
            State = ViewerState.Opening;
            MessageTitle = "Opening document";
            Message = "Opening document…";
        }
        if (old is { } oldHandle) await TryCloseAsync(oldHandle);
        try
        {
            var info = await _service.OpenAsync(_path, password);
            (double W, double H) first;
            try { first = await FirstPageSizeAsync(info); }
            catch { await TryCloseAsync(info.Handle); throw; }
            lock (_lock)
            {
                if (_disposed || version != _openVersion) { _ = TryCloseAsync(info.Handle); return; }
                _handle = info.Handle;
                PageCount = info.PageCount;
                _sizes = new (double W, double H)?[PageCount];
                _sizes[0] = first;
                for (var i = 0; i < PageCount; i++) Thumbnails.Add(new ThumbnailViewModel(i, p => GoToPage(p + 1)));
                _currentIndex = 0;
                Message = null; MessageTitle = null;
                State = ViewerState.Ready;
                UpdateThumbnailSelection();
                Relayout(keepAnchor: false);
                BeginOutlineLoad(version, info.Handle);
                { var wake = _wake; // In the app the pump runs on the UI thread's context (every await returns there), because it changes the page and thumbnail
                  // collections the window is bound to. It never blocks: the real work happens in the worker process. Without a context (tests) it uses the thread pool.
                  _pump = SynchronizationContext.Current is null ? Task.Run(() => PumpAsync(version, wake)) : PumpAsync(version, wake); }
                Wake();
            }
        }
        catch (PdfWorkerException ex) when (ex.Code is PdfErrorCode.PasswordRequiredOrIncorrect or PdfErrorCode.PasswordRequired or PdfErrorCode.PasswordIncorrect)
        {
            lock (_lock)
            {
                if (_disposed || version != _openVersion) return;
                State = ViewerState.NeedsPassword;
                MessageTitle = "Password required";
                Message = password is null ? PasswordPrompt : "The password is not correct. Try again.";
            }
        }
        catch (PdfWorkerException ex)
        {
            lock (_lock)
            {
                if (_disposed || version != _openVersion) return;
                _canReopen = ViewerMessages.IsRetryable(ex.Code);
                State = ViewerState.Failed;
                MessageTitle = ViewerMessages.TitleFor(ex.Code);
                Message = ViewerMessages.ForOpen(ex.Code);
            }
            _log.Warn($"The viewer could not open a document: {ex.Code}");
        }
        catch (ObjectDisposedException) { }
    }

    private async Task<(double W, double H)> FirstPageSizeAsync(PdfDocumentInfo info)
    {
        if (info.PageCount < 1) throw new PdfWorkerException(PdfErrorCode.NotPdfOrDamaged, "The document has no pages.");
        var s = await _service.GetPageSizeAsync(info.Handle, 0);
        if (!(s.WidthPoints > 0 && s.HeightPoints > 0)) throw new PdfWorkerException(PdfErrorCode.NotPdfOrDamaged, "The first page has no usable size.");
        return (s.WidthPoints, s.HeightPoints);
    }

    private void ResetDocumentState()
    {
        _failed.Clear(); _failedText.Clear(); _cache.Clear(); _thumbCache.Clear(); _slots.Clear();
        Slots.Clear(); Thumbnails.Clear();
        _sizes = []; PageCount = 0; _currentIndex = 0; _layout = new([], 0, 1, 0);
        ExtentWidth = ExtentHeight = 0; _offset = 0; _thumbFirst = 0; _thumbLast = -1;
        ResetSearchState();
        ResetOutlineState();
        OnPropertyChanged(nameof(CurrentPage)); OnPropertyChanged(nameof(PageStatusText)); OnPropertyChanged(nameof(ExtentWidth)); OnPropertyChanged(nameof(ExtentHeight));
    }

    private async Task TryCloseAsync(PdfDocumentHandle handle)
    {
        try { await _service.CloseAsync(handle); }
        catch (Exception ex) when (ex is PdfWorkerException or ObjectDisposedException or OperationCanceledException) { _log.Warn("Closing a document in the PDF engine reported a problem"); }
    }

    /// <summary>Stops the pump, waits for the request that is running (bounded by the client's own timeouts), then closes the document in the worker.</summary>
    public async ValueTask DisposeAsync()
    {
        PdfDocumentHandle? handle; Task? pump;
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true; _openVersion++;
            handle = _handle; _handle = null; pump = _pump;
            _searchCts?.Cancel();
            State = ViewerState.Closed;
        }
        Wake();
        if (pump is not null) { try { await pump; } catch (Exception ex) { _log.Warn($"The viewer's render loop ended with {ex.GetType().Name}"); } }
        if (handle is { } closing) await TryCloseAsync(closing);
        lock (_lock) { _cache.Clear(); _thumbCache.Clear(); _slots.Clear(); Slots.Clear(); }
    }

    // ---------------------------------------------------------------- viewport

    /// <summary>Called by the view whenever its size or scroll position changes. Device scale is the monitor's pixels per display unit.</summary>
    public void SetViewport(double width, double height, double verticalOffset, double deviceScale = 1.0)
    {
        lock (_lock)
        {
            if (_disposed) return;
            var sizeChanged = Math.Abs(width - _vpWidth) > 0.5 || Math.Abs(height - _vpHeight) > 0.5;
            var scaleChanged = Math.Abs(deviceScale - _deviceScale) > 0.001 && deviceScale > 0;
            _vpWidth = width; _vpHeight = height; _offset = Math.Max(0, verticalOffset);
            if (scaleChanged) { _deviceScale = deviceScale; _renderNotBefore = _time.GetUtcNow() + RenderDebounce; }
            if (!IsReady) return;
            if (sizeChanged || scaleChanged) Relayout(keepAnchor: true);
            else UpdateVisible();
        }
    }

    // ---------------------------------------------------------------- layout

    private (double W, double H) SizeOf(int page) => _sizes[page] ?? _sizes[0] ?? (612, 792);
    private double PixelsPerPoint => Zoom * ViewerMath.UnitsPerPointAt100;
    private IReadOnlyList<int> LayoutPages() => ViewMode == ViewMode.Continuous ? Enumerable.Range(0, PageCount).ToArray() : [_currentIndex];
    private int LayoutIndex(int page) => ViewMode == ViewMode.Continuous ? page : 0;

    /// <summary>Rebuilds positions. Keeps the page and the fraction of it at the top of the view fixed, so a zoom, rotation or newly known page size does not make the text jump.</summary>
    private void Relayout(bool keepAnchor)
    {
        if (PageCount == 0) return;
        int anchorPage = _currentIndex; double fraction = 0;
        if (keepAnchor && ViewMode == ViewMode.Continuous && _layout.Count == PageCount)
        {
            anchorPage = _layout.PageAt(_offset + 1);
            fraction = Math.Clamp((_offset - _layout.Top(anchorPage)) / _layout.Height(anchorPage), 0, 1);
        }
        if (ZoomMode != ZoomMode.Custom && _vpWidth > 0)
        {
            var (w, h) = SizeOf(_currentIndex);
            Zoom = ZoomMode == ZoomMode.FitWidth ? ViewerMath.FitWidthZoom(w, h, _turns, _vpWidth) : ViewerMath.FitPageZoom(w, h, _turns, _vpWidth, _vpHeight);
        }
        var pages = LayoutPages();
        _layout = new PageLayout(pages.Select(SizeOf).ToArray(), _turns, PixelsPerPoint, _vpWidth);
        ExtentWidth = _layout.ExtentWidth; ExtentHeight = _layout.ExtentHeight;
        OnPropertyChanged(nameof(ExtentWidth)); OnPropertyChanged(nameof(ExtentHeight));
        if (keepAnchor && ViewMode == ViewMode.Continuous)
        {
            var target = _layout.Top(anchorPage) + fraction * _layout.Height(anchorPage);
            if (Math.Abs(target - _offset) > 0.5) { _offset = target; ScrollRequested?.Invoke(target); }
        }
        UpdateVisible();
    }

    /// <summary>Creates, moves and drops page slots for the pages near the view, and works out the current page.</summary>
    private void UpdateVisible()
    {
        if (_layout.Count == 0) return;
        var margin = Math.Max(_vpHeight, 200);
        var (first, last) = ViewMode == ViewMode.Continuous ? _layout.Visible(_offset, _vpHeight, margin, margin) : (0, 0);
        var keep = new HashSet<int>();
        var pages = LayoutPages();
        for (var li = first; li <= last && li < pages.Count; li++)
        {
            var page = pages[li];
            keep.Add(page);
            if (!_slots.TryGetValue(page, out var slot)) { slot = new PageSlotViewModel(page); _slots[page] = slot; Slots.Add(slot); }
            var changed = slot.Width != _layout.Width(li) || slot.Height != _layout.Height(li);
            slot.X = _layout.Left(li); slot.Y = _layout.Top(li); slot.Width = _layout.Width(li); slot.Height = _layout.Height(li);
            AssignBitmap(slot);
            if (changed) UpdateHighlights(slot);
        }
        foreach (var page in _slots.Keys.Where(p => !keep.Contains(p)).ToArray())
        {
            Slots.Remove(_slots[page]); _slots.Remove(page);   // off screen: the slot goes, the cached bitmap stays until the cache needs the room
        }
        if (ViewMode == ViewMode.Continuous && _layout.Count == PageCount && !_navigating)
        {
            var current = _layout.MostVisible(_offset, _vpHeight);
            if (current != _currentIndex) SetCurrentIndex(current);
        }
        Wake();
    }

    private bool _navigating;

    private void SetCurrentIndex(int index)
    {
        _currentIndex = index;
        PageInput = (index + 1).ToString(CultureInfo.CurrentCulture);
        OnPropertyChanged(nameof(CurrentPage)); OnPropertyChanged(nameof(PageStatusText));
        UpdateThumbnailSelection();
        UpdateActiveOutline();
        RaiseCommandStates();
    }

    private void UpdateThumbnailSelection()
    {
        for (var i = 0; i < Thumbnails.Count; i++) Thumbnails[i].IsSelected = i == _currentIndex;
        if (Thumbnails.Count > 0) ThumbnailScrollRequested?.Invoke(_currentIndex * ThumbnailItemHeight);
    }

    private void AssignBitmap(PageSlotViewModel slot)
    {
        var (w, h) = SizeOf(slot.PageIndex);
        var key = KeyFor(slot.PageIndex, w, h);
        if (_failed.Contains(key) && !_cache.Contains(key)) { slot.Error = _failedText.GetValueOrDefault(key) ?? ViewerMessages.ForPage(PdfErrorCode.RenderFailed); return; }
        slot.Error = null;
        slot.Bitmap = _cache.TryGet(key) ?? _cache.TryGetAnyScale(slot.PageIndex, _turns) ?? slot.Bitmap;
    }

    private double WantedScale(double w, double h) => ViewerMath.RenderScale(w, h, _turns, PixelsPerPoint * _deviceScale);
    private RenderKey KeyFor(int page, double w, double h) => RenderKey.For(page, _turns, WantedScale(w, h));

    // ---------------------------------------------------------------- navigation, zoom, rotation

    public void GoToPage(int page1Based)
    {
        lock (_lock)
        {
            if (!IsReady) return;
            var index = Math.Clamp(page1Based, 1, PageCount) - 1;
            ScrollToPage(index, 0);
        }
    }

    /// <summary>Makes <paramref name="index"/> current and scrolls so that y (display units from the page top) is about a third down the view.</summary>
    private void ScrollToPage(int index, double yInPage)
    {
        _navigating = true;
        try
        {
            if (ViewMode == ViewMode.Continuous)
            {
                var target = Math.Max(0, _layout.Top(index) - ViewerMath.Margin + (yInPage > 0 ? Math.Max(0, yInPage - _vpHeight / 3) : 0));
                SetCurrentIndex(index);
                _offset = target;
                ScrollRequested?.Invoke(target);
                UpdateVisible();
            }
            else
            {
                SetCurrentIndex(index);
                Relayout(keepAnchor: false);
                _offset = Math.Max(0, yInPage - _vpHeight / 3);
                ScrollRequested?.Invoke(_offset);
                UpdateVisible();
            }
        }
        finally { _navigating = false; }
    }

    private void GoToInput()
    {
        if (int.TryParse(PageInput?.Trim(), NumberStyles.Integer, CultureInfo.CurrentCulture, out var n) && n >= 1 && n <= PageCount) { GoToPage(n); return; }
        PageInput = CurrentPage.ToString(CultureInfo.CurrentCulture);
        Message = $"Enter a page number from 1 to {PageCount}.";
        SearchStatus = Message;
    }

    public void SetZoom(double zoom, ZoomMode mode)
    {
        lock (_lock)
        {
            if (!IsReady) return;
            ZoomMode = mode;
            if (mode == ZoomMode.Custom) Zoom = ViewerMath.ClampZoom(zoom);
            _renderNotBefore = _time.GetUtcNow() + RenderDebounce;
            Relayout(keepAnchor: true);
        }
    }

    private void Rotate(int quarterTurns)
    {
        lock (_lock)
        {
            if (!IsReady) return;
            _turns = (_turns + quarterTurns) % 4;
            OnPropertyChanged(nameof(RotationTurns));
            _renderNotBefore = _time.GetUtcNow() + RenderDebounce;
            foreach (var t in Thumbnails) t.Bitmap = _thumbCache.TryGetAnyScale(t.PageIndex, _turns);
            Relayout(keepAnchor: true);
            foreach (var s in _slots.Values) UpdateHighlights(s);
        }
    }

    private void SetViewMode(ViewMode mode)
    {
        lock (_lock)
        {
            if (!IsReady || mode == ViewMode) return;
            var page = _currentIndex;
            ViewMode = mode;
            foreach (var s in _slots.Values) { }
            Slots.Clear(); _slots.Clear();
            Relayout(keepAnchor: false);
            ScrollToPage(page, 0);
        }
    }

    // ---------------------------------------------------------------- thumbnails

    /// <summary>Called by the thumbnail strip with its scroll offset and height. Only the thumbnails in view (plus two either side) are rendered.</summary>
    public void SetThumbnailViewport(double offset, double height)
    {
        lock (_lock)
        {
            if (!IsReady) return;
            _thumbFirst = Math.Max(0, (int)Math.Floor(offset / ThumbnailItemHeight) - 2);
            _thumbLast = Math.Min(PageCount - 1, (int)Math.Ceiling((offset + height) / ThumbnailItemHeight) + 2);
            Wake();
        }
    }
}
