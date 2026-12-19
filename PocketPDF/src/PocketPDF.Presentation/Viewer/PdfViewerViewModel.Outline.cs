using System.Windows.Input;
using PocketPDF.Core.Pdf;
using PocketPDF.Presentation.Mvvm;

namespace PocketPDF.Presentation.Viewer;

/// <summary>
/// Bookmarks (outline) for one document. Each viewer owns its own outline, so tabs can never show each other's. The outline is read once per
/// opening, in the background, through the worker; a document that is closed, reopened or disposed while it is being read simply drops the late answer.
/// Clicking a bookmark calls the same <see cref="GoToPage"/> as every other way of changing page.
/// </summary>
public sealed partial class PdfViewerViewModel
{
    private OutlineState _outlineState = OutlineState.Idle;
    private IReadOnlyList<OutlineNodeViewModel> _outlineRoots = [];
    private OutlineNodeViewModel[] _navigable = [];   // navigable nodes ordered by (page, document order), for finding the active section
    private OutlineNodeViewModel? _activeOutline;
    private string? _outlineNote;
    private bool _showOutline;
    private Task _outlineTask = Task.CompletedTask;
    private int _outlineCount;

    public OutlineState OutlineState
    {
        get => _outlineState;
        private set
        {
            if (!SetProperty(ref _outlineState, value)) return;
            OnPropertyChanged(nameof(IsOutlineLoading)); OnPropertyChanged(nameof(HasOutline)); OnPropertyChanged(nameof(OutlineIsEmpty));
            OnPropertyChanged(nameof(OutlineFailed)); OnPropertyChanged(nameof(OutlineMessage));
            (RetryOutlineCommand as RelayCommand)?.RaiseCanExecuteChanged();
        }
    }
    public bool IsOutlineLoading => _outlineState == OutlineState.Loading;
    public bool HasOutline => _outlineState == OutlineState.Ready;
    public bool OutlineIsEmpty => _outlineState == OutlineState.Empty;
    public bool OutlineFailed => _outlineState == OutlineState.Failed;
    public string OutlineMessage => _outlineState switch
    {
        OutlineState.Loading => "Reading bookmarks…",
        OutlineState.Empty => "This document has no bookmarks.",
        OutlineState.Failed => "The bookmarks could not be read. You can still view and search the document.",
        _ => "",
    };
    /// <summary>Set when the document had more bookmarks, or deeper nesting, than the limits show.</summary>
    public string? OutlineNote { get => _outlineNote; private set { if (SetProperty(ref _outlineNote, value)) OnPropertyChanged(nameof(HasOutlineNote)); } }
    public bool HasOutlineNote => _outlineNote is not null;
    public IReadOnlyList<OutlineNodeViewModel> OutlineRoots { get => _outlineRoots; private set => SetProperty(ref _outlineRoots, value); }
    public int OutlineCount => _outlineCount;
    public OutlineNodeViewModel? ActiveOutlineNode => _activeOutline;
    public bool ShowOutline { get => _showOutline; set => SetProperty(ref _showOutline, value); }
    /// <summary>Completes when the outline of the current opening has been read (or has failed). For tests; nothing in the app waits on it.</summary>
    public Task OutlineLoaded => _outlineTask;

    public ICommand RetryOutlineCommand { get; private set; } = null!;
    public ICommand ToggleOutlineCommand { get; private set; } = null!;

    private void InitializeOutlineCommands()
    {
        RetryOutlineCommand = new RelayCommand(RetryOutline, () => _outlineState == OutlineState.Failed && IsReady);
        ToggleOutlineCommand = new RelayCommand(() => ShowOutline = !ShowOutline);
    }

    private void RetryOutline()
    {
        lock (_lock)
        {
            if (_disposed || _handle is not { } handle || _outlineState != OutlineState.Failed) return;
            BeginOutlineLoad(_openVersion, handle);
        }
    }

    /// <summary>Called with the lock held, when the document is ready (and again for a retry).</summary>
    private void BeginOutlineLoad(int version, PdfDocumentHandle handle)
    {
        ClearOutline();
        OutlineState = OutlineState.Loading;
        _outlineTask = LoadOutlineAsync(version, handle);
    }

    private async Task LoadOutlineAsync(int version, PdfDocumentHandle handle)
    {
        // The request is never cancelled in flight (the client treats that as a reason to restart the worker); a late answer is dropped instead.
        try
        {
            await Task.Yield();   // never run the first part inside the caller's lock
            var outline = await _service.GetOutlineAsync(handle);
            lock (_lock)
            {
                if (_disposed || version != _openVersion || _handle != handle) return;
                ApplyOutline(outline);
            }
        }
        catch (Exception ex) when (ex is PdfWorkerException or ObjectDisposedException or OperationCanceledException)
        {
            lock (_lock)
            {
                if (_disposed || version != _openVersion || _handle != handle) return;
                OutlineState = OutlineState.Failed;
            }
            _log.Warn(ex is PdfWorkerException w ? $"The outline could not be read: {w.Code}" : "The outline could not be read because the engine was closing");
        }
        catch (Exception ex)
        {
            lock (_lock)
            {
                if (_disposed || version != _openVersion || _handle != handle) return;
                OutlineState = OutlineState.Failed;
            }
            _log.Error("Reading the outline failed unexpectedly", ex);
        }
    }

    private void ApplyOutline(PdfOutline outline)
    {
        if (outline.IsEmpty) { OutlineNote = outline.Truncated ? "Some bookmarks were not shown." : null; OutlineState = OutlineState.Empty; return; }
        // Depth is limited to OutlineLimits.MaxDepth by validation, so this recursion is at most 32 levels deep.
        var navigable = new List<OutlineNodeViewModel>();
        OutlineNodeViewModel Build(PdfOutlineEntry e, OutlineNodeViewModel? parent)
        {
            var node = new OutlineNodeViewModel(e, parent, NavigateToOutline);
            if (node.CanNavigate) navigable.Add(node);
            node.Children = e.Children.Select(c => Build(c, node)).ToArray();
            return node;
        }
        var roots = outline.Roots.Select(r => Build(r, null)).ToArray();
        // Small outlines open one level so the structure is visible at once; large ones start closed so the tree stays short.
        if (outline.Count <= 300) foreach (var r in roots) r.IsExpanded = true;
        _navigable = [.. navigable.OrderBy(n => n.PageIndex).ThenBy(n => n.Id)];
        _outlineCount = outline.Count;
        OutlineNote = outline.Truncated ? $"Only the first {outline.Count:N0} bookmarks (or levels) are shown." : null;
        OutlineRoots = roots;
        OnPropertyChanged(nameof(OutlineCount));
        OutlineState = OutlineState.Ready;
        UpdateActiveOutline(expand: true);
    }

    private void ClearOutline()
    {
        _navigable = []; _outlineCount = 0;
        if (_activeOutline is not null) { _activeOutline.IsActive = false; _activeOutline = null; OnPropertyChanged(nameof(ActiveOutlineNode)); }
        OutlineRoots = [];
        OutlineNote = null;
        OnPropertyChanged(nameof(OutlineCount));
    }

    /// <summary>Back to "nothing read yet". Called when a document is opened, reopened or fails.</summary>
    private void ResetOutlineState()
    {
        ClearOutline();
        OutlineState = OutlineState.Idle;
    }

    /// <summary>The one place a bookmark turns into navigation, and it only ever calls the ordinary page navigation. Entries without a valid page are ignored.</summary>
    private void NavigateToOutline(OutlineNodeViewModel node)
    {
        if (!node.CanNavigate || !IsReady || node.PageIndex >= PageCount) return;
        SetActiveOutline(node, expand: true);
        GoToPage(node.PageIndex + 1);
    }

    /// <summary>
    /// The active section is the navigable bookmark with the greatest destination page that is not after the current page; of several on that page, the last in
    /// document order (the most specific). Out-of-order or repeated destinations therefore still give one sensible answer. Bookmarks with no destination are never active.
    /// A bookmark the user just clicked stays active while the view is on its page. Nothing here navigates.
    /// </summary>
    private void UpdateActiveOutline(bool expand = false)
    {
        var list = _navigable;
        if (list.Length == 0) return;
        if (_activeOutline is { } keep && keep.PageIndex == _currentIndex) return;
        int lo = 0, hi = list.Length - 1, found = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (list[mid].PageIndex <= _currentIndex) { found = mid; lo = mid + 1; } else hi = mid - 1;
        }
        SetActiveOutline(found < 0 ? null : list[found], expand);
    }

    private void SetActiveOutline(OutlineNodeViewModel? node, bool expand)
    {
        if (ReferenceEquals(node, _activeOutline)) return;
        if (_activeOutline is not null) _activeOutline.IsActive = false;
        _activeOutline = node;
        if (node is not null)
        {
            node.IsActive = true;
            if (expand) for (var p = node.Parent; p is not null; p = p.Parent) p.IsExpanded = true;   // show where we are; the user can collapse it again
        }
        OnPropertyChanged(nameof(ActiveOutlineNode));
    }
}
