using System.Globalization;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Presentation.Viewer;

public sealed partial class PdfViewerViewModel
{
    private CancellationTokenSource? _searchCts;
    private readonly List<SearchMatch> _matches = [];
    private int _currentMatch = -1;
    private string _searchText = "";
    private string _searchStatus = "";
    private bool _matchCase, _wholeWord, _searching;

    public string SearchText { get => _searchText; set => SetProperty(ref _searchText, value); }
    public bool MatchCase { get => _matchCase; set => SetProperty(ref _matchCase, value); }
    public bool WholeWord { get => _wholeWord; set => SetProperty(ref _wholeWord, value); }
    public string SearchStatus { get => _searchStatus; private set => SetProperty(ref _searchStatus, value); }
    public bool IsSearching { get => _searching; private set => SetProperty(ref _searching, value); }
    public int MatchCount => _matches.Count;
    /// <summary>1-based number of the match being shown, 0 when none.</summary>
    public int CurrentMatchNumber => _currentMatch + 1;
    /// <summary>"3 of 17", or empty when there are no matches.</summary>
    public string MatchSummary => _matches.Count == 0 ? "" : $"{CurrentMatchNumber} of {_matches.Count}";
    public IReadOnlyList<SearchMatch> Matches => _matches;

    private void ResetSearchState()
    {
        _searchCts?.Cancel(); _searchCts = null;
        _matches.Clear(); _currentMatch = -1; IsSearching = false; SearchStatus = "";
        OnPropertyChanged(nameof(MatchCount)); OnPropertyChanged(nameof(CurrentMatchNumber)); OnPropertyChanged(nameof(MatchSummary));
    }

    /// <summary>Searches page by page so the first matches appear at once. A new search stops the previous one between pages (a page search is never cancelled in the engine).</summary>
    public async Task SearchAsync()
    {
        CancellationTokenSource cts; PdfDocumentHandle handle; string text; var options = PdfSearchOptions.None; int pages;
        lock (_lock)
        {
            if (!IsReady || _handle is not { } current) return;
            _searchCts?.Cancel();
            ClearMatches();
            text = SearchText;
            if (!SearchLimits.IsValidQuery(text)) { SearchStatus = string.IsNullOrWhiteSpace(text) ? "Type the text to search for." : $"Search text can be at most {SearchLimits.MaxQueryChars} characters."; return; }
            if (MatchCase) options |= PdfSearchOptions.MatchCase;
            if (WholeWord) options |= PdfSearchOptions.WholeWord;
            cts = _searchCts = new CancellationTokenSource();
            handle = current; pages = PageCount;
            IsSearching = true; SearchStatus = "Searching…";
        }
        var truncatedPages = 0; var navigated = false;
        try
        {
            for (var p = 0; p < pages; p++)
            {
                if (cts.IsCancellationRequested) return;
                var result = await _service.SearchPageAsync(handle, p, text, options);
                lock (_lock)
                {
                    if (cts.IsCancellationRequested || _disposed || _handle != handle) return;
                    if (result.Truncated) truncatedPages++;
                    foreach (var hit in result.Hits) _matches.Add(new SearchMatch(p, hit.Rects));
                    OnPropertyChanged(nameof(MatchCount)); OnPropertyChanged(nameof(MatchSummary));
                    RaiseCommandStates();
                    if (!navigated && _matches.Count > 0) { navigated = true; ShowMatch(0); }
                    else if (_slots.TryGetValue(p, out var slot)) UpdateHighlights(slot);
                    SearchStatus = StatusText(p + 1, pages, done: false, truncatedPages);
                }
            }
            lock (_lock)
            {
                if (cts.IsCancellationRequested) return;
                SearchStatus = StatusText(pages, pages, done: true, truncatedPages);
            }
        }
        catch (PdfWorkerException ex) when (ViewerMessages.IsEngineFailure(ex.Code)) { EnterFailure(handle, ex.Code); }
        catch (PdfWorkerException ex)
        {
            lock (_lock) { if (!cts.IsCancellationRequested) SearchStatus = ex.Code == PdfErrorCode.InvalidRequest ? "That search text cannot be used." : "The search stopped because of an error."; }
        }
        catch (ObjectDisposedException) { }
        finally { lock (_lock) { if (ReferenceEquals(_searchCts, cts)) IsSearching = false; } }
    }

    private string StatusText(int searched, int total, bool done, int truncatedPages)
    {
        var n = _matches.Count;
        var core = n == 0 ? (done ? "No matches" : "No matches yet") : n == 1 ? "1 match" : $"{n.ToString("N0", CultureInfo.CurrentCulture)} matches";
        if (!done) core += $" (searched {searched} of {total} pages)";
        if (truncatedPages > 0) core += $". {truncatedPages} page(s) have more matches than are shown.";
        return core;
    }

    private void ClearMatches()
    {
        _matches.Clear(); _currentMatch = -1;
        OnPropertyChanged(nameof(MatchCount)); OnPropertyChanged(nameof(CurrentMatchNumber)); OnPropertyChanged(nameof(MatchSummary));
        foreach (var s in _slots.Values) s.Highlights = [];
        RaiseCommandStates();
    }

    private void ClearSearch()
    {
        lock (_lock)
        {
            _searchCts?.Cancel(); _searchCts = null;
            IsSearching = false; SearchText = ""; SearchStatus = "";
            ClearMatches();
        }
    }

    private void MoveMatch(int step)
    {
        lock (_lock)
        {
            if (_matches.Count == 0) return;
            int next;
            if (_currentMatch < 0) next = Math.Max(0, _matches.FindIndex(m => m.PageIndex >= _currentIndex));
            else next = ((_currentMatch + step) % _matches.Count + _matches.Count) % _matches.Count;
            ShowMatch(next);
        }
    }

    private void ShowMatch(int index)
    {
        _currentMatch = index;
        OnPropertyChanged(nameof(CurrentMatchNumber)); OnPropertyChanged(nameof(MatchSummary));
        var m = _matches[index];
        var (w, h) = SizeOf(m.PageIndex);
        var r = ViewerMath.RotateRect(m.Rects[0], w, h, _turns);
        if (m.PageIndex != _currentIndex || ViewMode == ViewMode.Continuous) ScrollToPage(m.PageIndex, r.Top * PixelsPerPoint);
        else { _offset = Math.Max(0, r.Top * PixelsPerPoint - _vpHeight / 3); ScrollRequested?.Invoke(_offset); UpdateVisible(); }
        foreach (var s in _slots.Values) UpdateHighlights(s);
    }

    /// <summary>Highlight rectangles for one page slot, in slot display units: rotated with the view and scaled with the zoom.</summary>
    private void UpdateHighlights(PageSlotViewModel slot)
    {
        if (_matches.Count == 0) { if (slot.Highlights.Count > 0) slot.Highlights = []; return; }
        var (w, h) = SizeOf(slot.PageIndex);
        var list = new List<HighlightRect>();
        for (var i = 0; i < _matches.Count; i++)
        {
            if (_matches[i].PageIndex != slot.PageIndex) continue;
            foreach (var rect in _matches[i].Rects)
            {
                var r = ViewerMath.RotateRect(rect, w, h, _turns);
                list.Add(new HighlightRect(r.Left * PixelsPerPoint, r.Top * PixelsPerPoint, Math.Max(1, r.Width * PixelsPerPoint), Math.Max(1, r.Height * PixelsPerPoint), i == _currentMatch));
            }
        }
        slot.Highlights = list;
    }
}
