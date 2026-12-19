using System.Diagnostics;
using System.IO.Pipes;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Application;

/// <summary>
/// How to start the worker. A production configuration always has a library path and a SHA-256 for it: both are validated here,
/// so a missing or malformed hash cannot reach the worker. The only way to start a worker without an engine is the internal
/// <see cref="WithoutEngineForTests"/>, which is invisible to the application.
/// </summary>
public sealed class WorkerStartOptions
{
    public string WorkerPath { get; }
    public string? LibraryPath { get; }
    public Sha256Pin? LibrarySha256 { get; }

    /// <exception cref="ArgumentException">A path is not absolute, or the hash is not exactly 64 hexadecimal characters.</exception>
    public WorkerStartOptions(string workerPath, string libraryPath, string librarySha256)
    {
        if (string.IsNullOrEmpty(workerPath) || !Path.IsPathFullyQualified(workerPath)) throw new ArgumentException("The worker path must be absolute.", nameof(workerPath));
        if (string.IsNullOrEmpty(libraryPath) || !Path.IsPathFullyQualified(libraryPath)) throw new ArgumentException("The PDFium library path must be absolute.", nameof(libraryPath));
        (WorkerPath, LibraryPath, LibrarySha256) = (workerPath, libraryPath, Sha256Pin.Parse(librarySha256));
    }

    private WorkerStartOptions(string workerPath) => WorkerPath = workerPath;

    /// <summary>Process-plumbing tests only: starts the worker but never initialises PDFium, so opening a document fails honestly.</summary>
    internal static WorkerStartOptions WithoutEngineForTests(string workerPath, bool hooks = true) => new(workerPath) { TestHooks = hooks, AllowUnlimitedForTests = true };

    internal WorkerStartOptions WithStartupMode(string? mode) => new(WorkerPath) { TestHooks = TestHooks, AllowUnlimitedForTests = AllowUnlimitedForTests, StartupModeForTests = mode };

    internal bool TestHooks { get; init; }
    /// <summary>Lets a test start a worker with no resource limiter. Never set by the application.</summary>
    internal bool AllowUnlimitedForTests { get; init; }
    internal string? StartupModeForTests { get; init; }
}

/// <summary>
/// Host side of the worker design. Owns one worker process at a time, serialises requests, enforces timeouts, detects crashes and
/// restarts on demand (bounded by <see cref="WorkerLimits.MaxFailures"/>). The host never loads PDFium. A worker process is crash
/// isolation and a resource limit; it is not an operating-system sandbox.
///
/// Lifecycle (internal states): NotStarted -> Starting -> Running -> (Failed -> Starting ...) and, once, Stopping -> Stopped.
/// Request lifecycle: Queued (counted, bounded, waits at most QueueTimeout) -> Running (holds the gate; one request on the pipe)
/// -> Completed | Failed (worker killed). A response is accepted only for the id just sent and the pipe is destroyed on every
/// failure, so a late answer can never be matched with a newer request. Cancellation is "answer within CancelGrace, else kill".
/// </summary>
public sealed class PdfWorkerClient : IPdfDocumentService
{
    private enum Life { NotStarted, Starting, Running, Failed, Stopping, Stopped }

    /// <summary>Everything the host owns for one worker. Released as a unit, exactly once.</summary>
    private sealed class Resources
    {
        public Process? Process;
        public NamedPipeServerStream? Pipe;
        public IDisposable? Limit;
        public string PipeName = "";
    }

    private readonly WorkerStartOptions options;
    private readonly WorkerLimits limits;
    private readonly IAppLog log;
    private readonly IWorkerProcessLimiter? limiter;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _lifetime = new();
    private readonly Queue<long> _failures = new();   // monotonic timestamps from the clock, never wall-clock times
    private readonly object _disposeLock = new();
    private Task? _disposeTask;
    private Resources? _res;
    private int _life = (int)Life.NotStarted;
    private int _waiting, _generation, _nextRequest, _pid;
    private WorkerResponse _last = new(0, true);

    /// <param name="limiter">
    /// Required. A worker without a resource limiter is never started, because it could then run with no memory limit. The only
    /// exception is an internal test option. Platform-specific: on Windows pass <c>WindowsWorkerLimiter</c>.
    /// </param>
    public PdfWorkerClient(WorkerStartOptions options, WorkerLimits limits, IAppLog log, IWorkerProcessLimiter? limiter)
    {
        ArgumentNullException.ThrowIfNull(options); ArgumentNullException.ThrowIfNull(limits); ArgumentNullException.ThrowIfNull(log);
        limits.Validate();   // refuses a budget whose worst case exceeds the worker memory limit
        if (limiter is null && !options.AllowUnlimitedForTests)
            throw new ArgumentException("A resource limiter is required: the worker is not started without one.", nameof(limiter));
        (this.options, this.limits, this.log, this.limiter) = (options, limits, log, limiter);
    }

    internal int Generation => _generation;
    /// <summary>Time source for the failure window. Monotonic by contract (TimeProvider.GetTimestamp). Tests inject a manual one.</summary>
    internal TimeProvider ClockForTests { get; init; } = TimeProvider.System;
    private TimeProvider Clock => ClockForTests;
    /// <summary>Called at the instant a request is classified: the code chosen and what the process state was at that instant.</summary>
    internal Action<PdfErrorCode, bool>? ClassifiedForTests { get; set; }
    /// <summary>Called when the request timer fires, before the process state is examined. Lets a test make the exit land exactly there.</summary>
    internal Action<Process>? TimerFiredForTests { get; set; }
    internal IDisposable? LimitForTests => _res?.Limit;
    internal int ProcessesStarted => _started;
    private int _started;
    internal NamedPipeServerStream? PipeForTests => _res?.Pipe;
    internal Action<int>? ProcessStartedForTests { get; set; }
    /// <summary>What the client still holds. All false after the worker is stopped.</summary>
    internal (bool Process, bool Pipe, bool Limit) HeldResources => (_res?.Process is not null, _res?.Pipe is not null, _res?.Limit is not null);
    internal string? PipeNameForTests => _res?.PipeName;

    private Life Current => (Life)Volatile.Read(ref _life);
    private bool Closing => Current is Life.Stopping or Life.Stopped;
    private void Set(Life life) => Volatile.Write(ref _life, (int)life);

    // ------------------------------------------------------------------ public API

    public async Task<WorkerHealth> CheckHealthAsync(CancellationToken ct = default)
    {
        // A health check never waits behind a long request: if the worker is working, that is the answer.
        if (Closing) return Snapshot();
        bool entered;
        try { entered = await _gate.WaitAsync(0, ct).ConfigureAwait(false); }
        catch (ObjectDisposedException) { return Snapshot(); }
        if (!entered) return Snapshot() with { State = Current == Life.Starting ? WorkerState.Starting : WorkerState.Busy };
        try
        {
            if (Current == Life.Running)
            {
                try { _last = await RoundTripAsync(new WorkerRequest(0, WorkerOps.Ping), limits.HealthTimeout, ct).ConfigureAwait(false); }
                catch (PdfWorkerException e) when (e.Code != PdfErrorCode.Cancelled) { /* worker already marked Failed */ }
            }
            return Snapshot();
        }
        finally { Leave(); }
    }

    public async Task<PdfDocumentInfo> OpenAsync(string path, string? password, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (!DocumentLimits.IsValidPassword(password)) throw new PdfWorkerException(PdfErrorCode.InvalidRequest, "The password is not acceptable.");   // never echoes the password
        if (password is { Length: 0 }) password = null;   // an empty password means none
        var request = new WorkerRequest(0, WorkerOps.Open, Path: path, Password: password, MaxFileBytes: limits.MaxFileBytes, MaxDocuments: limits.MaxOpenDocuments, MaxAggregateBytes: limits.MaxAggregateDocumentBytes);
        var response = await SendAsync(request, ct).ConfigureAwait(false);
        var handle = new PdfDocumentHandle(response.Generation, response.DocumentId);
        if (response.PageCount is < 1 or > DocumentLimits.MaxPages)
        {
            // The worker should never answer like this (it enforces the same limit). Do not keep a document the host cannot trust: close it and report a protocol error.
            try { await CloseAsync(handle, CancellationToken.None).ConfigureAwait(false); } catch (PdfWorkerException) { }
            throw new PdfWorkerException(PdfErrorCode.ProtocolError, "The engine reported an impossible page count.");
        }
        return new PdfDocumentInfo(handle, response.PageCount);
    }

    public async Task CloseAsync(PdfDocumentHandle handle, CancellationToken ct = default)
    {
        await EnterAsync(ct).ConfigureAwait(false);
        try
        {
            ThrowIfClosing();
            if (handle.Generation != _generation || Current != Life.Running) return;   // that worker is gone; so is the document
            await RoundTripCheckedAsync(new WorkerRequest(0, WorkerOps.Close, DocumentId: handle.DocumentId), limits.RequestTimeout, ct).ConfigureAwait(false);
        }
        finally { Leave(); }
    }

    public async Task<PdfPageSize> GetPageSizeAsync(PdfDocumentHandle handle, int pageIndex, CancellationToken ct = default)
    {
        if (pageIndex < 0) throw new PdfWorkerException(PdfErrorCode.InvalidPage, "The page number is not valid.");
        await EnterAsync(ct).ConfigureAwait(false);
        try
        {
            ThrowIfClosing();
            RequireCurrent(handle);
            var r = await RoundTripCheckedAsync(new WorkerRequest(0, WorkerOps.PageSize, DocumentId: handle.DocumentId, PageIndex: pageIndex), limits.RequestTimeout, ct).ConfigureAwait(false);
            return new PdfPageSize(r.PageWidthPoints, r.PageHeightPoints);
        }
        finally { Leave(); }
    }

    /// <summary>
    /// Both round trips (page size, then render) run under one hold of the worker gate, so the document cannot be closed or the worker
    /// replaced between them. The host decides the plan, creates a shared buffer of exactly that size, and checks the worker's answer
    /// against the plan before it copies a single pixel. A timeout or cancellation that the worker does not answer in time kills the
    /// worker (existing rule), so no process is left writing into the buffer when it is released.
    /// </summary>
    public async Task<PdfBitmap> RenderPageAsync(PdfDocumentHandle handle, int pageIndex, double scale, int quarterTurns = 0, CancellationToken ct = default)
    {
        if (pageIndex < 0) throw new PdfWorkerException(PdfErrorCode.InvalidPage, "The page number is not valid.");
        await EnterAsync(ct).ConfigureAwait(false);
        try
        {
            ThrowIfClosing();
            RequireCurrent(handle);
            var maxBytes = Math.Min(limits.RenderReserveBytes, RenderLimits.MaxBitmapBytes);
            var size = await RoundTripCheckedAsync(new WorkerRequest(0, WorkerOps.PageSize, DocumentId: handle.DocumentId, PageIndex: pageIndex), limits.RequestTimeout, ct).ConfigureAwait(false);
            if (!RenderLimits.TryPlan(size.PageWidthPoints, size.PageHeightPoints, scale, quarterTurns, maxBytes, out var plan, out var error))
                throw new PdfWorkerException(error, $"The page cannot be rendered at this size: {error}.");   // refused before any memory is allocated

            SharedBitmapBuffer buffer;
            try { buffer = SharedBitmapBuffer.Create(SharedBitmapBuffer.NewName(), plan.Bytes); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or OutOfMemoryException or ArgumentException or NotSupportedException)
            { throw new PdfWorkerException(PdfErrorCode.SharedMemoryFailed, "The shared bitmap buffer could not be created."); }
            using (buffer)
            {
                var request = new WorkerRequest(0, WorkerOps.Render, DocumentId: handle.DocumentId, PageIndex: pageIndex, Scale: scale, QuarterTurns: plan.QuarterTurns,
                    SharedName: buffer.Name, Width: plan.Width, Height: plan.Height, Stride: plan.Stride, MaxBitmapBytes: maxBytes);
                var response = await RoundTripCheckedAsync(request, limits.RequestTimeout, ct).ConfigureAwait(false);
                // The answer must describe exactly the bitmap that was planned; anything else is a protocol violation by the worker.
                if (response.Width != plan.Width || response.Height != plan.Height || response.Stride != plan.Stride || !RenderLimits.ValidateBitmap(response.Width, response.Height, response.Stride, buffer.Length, maxBytes))
                    throw Fail(PdfErrorCode.ProtocolError);
                return new PdfBitmap(plan.Width, plan.Height, plan.Stride, buffer.CopyOut(plan.Bytes));
            }
        }
        finally { Leave(); }
    }

    public async Task<PdfPageSearchResult> SearchPageAsync(PdfDocumentHandle handle, int pageIndex, string query, PdfSearchOptions options = PdfSearchOptions.None, CancellationToken ct = default)
    {
        if (pageIndex < 0) throw new PdfWorkerException(PdfErrorCode.InvalidPage, "The page number is not valid.");
        if (!SearchLimits.IsValidQuery(query) || !SearchLimits.IsValidOptions((int)options)) throw new PdfWorkerException(PdfErrorCode.InvalidRequest, "The search text is not valid.");
        await EnterAsync(ct).ConfigureAwait(false);
        try
        {
            ThrowIfClosing();
            RequireCurrent(handle);
            var r = await RoundTripCheckedAsync(new WorkerRequest(0, WorkerOps.Search, DocumentId: handle.DocumentId, PageIndex: pageIndex, Query: query, SearchOptions: (int)options), limits.RequestTimeout, ct).ConfigureAwait(false);
            var hits = SearchLimits.TryUnflatten(r.HitCount, r.RectCounts, r.Rects) ?? throw Fail(PdfErrorCode.ProtocolError);   // an inconsistent answer is a protocol violation
            return new PdfPageSearchResult(pageIndex, hits, r.Truncated);
        }
        finally { Leave(); }
    }

    public async Task<PdfOutline> GetOutlineAsync(PdfDocumentHandle handle, CancellationToken ct = default)
    {
        var depths = new List<int>(); var pages = new List<int>(); var titles = new List<string>();
        var start = 0; var truncated = false; var total = 0;
        // One round trip per slice. Each slice is its own request, so other requests (a page render, say) can interleave and the 64 KiB frame limit always holds.
        while (true)
        {
            await EnterAsync(ct).ConfigureAwait(false);
            PdfOutlineChunk chunk;
            try
            {
                ThrowIfClosing();
                RequireCurrent(handle);
                var r = await RoundTripCheckedAsync(new WorkerRequest(0, WorkerOps.Outline, DocumentId: handle.DocumentId, OutlineStart: start), limits.RequestTimeout, ct).ConfigureAwait(false);
                if (r.OutlineDepths is null || r.OutlinePages is null || r.OutlineTitles is null) throw Fail(PdfErrorCode.ProtocolError);
                chunk = new PdfOutlineChunk(r.OutlineDepths, r.OutlinePages, r.OutlineTitles, r.OutlineNext, r.OutlineTotal, r.Truncated);
                if (!OutlineLimits.IsValidChunk(chunk, start, depths.Count == 0 ? -1 : depths[^1]) || depths.Count + chunk.Depths.Length > OutlineLimits.MaxEntries
                    || (start > 0 && chunk.Total != total)) throw Fail(PdfErrorCode.ProtocolError);   // an inconsistent answer is a protocol violation
            }
            finally { Leave(); }
            depths.AddRange(chunk.Depths); pages.AddRange(chunk.Pages); titles.AddRange(chunk.Titles);
            total = chunk.Total; truncated |= chunk.Truncated;
            if (chunk.Next < 0) break;
            start = chunk.Next;
        }
        if (depths.Count == 0) return PdfOutline.Empty with { Truncated = truncated };
        try { return OutlineLimits.BuildTree(depths, pages, titles, truncated); }
        catch (ArgumentException) { throw Fail(PdfErrorCode.ProtocolError); }
    }

    /// <summary>A handle from an earlier worker generation, or a worker that is not running, means the document is gone.</summary>
    private void RequireCurrent(PdfDocumentHandle handle)
    {
        if (handle.Generation != _generation || Current != Life.Running) throw new PdfWorkerException(PdfErrorCode.UnknownDocument, "The document is no longer open in the worker.");
    }

    internal async Task<WorkerResponse> SendAsync(WorkerRequest request, CancellationToken ct, TimeSpan? timeout = null)
    {
        ThrowIfClosing();
        await EnterAsync(ct).ConfigureAwait(false);
        try
        {
            ThrowIfClosing();
            await EnsureStartedAsync(ct).ConfigureAwait(false);
            var response = await RoundTripCheckedAsync(request, timeout ?? limits.RequestTimeout, ct).ConfigureAwait(false);
            return response with { Generation = _generation };
        }
        finally { Leave(); }
    }

    // ------------------------------------------------------------------ gate and queue (bounded)

    private void ThrowIfClosing() { if (Closing) throw new ObjectDisposedException(nameof(PdfWorkerClient)); }

    private void Leave() { try { _gate.Release(); } catch (ObjectDisposedException) { /* disposal finished first */ } }

    /// <summary>Waits for the single worker turn, but never forever and never in an unbounded line.</summary>
    private async Task EnterAsync(CancellationToken ct)
    {
        ThrowIfClosing();
        try
        {
            if (await _gate.WaitAsync(0, ct).ConfigureAwait(false)) return;   // free: no queueing at all
            if (Interlocked.Increment(ref _waiting) > limits.MaxQueuedRequests)
            {
                Interlocked.Decrement(ref _waiting);
                throw new PdfWorkerException(PdfErrorCode.Busy, "The PDF worker has too many requests waiting.");
            }
            try
            {
                using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
                if (!await _gate.WaitAsync(limits.QueueTimeout, linked.Token).ConfigureAwait(false))
                    throw new PdfWorkerException(PdfErrorCode.Busy, "The PDF worker is busy; the request waited too long.");
            }
            finally { Interlocked.Decrement(ref _waiting); }
        }
        catch (OperationCanceledException) when (Closing && !ct.IsCancellationRequested) { throw new ObjectDisposedException(nameof(PdfWorkerClient)); }
        catch (ObjectDisposedException) { throw new ObjectDisposedException(nameof(PdfWorkerClient)); }
        if (Closing) { Leave(); throw new ObjectDisposedException(nameof(PdfWorkerClient)); }
    }

    // ------------------------------------------------------------------ state

    private WorkerHealth Snapshot()
    {
        PruneFailures();
        var life = Current;
        var state = life switch
        {
            Life.Running => WorkerState.Ready, Life.Starting => WorkerState.Starting, Life.Failed => WorkerState.Failed,
            Life.Stopping => WorkerState.Stopping, Life.Stopped => WorkerState.Stopped, _ => WorkerState.NotStarted,
        };
        var ready = life == Life.Running;
        return new WorkerHealth(state, _generation, ready ? _last.OpenDocuments : 0, ready ? _last.NativeBytes : 0, ready ? _pid : 0, _failures.Count);
    }

    private void PruneFailures()
    {
        // A failure that is exactly FailureWindow old still counts; one tick older has expired.
        lock (_failures) { var now = Clock.GetTimestamp(); while (_failures.Count > 0 && Clock.GetElapsedTime(_failures.Peek(), now) > limits.FailureWindow) _failures.Dequeue(); }
    }

    private void RecordFailure() { lock (_failures) _failures.Enqueue(Clock.GetTimestamp()); PruneFailures(); }

    // ------------------------------------------------------------------ start

    private async Task EnsureStartedAsync(CancellationToken ct)
    {
        if (Current == Life.Running) return;
        PruneFailures();
        if (_failures.Count >= limits.MaxFailures)
            throw new PdfWorkerException(PdfErrorCode.WorkerUnavailable, "The PDF worker failed repeatedly and is not being restarted right now.");
        await StartAsync(ct).ConfigureAwait(false);
    }

    private async Task StartAsync(CancellationToken ct)
    {
        Release(Interlocked.Exchange(ref _res, null));   // nothing from an earlier worker survives
        Set(Life.Starting);
        var res = new Resources { PipeName = "pocketpdf-" + Guid.NewGuid().ToString("N") };
        try
        {
            res.Pipe = new NamedPipeServerStream(res.PipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            var info = new ProcessStartInfo(options.WorkerPath) { UseShellExecute = false, CreateNoWindow = true };
            info.ArgumentList.Add("--pipe"); info.ArgumentList.Add(res.PipeName);
            if (options.TestHooks) info.ArgumentList.Add("--test-hooks");
            if (options.StartupModeForTests is { } mode) info.ArgumentList.Add(mode);
            res.Process = Process.Start(info) ?? throw new InvalidOperationException("The worker process was not created.");
            Volatile.Write(ref _res, res);              // tracked from the moment it exists, so disposal can always find and stop it
            _pid = res.Process.Id;
            Interlocked.Increment(ref _started);
            ProcessStartedForTests?.Invoke(_pid);
            if (Closing) throw new OperationCanceledException(_lifetime.Token);

            // Fail closed: if the limit cannot be applied, the worker is stopped and never used.
            if (limiter is not null) res.Limit = limiter.Apply(res.Process, limits);
            else log.Warn("PDF worker started without an operating-system resource limit (test configuration).");

            using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct, _lifetime.Token);
            connect.CancelAfter(limits.StartTimeout);
            var connecting = res.Pipe.WaitForConnectionAsync(connect.Token);
            var exited = res.Process.WaitForExitAsync(connect.Token);
            var first = await Task.WhenAny(connecting, exited).ConfigureAwait(false);
            connect.Token.ThrowIfCancellationRequested();   // caller cancel, disposal or start timeout: a cancellation, not an exit
            if (first == exited && !connecting.IsCompletedSuccessfully)
            {
                Observe(connecting);
                throw new IOException("The worker exited before it connected.");
            }
            await connecting.ConfigureAwait(false);
            if (Closing) throw new OperationCanceledException(_lifetime.Token);
            _generation++;
            Set(Life.Running);
            log.Info($"PDF worker started (generation {_generation}, pid {_pid}).");

            if (options.LibraryPath is not null)
            {
                // The worker checks its own job limits, then the library hash, before it loads anything.
                var init = new WorkerRequest(0, WorkerOps.Init, LibraryPath: options.LibraryPath, LibrarySha256: options.LibrarySha256!.Value.Value,
                    RequiredJobMemoryBytes: limiter is not null ? limits.MaxProcessMemoryBytes : 0);
                _last = await RoundTripAsync(init, limits.StartTimeout, ct).ConfigureAwait(false);
                if (!_last.Ok) throw new InitRefused(_last.Error);
            }
        }
        catch (Exception e)
        {
            // Every path ends here with everything acquired so far released.
            if (Closing) { Release(Interlocked.Exchange(ref _res, null) ?? res); throw new ObjectDisposedException(nameof(PdfWorkerClient)); }
            Release(Interlocked.Exchange(ref _res, null) ?? res);
            Set(Life.Failed);
            switch (e)
            {
                case InitRefused refused:
                    RecordFailure(); log.Error($"PDF worker refused to start its engine ({refused.Code}).");
                    throw new PdfWorkerException(refused.Code, $"The PDF worker could not start its engine: {refused.Code}.");
                case PdfWorkerException:
                    throw;   // already recorded and logged where it was raised
                case OperationCanceledException when ct.IsCancellationRequested:
                    throw;   // the caller gave up; this is not a worker failure
                default:
                    RecordFailure(); log.Error($"PDF worker could not be started ({e.GetType().Name}).");
                    throw new PdfWorkerException(PdfErrorCode.WorkerUnavailable, "The PDF worker could not be started.");
            }
        }
    }

    private sealed class InitRefused(PdfErrorCode code) : Exception { public PdfErrorCode Code { get; } = code; }

    // ------------------------------------------------------------------ one request

    private async Task<WorkerResponse> RoundTripCheckedAsync(WorkerRequest request, TimeSpan timeout, CancellationToken ct)
    {
        var response = await RoundTripAsync(request, timeout, ct).ConfigureAwait(false);
        if (!response.Ok) throw new PdfWorkerException(response.Error, $"The worker refused the request: {response.Error}.");
        return response;
    }

    /// <summary>Sends one request and waits for the matching response. Any transport failure ends the worker.</summary>
    private async Task<WorkerResponse> RoundTripAsync(WorkerRequest request, TimeSpan timeout, CancellationToken ct)
    {
        var res = Volatile.Read(ref _res);
        var pipe = res?.Pipe;
        if (pipe is null || Current != Life.Running) throw new PdfWorkerException(PdfErrorCode.WorkerUnavailable, "No worker is running.");
        var id = ++_nextRequest;
        request = request with { Id = id };
        using var hard = new CancellationTokenSource();
        Task<WorkerResponse> read;
        try
        {
            await Wire.WriteAsync(pipe, request, hard.Token).ConfigureAwait(false);
            read = Wire.ReadAsync<WorkerResponse>(pipe, hard.Token);
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException) { throw Fail(PdfErrorCode.WorkerCrashed); }

        try
        {
            // The worker's exit is observed directly, not only through the pipe, so the decision below rests on process state.
            WorkerResponse response;
            var proc = res!.Process;
            var exited = proc is null ? Task.CompletedTask : proc.WaitForExitAsync(hard.Token);
            var first = await Task.WhenAny(read, exited, Task.Delay(timeout, ct)).ConfigureAwait(false);
            if (first != read)
            {
                if (!ct.IsCancellationRequested)
                {
                    if (first != exited) TimerFiredForTests?.Invoke(proc!);
                    // Re-examine at the decision point: the process has exited, or the pipe already reports its end, only if it crashed.
                    var gone = ProcessGone(proc) || (read.IsCompleted && !read.IsCompletedSuccessfully);
                    if (read.IsCompletedSuccessfully && read.Result.Id == id) { response = read.Result; goto answered; }
                    hard.Cancel(); Observe(read);
                    var code = gone ? PdfErrorCode.WorkerCrashed : PdfErrorCode.Timeout;
                    ClassifiedForTests?.Invoke(code, gone);
                    throw Fail(code);
                }
                // Caller cancelled. If the worker answers quickly we keep it; otherwise it is killed.
                var grace = await Task.WhenAny(read, Task.Delay(limits.CancelGrace)).ConfigureAwait(false);
                if (grace == read && read.IsCompletedSuccessfully && read.Result.Id == id)
                {
                    var late = read.Result;
                    if (late.Ok && request.Op == WorkerOps.Open) await TryCloseQuietlyAsync(late.DocumentId).ConfigureAwait(false);
                    throw new PdfWorkerException(PdfErrorCode.Cancelled, "The operation was cancelled.");
                }
                hard.Cancel(); Observe(read);
                Fail(PdfErrorCode.Cancelled, record: false);
                throw new PdfWorkerException(PdfErrorCode.Cancelled, "The operation was cancelled.");
            }
            response = await read.ConfigureAwait(false);
        answered:
            if (response.Id != id) throw Fail(PdfErrorCode.ProtocolError);
            _last = response.Ok ? response : _last;
            return response;
        }
        catch (Exception e) when (e is EndOfStreamException or IOException or ObjectDisposedException) { ClassifiedForTests?.Invoke(PdfErrorCode.WorkerCrashed, true); throw Fail(PdfErrorCode.WorkerCrashed); }
        catch (InvalidDataException) { throw Fail(PdfErrorCode.ProtocolError); }
    }

    private async Task TryCloseQuietlyAsync(int documentId)
    {
        try
        {
            using var cts = new CancellationTokenSource(limits.CancelGrace);
            await RoundTripAsync(new WorkerRequest(0, WorkerOps.Close, DocumentId: documentId), limits.CancelGrace, cts.Token).ConfigureAwait(false);
        }
        catch (PdfWorkerException) { /* worker is already marked failed if this did not work */ }
    }

    private static bool ProcessGone(Process? p) { try { return p is null || p.HasExited; } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return true; } }

    private static void Observe(Task t) => t.ContinueWith(x => _ = x.Exception, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously);

    /// <summary>Marks the worker failed, stops it and returns the exception for the caller to throw. While shutting down it reports disposal instead.</summary>
    private Exception Fail(PdfErrorCode code, bool record = true)
    {
        if (Closing) return new ObjectDisposedException(nameof(PdfWorkerClient));
        if (record) RecordFailure();
        log.Warn($"PDF worker failed (generation {_generation}, {code}); open documents in it are gone.");
        Release(Interlocked.Exchange(ref _res, null));
        if (!Closing) Set(Life.Failed);
        return new PdfWorkerException(code, code switch
        {
            PdfErrorCode.Timeout => "The PDF worker did not answer in time and was stopped.",
            PdfErrorCode.WorkerCrashed => "The PDF worker stopped unexpectedly.",
            PdfErrorCode.ProtocolError => "The PDF worker sent an invalid message and was stopped.",
            _ => "The PDF worker failed and was stopped.",
        });
    }

    // ------------------------------------------------------------------ release and dispose

    /// <summary>Stops the process (bounded wait) and releases the pipe, process object and job. Safe to call twice and from any thread.</summary>
    private void Release(Resources? res)
    {
        if (res is null) return;
        var process = Interlocked.Exchange(ref res.Process, null);
        if (process is not null)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); process.WaitForExit((int)Math.Min(limits.ShutdownTimeout.TotalMilliseconds, 5000)); }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { log.Warn($"Stopping the PDF worker raised {e.GetType().Name}."); }
            process.Dispose();
        }
        Interlocked.Exchange(ref res.Pipe, null)?.Dispose();
        Interlocked.Exchange(ref res.Limit, null)?.Dispose();     // closing the job also ends any process still in it (kill-on-close)
    }

    public ValueTask DisposeAsync()
    {
        lock (_disposeLock) _disposeTask ??= DisposeCoreAsync();
        return new ValueTask(_disposeTask);
    }

    private async Task DisposeCoreAsync()
    {
        Set(Life.Stopping);            // from here no request is accepted
        try { _lifetime.Cancel(); }    // ends a start in progress and wakes queued callers
        catch (ObjectDisposedException) { }

        var gotGate = false;
        try { gotGate = await _gate.WaitAsync(limits.ShutdownTimeout).ConfigureAwait(false); } catch (ObjectDisposedException) { }
        if (gotGate)
        {
            try { await GracefulShutdownAsync().ConfigureAwait(false); }
            finally { Release(Interlocked.Exchange(ref _res, null)); Leave(); }
        }
        else
        {
            // A request or a start is still running. Do not wait for it: stop the worker so that it fails by itself, then give it
            // a bounded time to unwind.
            log.Warn("PDF worker was stopped during shutdown because a request was still running.");
            Release(Interlocked.Exchange(ref _res, null));
            try { if (await _gate.WaitAsync(limits.ShutdownTimeout).ConfigureAwait(false)) { Release(Interlocked.Exchange(ref _res, null)); Leave(); } }
            catch (ObjectDisposedException) { }
        }
        Release(Interlocked.Exchange(ref _res, null));   // a start that raced with us may have stored one more
        Set(Life.Stopped);
        _lifetime.Dispose();
        _gate.Dispose();
    }

    private async Task GracefulShutdownAsync()
    {
        var res = Volatile.Read(ref _res);
        if (res?.Pipe is null || res.Process is null) return;
        try
        {
            using var cts = new CancellationTokenSource(limits.ShutdownTimeout);
            await Wire.WriteAsync(res.Pipe, new WorkerRequest(++_nextRequest, WorkerOps.Shutdown), cts.Token).ConfigureAwait(false);
            await Wire.ReadAsync<WorkerResponse>(res.Pipe, cts.Token).ConfigureAwait(false);
            res.Process.WaitForExit((int)limits.ShutdownTimeout.TotalMilliseconds);
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or InvalidDataException or ObjectDisposedException or InvalidOperationException) { }
    }
}
