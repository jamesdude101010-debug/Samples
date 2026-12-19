using PocketPDF.Core.Pdf;

namespace PocketPDF.Presentation.Viewer;

public sealed partial class PdfViewerViewModel
{
    private enum JobKind { Size, Render, Thumbnail }
    private readonly record struct Job(JobKind Kind, int Page, double Scale, int Turns, RenderKey Key);

    private void Wake() { if (_wake.CurrentCount == 0) _wake.Release(); }

    /// <summary>The one background loop. It asks the service for one thing at a time and always re-decides what is most useful next.</summary>
    private async Task PumpAsync(int version, SemaphoreSlim wake)
    {
        while (true)
        {
            Job? job; PdfDocumentHandle? handle;
            lock (_lock)
            {
                if (_disposed || !IsReady || version != _openVersion) return;
                handle = _handle; job = NextJob();
            }
            if (job is not { } next || handle is not { } h) { await wake.WaitAsync(); continue; }
            await RunJobAsync(h, next);
        }
    }

    private Job? NextJob()
    {
        if (_layout.Count == 0 || PageCount == 0) return null;
        var center = _offset + _vpHeight / 2;
        var ordered = _slots.Values.OrderBy(s => Math.Abs(s.Y + s.Height / 2 - center)).ToArray();
        foreach (var s in ordered)
            if (_sizes[s.PageIndex] is null) return new Job(JobKind.Size, s.PageIndex, 0, 0, default);
        var now = _time.GetUtcNow();
        if (now >= _renderNotBefore)
        {
            foreach (var s in ordered)
            {
                var (w, h) = SizeOf(s.PageIndex);
                var scale = WantedScale(w, h);
                var key = RenderKey.For(s.PageIndex, _turns, scale);
                if (!_cache.Contains(key) && !_failed.Contains(key)) return new Job(JobKind.Render, s.PageIndex, scale, _turns, key);
            }
        }
        else
        {
            var wait = _renderNotBefore - now;
            _ = Task.Delay(wait + TimeSpan.FromMilliseconds(5), _time).ContinueWith(_ => Wake(), TaskScheduler.Default);
        }
        for (var p = _thumbFirst; p <= _thumbLast && p < PageCount; p++)
        {
            var (w, h) = SizeOf(p);
            var scale = ViewerMath.ThumbnailScale(w, h, _turns, ThumbnailPixelWidth);
            var key = RenderKey.For(p, _turns, scale);
            if (_sizes[p] is not null && !_thumbCache.Contains(key) && !_failed.Contains(key)) return new Job(JobKind.Thumbnail, p, scale, _turns, key);
            if (_sizes[p] is null) return new Job(JobKind.Size, p, 0, 0, default);
        }
        for (var i = 0; i < PageCount; i++)
        {
            var p = (_currentIndex + i) % PageCount;
            if (_sizes[p] is null) return new Job(JobKind.Size, p, 0, 0, default);
        }
        return null;
    }

    private async Task RunJobAsync(PdfDocumentHandle handle, Job job)
    {
        try
        {
            switch (job.Kind)
            {
                case JobKind.Size:
                {
                    var s = await _service.GetPageSizeAsync(handle, job.Page);
                    lock (_lock)
                    {
                        if (_disposed || _handle != handle) return;
                        _sizes[job.Page] = s.WidthPoints > 0 && s.HeightPoints > 0 ? (s.WidthPoints, s.HeightPoints) : null;
                        if (_sizes[job.Page] is null) _sizes[job.Page] = SizeOf(job.Page);   // keep the layout working; the render will report the page's own error
                        Relayout(keepAnchor: true);
                    }
                    break;
                }
                case JobKind.Render:
                {
                    RenderRequests++;
                    var bmp = await _service.RenderPageAsync(handle, job.Page, job.Scale, job.Turns);
                    lock (_lock)
                    {
                        if (_disposed || _handle != handle) return;
                        _cache.Add(job.Key, bmp);
                        if (_slots.TryGetValue(job.Page, out var slot)) AssignBitmap(slot);
                    }
                    break;
                }
                case JobKind.Thumbnail:
                {
                    var bmp = await _service.RenderPageAsync(handle, job.Page, job.Scale, job.Turns);
                    lock (_lock)
                    {
                        if (_disposed || _handle != handle) return;
                        _thumbCache.Add(job.Key, bmp);
                        if (job.Page < Thumbnails.Count && job.Turns == _turns) Thumbnails[job.Page].Bitmap = bmp;
                    }
                    break;
                }
            }
        }
        catch (PdfWorkerException ex) when (ex.Code == PdfErrorCode.Busy)
        {
            await Task.Delay(100);   // the engine is serving another request; ask again
        }
        catch (PdfWorkerException ex) when (ViewerMessages.IsEngineFailure(ex.Code))
        {
            EnterFailure(handle, ex.Code);
        }
        catch (PdfWorkerException ex)
        {
            // A problem with this page only (too large, cannot be drawn): remember it so it is not asked for again, and carry on with the others.
            lock (_lock)
            {
                if (_disposed || _handle != handle) return;
                _failed.Add(job.Key);
                _failedText[job.Key] = ViewerMessages.ForPage(ex.Code);
                if (job.Kind == JobKind.Render && _slots.TryGetValue(job.Page, out var slot)) slot.Error = ViewerMessages.ForPage(ex.Code);
                if (job.Kind == JobKind.Size) _sizes[job.Page] = SizeOf(job.Page);
            }
            _log.Warn($"A page could not be rendered: {ex.Code}");
        }
        catch (ObjectDisposedException) { lock (_lock) _disposed = true; }
    }

    /// <summary>The engine is gone (crash, timeout, stale handle). Stop asking, tell the user, and let them reopen.</summary>
    private void EnterFailure(PdfDocumentHandle handle, PdfErrorCode code)
    {
        lock (_lock)
        {
            if (_disposed || _handle != handle) return;
            _handle = null;
            _searchCts?.Cancel();
            _canReopen = true;
            State = ViewerState.Failed;
            MessageTitle = ViewerMessages.TitleFor(code);
            Message = ViewerMessages.ForEngineFailure(code);
        }
        _log.Warn($"The PDF engine failed while viewing: {code}");
        _ = TryCloseAsync(handle);   // already gone for a crash; harmless
    }
}
