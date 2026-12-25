using System.Buffers;
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using Microsoft.Win32.SafeHandles;
using SwiftFetch.Engine.Errors;
using SwiftFetch.Engine.Files;
using SwiftFetch.Engine.Http;
using SwiftFetch.Engine.Model;
using SwiftFetch.Engine.Speed;

namespace SwiftFetch.Engine.Core;

internal enum StopReason { None, Pause, Remove, Shutdown }
internal enum WorkerResult { Completed, Released }

/// <summary>
/// One download: probing, segment planning, concurrent segment workers with dynamic splitting,
/// retries, checkpoints, finalisation. Created and scheduled by <see cref="DownloadEngine"/>.
/// </summary>
public sealed class DownloadJob
{
    private readonly DownloadEngine _engine;
    private readonly EngineOptions _opt;
    private readonly object _gate = new();          // guards _rec and state transitions
    private readonly object _segGate = new();       // guards _segs
    private readonly List<LiveSegment> _segs = new();
    private readonly SpeedCalculator _speed = new();
    private readonly RateLimiter _limiter = new();

    private DownloadRecord _rec;
    private CancellationTokenSource? _cts;
    private TaskCompletionSource? _stopped;
    private StopReason _stopReason;
    private SafeFileHandle? _handle;
    private long _downloaded;
    private int _active;
    private int _restarts;
    private bool _fellBackToSingle;
    private string? _ifRange;
    private Uri? _resolvedUri;
    private double _lastSpeed;

    internal DownloadJob(DownloadEngine engine, DownloadRecord rec)
    {
        _engine = engine;
        _opt = engine.Options;
        _rec = rec;
        _limiter.BytesPerSecond = rec.SpeedLimit;
        foreach (var s in rec.Segments) _segs.Add(new LiveSegment(s.Index, s.Start, s.End, s.Written));
        _downloaded = rec.Segments.Sum(s => s.Written);
    }

    public long Id => _rec.Id;
    public DownloadState State { get { lock (_gate) return _rec.State; } }
    public int Priority { get { lock (_gate) return _rec.Priority; } }
    public bool IsActive => State is DownloadState.Connecting or DownloadState.Downloading or DownloadState.Finalizing;

    /// <summary>A copy of the persisted record (including up-to-date segment progress).</summary>
    public DownloadRecord Snapshot()
    {
        DownloadRecord c;
        lock (_gate) c = _rec.Clone();
        c.Segments = SnapshotSegments();
        c.BytesDownloaded = Interlocked.Read(ref _downloaded);
        return c;
    }

    public event Action<DownloadJob>? StateChanged;
    public event Action<DownloadJob, DownloadProgress>? ProgressChanged;

    public long SpeedLimit
    {
        get => _limiter.BytesPerSecond;
        set { _limiter.BytesPerSecond = value; lock (_gate) _rec.SpeedLimit = value; }
    }

    internal void SetQueueId(long? queueId)
    {
        lock (_gate) _rec.QueueId = queueId;
        _engine.Store.Update(Snapshot());
        _engine.RaiseStateChanged(this);
    }

    public DownloadProgress GetProgress()
    {
        DownloadState state; long total;
        lock (_gate) { state = _rec.State; total = _rec.TotalSize; }
        long done = Interlocked.Read(ref _downloaded);
        double speed = state == DownloadState.Downloading ? _lastSpeed : 0;
        List<SegmentProgress> sp;
        lock (_segGate)
            sp = _segs.OrderBy(s => s.Index).Select(s => new SegmentProgress(s.Index, s.Start, s.End, s.Written, s.Assigned)).ToList();
        TimeSpan? eta = total > 0 ? SpeedCalculator.Eta(total - done, speed) : null;
        return new DownloadProgress(Id, state, done, total, speed, eta, Volatile.Read(ref _active), sp);
    }

    // ------------------------------------------------------------------ lifecycle (called by the engine)

    /// <summary>Queued/Paused/Failed → Queued. Returns false if the job cannot be queued from its current state.</summary>
    internal bool TryQueue()
    {
        lock (_gate)
        {
            if (_rec.State is not (DownloadState.Paused or DownloadState.Failed)) return false;
            _rec.ErrorMessage = null;
        }
        SetState(DownloadState.Queued);
        return true;
    }

    /// <summary>Queued → Connecting (a slot is taken synchronously, so slot counting is exact).</summary>
    internal bool TryBeginRun()
    {
        lock (_gate)
        {
            if (_rec.State != DownloadState.Queued) return false;
            _cts = new CancellationTokenSource();
            _stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            _stopReason = StopReason.None;
        }
        SetState(DownloadState.Connecting);
        return true;
    }

    internal void Launch() => _ = Task.Run(RunAsync);

    internal bool MarkPausedIfQueued()
    {
        lock (_gate) { if (_rec.State != DownloadState.Queued) return false; }
        SetState(DownloadState.Paused);
        return true;
    }

    internal Task RequestStop(StopReason reason)
    {
        TaskCompletionSource? stopped;
        lock (_gate)
        {
            if (!IsActiveUnlocked()) return Task.CompletedTask;
            _stopReason = reason;
            stopped = _stopped;
            try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
        }
        return stopped?.Task ?? Task.CompletedTask;
    }

    private bool IsActiveUnlocked() => _rec.State is DownloadState.Connecting or DownloadState.Downloading or DownloadState.Finalizing;

    // ------------------------------------------------------------------ main run

    private async Task RunAsync()
    {
        var ct = _cts!.Token;
        try
        {
            lock (_gate) { _rec.StartedUtc ??= DateTime.UtcNow; }
            for (;;)
            {
                try { await RunPassAsync(ct).ConfigureAwait(false); break; }
                catch (ResourceChangedException) when (_restarts < 2)
                {
                    _restarts++;
                    ResetProgress();               // remote file changed: the partial data is useless
                }
                catch (RangeNotHonoredException) when (!_fellBackToSingle)
                {
                    _fellBackToSingle = true;      // server lied about ranges: fall back to one plain stream
                    lock (_gate) _rec.AcceptsRanges = false;
                    ResetProgress();
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (_stopReason == StopReason.Remove) { _stopped?.TrySetResult(); return; }
            SetState(DownloadState.Paused);
        }
        catch (Exception ex)
        {
            SetState(DownloadState.Failed, RetryPolicy.Describe(ex));
        }
        finally
        {
            _stopped?.TrySetResult();
            _engine.OnJobStopped(this);
        }
    }

    private async Task RunPassAsync(CancellationToken ct)
    {
        var ctx = RequestContext.From(_rec);
        CancellationTokenSource? loopCts = null;
        Task? loopTask = null;
        try
        {
            // 1. Probe (also on resume: validates that the file did not change)
            var probe = await WithRetryAsync(() => _engine.Fetcher.ProbeAsync(ctx, ct), ct).ConfigureAwait(false);
            bool hadProgress;
            lock (_segGate) hadProgress = _segs.Any(s => s.Written > 0);
            if (hadProgress) ValidateUnchanged(probe);
            ApplyProbe(probe);

            bool ranged; long total;
            lock (_gate) { ranged = _rec.AcceptsRanges; total = _rec.TotalSize; }
            if (hadProgress && !ranged) { ResetProgress(); hadProgress = false; }

            // 2. Part file consistency
            string part = EnsurePartPath();
            if (hadProgress)
            {
                bool bad = !File.Exists(part);
                if (!bad && total > 0 && new FileInfo(part).Length != total) bad = true;
                if (bad) { ResetProgress(); hadProgress = false; }
            }

            // 3. Segments
            lock (_segGate)
            {
                if (_segs.Count == 0)
                {
                    foreach (var s in PlanSegments(total, ranged)) _segs.Add(new LiveSegment(s.Index, s.Start, s.End, s.Written));
                }
            }
            _ifRange = BuildIfRange();
            _resolvedUri = probe.FinalUri;

            // 4. Open / preallocate
            OpenPartFile(part, total);
            _speed.Reset();
            SetState(DownloadState.Downloading);

            loopCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            loopTask = Task.Run(() => ProgressLoopAsync(loopCts.Token));

            // 5. Download
            if (total != 0) await RunWorkersAsync(ranged, total, ct).ConfigureAwait(false);

            // 6. Verify completeness
            long sum;
            lock (_segGate)
            {
                if (_segs.Any(s => !s.IsComplete)) throw new IncompleteDataException("Download ended with incomplete segments");
                sum = _segs.Sum(s => s.Written);
            }
            if (total > 0 && sum != total) throw new IncompleteDataException($"Size mismatch: received {sum:N0} of {total:N0} bytes");
            if (total < 0) lock (_gate) _rec.TotalSize = sum;

            loopCts.Cancel();
            await loopTask.ConfigureAwait(false);
            loopTask = null;
            SetState(DownloadState.Finalizing);
            Checkpoint();
            _handle?.Dispose(); _handle = null;
            await FinalizeFileAsync(part, ct).ConfigureAwait(false);
        }
        finally
        {
            if (loopCts != null)
            {
                loopCts.Cancel();
                if (loopTask != null) { try { await loopTask.ConfigureAwait(false); } catch { } }
                loopCts.Dispose();
            }
            if (_handle != null)
            {
                try { Checkpoint(); } catch { /* best effort on the way out */ }
                _handle.Dispose(); _handle = null;
            }
        }
    }

    // ------------------------------------------------------------------ probe handling

    private async Task<T> WithRetryAsync<T>(Func<Task<T>> op, CancellationToken ct)
    {
        int attempt = 0;
        for (;;)
        {
            try { return await op().ConfigureAwait(false); }
            catch (Exception ex) when (ex is not OperationCanceledException && RetryPolicy.IsTransient(ex))
            {
                attempt++;
                if (attempt > _opt.MaxRetries) throw;
                lock (_gate) _rec.RetryCount++;
                var hint = (ex as HttpStatusException)?.RetryAfter;
                await Task.Delay(RetryPolicy.Delay(_opt, attempt, hint), ct).ConfigureAwait(false);
            }
        }
    }

    private void ValidateUnchanged(ProbeResult p)
    {
        lock (_gate)
        {
            if (_rec.TotalSize >= 0 && p.TotalSize >= 0 && _rec.TotalSize != p.TotalSize)
                throw new ResourceChangedException($"File size changed from {_rec.TotalSize:N0} to {p.TotalSize:N0}");
            if (_rec.ETag != null && p.ETag != null && _rec.ETag != p.ETag)
                throw new ResourceChangedException("ETag changed");
            if ((_rec.ETag == null || p.ETag == null) && _rec.LastModified != null && p.LastModified != null && _rec.LastModified != p.LastModified)
                throw new ResourceChangedException("Last-Modified changed");
        }
    }

    private void ApplyProbe(ProbeResult p)
    {
        lock (_gate)
        {
            _rec.ResolvedUrl = p.FinalUri.AbsoluteUri;
            _rec.TotalSize = p.TotalSize;
            _rec.AcceptsRanges = p.AcceptsRanges;
            _rec.ETag = p.ETag;
            _rec.LastModified = p.LastModified;
            _rec.ContentType = p.ContentType;
        }
        // First successful probe decides the final name (unless the caller fixed it).
        bool resolveName;
        lock (_gate) resolveName = !_rec.NameResolved && !_rec.FileNameLocked;
        if (resolveName)
        {
            var candidate = p.ContentDispositionFileName ?? FileNames.FromUri(p.FinalUri);
            if (!string.IsNullOrWhiteSpace(candidate))
            {
                var clean = FileNames.Sanitize(candidate);
                string dir, oldFinal; DuplicatePolicy pol;
                lock (_gate) { dir = _rec.Directory; oldFinal = _rec.FinalPath ?? ""; pol = _rec.DuplicatePolicy; }
                if (!string.Equals(Path.GetFileName(oldFinal), clean, StringComparison.Ordinal))
                {
                    _engine.ReleasePath(oldFinal);
                    var path = _engine.ReserveUniquePath(dir, clean, pol);
                    lock (_gate) { _rec.FileName = Path.GetFileName(path); _rec.FinalPath = path; }
                }
            }
        }
        lock (_gate) _rec.NameResolved = true;
    }

    private List<SegmentInfo> PlanSegments(long total, bool ranged)
    {
        int conns = ConnectionTarget();
        if (total == 0) return new();
        if (total < 0) return new() { new SegmentInfo(0, 0, -1, 0) };
        if (!ranged || conns <= 1) return new() { new SegmentInfo(0, 0, total - 1, 0) };
        return SegmentPlanner.Plan(total, conns, _opt.MinSegmentSize);
    }

    private int ConnectionTarget()
    {
        int c;
        lock (_gate) c = _rec.MaxConnections > 0 ? _rec.MaxConnections : _opt.DefaultMaxConnections;
        return Math.Clamp(c, 1, 64);
    }

    private string? BuildIfRange()
    {
        lock (_gate)
        {
            if (_rec.ETag != null && !_rec.ETag.StartsWith("W/", StringComparison.Ordinal)) return _rec.ETag;
            return _rec.LastModified;
        }
    }

    // ------------------------------------------------------------------ files

    private string EnsurePartPath()
    {
        lock (_gate)
        {
            if (_rec.PartPath == null)
            {
                Directory.CreateDirectory(_rec.Directory);
                _rec.PartPath = Path.Combine(_rec.Directory, $"{_rec.FileName}.{_rec.Id}.sfpart");
            }
            return _rec.PartPath;
        }
    }

    private void OpenPartFile(string part, long total)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(part)!);
        try
        {
            _handle = File.OpenHandle(part, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read, FileOptions.Asynchronous);
            if (total > 0)
            {
                long current = RandomAccess.GetLength(_handle);
                if (current != total)
                {
                    long need = Math.Max(0, total - current);
                    long? free = FreeSpace(part);
                    if (free.HasValue && free.Value < need + 1024 * 1024) throw new InsufficientDiskSpaceException(need, free.Value);
                    SparseFile.TryMarkSparse(_handle);
                    RandomAccess.SetLength(_handle, total);
                }
            }
        }
        catch (IOException ex) { _handle?.Dispose(); _handle = null; throw new DiskWriteException(part, ex); }
        catch (UnauthorizedAccessException ex) { _handle?.Dispose(); _handle = null; throw new DiskWriteException(part, ex); }
    }

    private static long? FreeSpace(string path)
    {
        try
        {
            var root = Path.GetPathRoot(Path.GetFullPath(path));
            return string.IsNullOrEmpty(root) ? null : new DriveInfo(root).AvailableFreeSpace;
        }
        catch (Exception) { return null; }
    }

    private void ResetProgress()
    {
        _handle?.Dispose(); _handle = null;
        string? part; lock (_gate) part = _rec.PartPath;
        if (part != null) { try { File.Delete(part); } catch (IOException) { } }
        lock (_segGate) _segs.Clear();
        Interlocked.Exchange(ref _downloaded, 0);
        _speed.Reset();
        lock (_gate) { _rec.Segments.Clear(); _rec.BytesDownloaded = 0; }
        Persist();
    }

    private async Task FinalizeFileAsync(string part, CancellationToken ct)
    {
        string? expected; lock (_gate) expected = _rec.ExpectedSha256;
        if (!string.IsNullOrWhiteSpace(expected))
        {
            string actual;
            await using (var fs = new FileStream(part, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, true))
                actual = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct).ConfigureAwait(false));
            if (!string.Equals(actual, expected.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(part); } catch (IOException) { }
                lock (_segGate) _segs.Clear();
                Interlocked.Exchange(ref _downloaded, 0);
                throw new IntegrityException($"SHA-256 mismatch (expected {expected}, got {actual}); the corrupt data was discarded");
            }
        }

        string target, dir, fileName; DuplicatePolicy pol; string? lastMod;
        lock (_gate) { target = _rec.FinalPath!; dir = _rec.Directory; fileName = _rec.FileName; pol = _rec.DuplicatePolicy; lastMod = _rec.LastModified; }
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        for (int attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(part, target, overwrite: pol == DuplicatePolicy.Overwrite);
                break;
            }
            catch (IOException) when (pol == DuplicatePolicy.AutoRename && File.Exists(target) && attempt < 50)
            {
                // Somebody created the name since we reserved it: pick the next free one.
                _engine.ReleasePath(target);
                target = _engine.ReserveUniquePath(Path.GetDirectoryName(target)!, fileName, pol);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new DiskWriteException(target, ex);
            }
        }

        if (_opt.SetFileTimeFromServer && lastMod != null &&
            DateTimeOffset.TryParse(lastMod, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var lm))
        {
            try { File.SetLastWriteTimeUtc(target, lm.UtcDateTime); } catch (Exception) { }
        }

        _engine.ReleasePath(target);
        lock (_gate)
        {
            _rec.FinalPath = target;
            _rec.FileName = Path.GetFileName(target);
            _rec.PartPath = null;
            _rec.CompletedUtc = DateTime.UtcNow;
            _rec.BytesDownloaded = Interlocked.Read(ref _downloaded);
        }
        SetState(DownloadState.Completed);
    }

    // ------------------------------------------------------------------ workers

    private async Task RunWorkersAsync(bool ranged, long total, CancellationToken ct)
    {
        int cap = ranged ? ConnectionTarget() : 1;
        // A previous (paused / failed) run may have been cancelled while segments were assigned: release them all.
        lock (_segGate) foreach (var s in _segs) s.Assigned = false;
        var running = new Dictionary<Task<WorkerResult>, LiveSegment>();
        using var workerCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            for (;;)
            {
                while (running.Count < cap)
                {
                    var seg = NextSegment(ranged && total > 0);
                    if (seg == null) break;
                    seg.Assigned = true;
                    var s = seg;
                    running[Task.Run(() => WorkerAsync(s, ranged, workerCts.Token), workerCts.Token)] = seg;
                }
                if (running.Count == 0) return;

                var done = await Task.WhenAny(running.Keys).ConfigureAwait(false);
                var doneSeg = running[done];
                running.Remove(done);
                doneSeg.Assigned = false;
                var result = await done.ConfigureAwait(false);   // rethrows fatal worker errors
                if (result == WorkerResult.Released) cap = Math.Max(1, running.Count);
            }
        }
        catch
        {
            workerCts.Cancel();
            try { await Task.WhenAll(running.Keys).ConfigureAwait(false); } catch { }
            throw;
        }
    }

    /// <summary>Next incomplete unassigned segment, or (dynamic segmentation) a fresh half split off the busiest running one.</summary>
    private LiveSegment? NextSegment(bool canSplit)
    {
        lock (_segGate)
        {
            foreach (var s in _segs)
                if (!s.Assigned && !s.IsComplete) return s;

            if (!canSplit || !_opt.DynamicSegmentation) return null;
            LiveSegment? best = null; long bestRemaining = 0;
            foreach (var s in _segs)
            {
                if (!s.Assigned) continue;
                long rem = s.Remaining;
                if (rem > bestRemaining && rem != long.MaxValue) { best = s; bestRemaining = rem; }
            }
            if (best == null) return null;
            int nextIndex = _segs.Max(s => s.Index) + 1;
            var tail = best.TrySplit(nextIndex, _opt.MinSplitSize);
            if (tail == null) return null;
            _segs.Add(tail);
            return tail;
        }
    }

    private async Task<WorkerResult> WorkerAsync(LiveSegment seg, bool ranged, CancellationToken ct)
    {
        int attempt = 0;
        Interlocked.Increment(ref _active);
        try
        {
            for (;;)
            {
                ct.ThrowIfCancellationRequested();
                if (seg.IsComplete) return WorkerResult.Completed;
                long before = seg.Written;
                try
                {
                    await DownloadSegmentOnceAsync(seg, ranged, ct).ConfigureAwait(false);
                    if (seg.IsComplete) return WorkerResult.Completed;
                    throw new IncompleteDataException($"Connection closed early (segment {seg.Index}: {seg.Written:N0} bytes)");
                }
                catch (OperationCanceledException) { throw; }
                catch (Exception ex) when (RetryPolicy.IsTransient(ex))
                {
                    if (seg.Written > before) attempt = 0;
                    attempt++;

                    // Server is rejecting our extra connections: give this one up and run with fewer.
                    if (_opt.AdaptiveConnections && ranged && Volatile.Read(ref _active) > 1 &&
                        ex is HttpStatusException { StatusCode: (HttpStatusCode)429 or HttpStatusCode.ServiceUnavailable })
                    {
                        seg.ResetReserved();
                        await Task.Delay(RetryPolicy.Delay(_opt, 1), ct).ConfigureAwait(false);
                        return WorkerResult.Released;
                    }
                    if (attempt > _opt.MaxRetries)
                        throw new DownloadException($"Gave up after {_opt.MaxRetries} retries: {RetryPolicy.Describe(ex)}", ex);

                    lock (_gate) _rec.RetryCount++;
                    await Task.Delay(RetryPolicy.Delay(_opt, attempt, (ex as HttpStatusException)?.RetryAfter), ct).ConfigureAwait(false);
                }
            }
        }
        finally { Interlocked.Decrement(ref _active); }
    }

    private async Task DownloadSegmentOnceAsync(LiveSegment seg, bool ranged, CancellationToken ct)
    {
        seg.ResetReserved();
        long pos = seg.Start + seg.Written;
        long end = seg.End;
        if (end >= 0 && pos > end) return;
        if (!ranged && pos != 0) throw new InvalidResponseException("Cannot resume a download whose server does not support ranges");

        var ctx = RequestContext.From(_rec);
        string? ifRange = ranged ? _ifRange : null;
        using var resp = await _engine.Fetcher.GetAsync(ctx, _resolvedUri!, ranged ? pos : null, ranged && end >= 0 ? end : null, ifRange, ct).ConfigureAwait(false);
        ValidateSegmentResponse(resp.Message, ranged, pos, ifRange != null);

        using var stream = await resp.Message.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buf = ArrayPool<byte>.Shared.Rent(Math.Max(4096, _opt.BufferSize));
        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try
        {
            for (;;)
            {
                readCts.CancelAfter(_opt.ReadTimeout);
                int n;
                try { n = await stream.ReadAsync(buf.AsMemory(0, buf.Length), readCts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                { throw new TimeoutException("No data received (stalled connection)"); }
                readCts.CancelAfter(Timeout.Infinite);
                if (n == 0) break;

                await _engine.GlobalLimiter.AcquireAsync(n, ct).ConfigureAwait(false);
                await _limiter.AcquireAsync(n, ct).ConfigureAwait(false);

                int take = seg.Reserve(n, out long offset);
                if (take > 0)
                {
                    try { await RandomAccess.WriteAsync(_handle!, buf.AsMemory(0, take), offset, ct).ConfigureAwait(false); }
                    catch (IOException ex) { throw new DiskWriteException(_rec.PartPath ?? "?", ex); }
                    seg.Commit(take);
                    Interlocked.Add(ref _downloaded, take);
                }
                if (take < n) break;      // reached (or was cut back to) the end of this segment
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buf); }

        if (seg.End < 0) seg.FinishUnknown();   // EOF on an open-ended segment fixes the file size
    }

    private void ValidateSegmentResponse(HttpResponseMessage m, bool ranged, long pos, bool sentIfRange)
    {
        int code = (int)m.StatusCode;
        if (code == 401 || code == 407) throw new AuthenticationRequiredException(m.StatusCode);
        if (ranged)
        {
            if (code == 206)
            {
                var cr = m.Content.Headers.ContentRange;
                if (cr?.From != null && cr.From.Value != pos)
                    throw new InvalidResponseException($"Server returned bytes starting at {cr.From} instead of {pos}");
                long known; lock (_gate) known = _rec.TotalSize;
                if (cr?.Length != null && known >= 0 && cr.Length.Value != known)
                    throw new ResourceChangedException("File size changed during download");
                return;
            }
            if (code == 200) { if (sentIfRange) throw new ResourceChangedException("File changed on the server"); throw new RangeNotHonoredException(); }
            if (code == 416) throw new ResourceChangedException("Requested range no longer exists (file shrank?)");
        }
        else
        {
            if (code == 200)
            {
                long known; lock (_gate) known = _rec.TotalSize;
                long? len = m.Content.Headers.ContentLength;
                if (known >= 0 && len.HasValue && len.Value != known) throw new ResourceChangedException("File size changed");
                return;
            }
        }
        if (code >= 400) throw new HttpStatusException(m.StatusCode, m.ReasonPhrase ?? "", HttpFetcher.RetryAfterOf(m));
        throw new InvalidResponseException($"Unexpected response {code}");
    }

    // ------------------------------------------------------------------ progress, checkpoints, state

    private async Task ProgressLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(_opt.ProgressInterval);
        var sinceCheckpoint = Stopwatch.StartNew();
        try
        {
            while (await timer.WaitForNextTickAsync(ct).ConfigureAwait(false))
            {
                _speed.Add(Interlocked.Read(ref _downloaded));
                _lastSpeed = _speed.BytesPerSecond;
                var p = GetProgress();
                try { ProgressChanged?.Invoke(this, p); } catch (Exception) { }
                _engine.RaiseProgress(this, p);
                if (sinceCheckpoint.Elapsed >= _opt.CheckpointInterval)
                {
                    try { Checkpoint(); } catch (Exception) { /* a failed checkpoint must not kill the download */ }
                    sinceCheckpoint.Restart();
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>Flush file data first, then record progress: the store never claims more than is on disk.</summary>
    private void Checkpoint()
    {
        var segs = SnapshotSegments();
        long bytes = segs.Sum(s => s.Written);
        if (_handle != null && !_handle.IsClosed) RandomAccess.FlushToDisk(_handle);
        _engine.Store.SaveProgress(Id, segs, bytes);
    }

    private List<SegmentInfo> SnapshotSegments()
    {
        lock (_segGate) return _segs.OrderBy(s => s.Index).Select(s => s.ToInfo()).ToList();
    }

    private void Persist()
    {
        var snap = Snapshot();
        _engine.Store.Update(snap);
    }

    internal void SetState(DownloadState state, string? error = null)
    {
        lock (_gate)
        {
            _rec.State = state;
            if (error != null || state is DownloadState.Failed) _rec.ErrorMessage = error;
            else if (state is not DownloadState.Failed) _rec.ErrorMessage = state == DownloadState.Paused ? _rec.ErrorMessage : null;
        }
        Persist();
        try { StateChanged?.Invoke(this); } catch (Exception) { /* UI subscriber failure must not fail the download */ }
        _engine.RaiseStateChanged(this);
        if (state is DownloadState.Completed or DownloadState.Failed or DownloadState.Paused)
        {
            var p = GetProgress();
            try { ProgressChanged?.Invoke(this, p); } catch (Exception) { }
            _engine.RaiseProgress(this, p);
        }
    }

    internal void ForceStateForRecovery(DownloadState state)
    {
        lock (_gate) _rec.State = state;
        Persist();
    }

    internal string? PartPathForCleanup { get { lock (_gate) return _rec.PartPath; } }
    internal string? FinalPathForCleanup { get { lock (_gate) return _rec.FinalPath; } }
    internal string? ErrorMessage { get { lock (_gate) return _rec.ErrorMessage; } }
}
