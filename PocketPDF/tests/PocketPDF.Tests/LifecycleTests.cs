using System.Diagnostics;
using PocketPDF.Application;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Tests;

/// <summary>Finding 1: start, stop and dispose are deterministic and release every resource. Uses real worker processes (test hooks, no PDFium).</summary>
public sealed class LifecycleTests : IDisposable
{
    private sealed class QuietLog : IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    private sealed class CountingLimiter(bool fail = false) : IWorkerProcessLimiter
    {
        public int Applied, Released;
        public IDisposable Apply(Process process, WorkerLimits limits)
        {
            if (fail) throw new InvalidOperationException("limit refused");
            Interlocked.Increment(ref Applied);
            return new Handle(this);
        }
        private sealed class Handle(CountingLimiter owner) : IDisposable
        {
            private int _done;
            public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) Interlocked.Increment(ref owner.Released); }
        }
    }

    private readonly List<PdfWorkerClient> _clients = [];
    public void Dispose() { foreach (var c in _clients) c.DisposeAsync().AsTask().GetAwaiter().GetResult(); }

    private static string WorkerPath => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "PocketPDF.Worker.exe" : "PocketPDF.Worker");
    private static WorkerLimits Fast() => new() { StartTimeout = TimeSpan.FromSeconds(10), RequestTimeout = TimeSpan.FromSeconds(20), HealthTimeout = TimeSpan.FromSeconds(2), CancelGrace = TimeSpan.FromMilliseconds(100), ShutdownTimeout = TimeSpan.FromMilliseconds(500), MaxFailures = 100, MaxQueuedRequests = 2 };
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(10);   // an upper bound for waiting on an event, never a delay

    private PdfWorkerClient Make(WorkerLimits? limits = null, IWorkerProcessLimiter? limiter = null, string? mode = null)
    {
        var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(WorkerPath).WithStartupMode(mode), limits ?? Fast(), new QuietLog(), limiter);
        _clients.Add(client);
        return client;
    }

    private static bool Alive(int pid) { try { using var p = Process.GetProcessById(pid); return !p.HasExited; } catch (ArgumentException) { return false; } }

    private static async Task<T> Expect<T>(Task task) where T : Exception
    {
        try { await task; }
        catch (T e) { return e; }
        throw new Exception($"Expected {typeof(T).Name}.");
    }

    private static void NothingHeld(PdfWorkerClient c)
    {
        var held = c.HeldResources;
        Check.True(!held.Process && !held.Pipe && !held.Limit);
        Check.True(c.PipeNameForTests is null);
    }

    /// <summary>Waits for the request that is running to be visibly in flight: state Busy. Polls an observable condition, not a fixed delay.</summary>
    private static async Task WaitUntilBusy(PdfWorkerClient c)
    {
        using var cts = new CancellationTokenSource(Bound);
        while ((await c.CheckHealthAsync()).State != WorkerState.Busy) await Task.Yield();
        cts.Token.ThrowIfCancellationRequested();
    }

    [Test] public async Task L01_dispose_before_startup_leaves_nothing_and_never_starts_a_worker()
    {
        var limiter = new CountingLimiter();
        var client = Make(limiter: limiter);
        await client.DisposeAsync();
        Check.Equal(WorkerState.Stopped, (await client.CheckHealthAsync()).State);
        Check.Equal(0, client.Generation);
        Check.Equal(0, limiter.Applied);
        NothingHeld(client);
    }

    [Test] public async Task L02_dispose_during_startup_ends_the_start_and_stops_the_process()
    {
        var limiter = new CountingLimiter();
        var client = Make(Fast() with { StartTimeout = TimeSpan.FromMinutes(5) }, limiter, "--test-startup-hang");
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ProcessStartedForTests = pid => started.TrySetResult(pid);
        var start = client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = await started.Task.WaitAsync(Bound);            // the process exists; the pipe never connects
        Check.True(Alive(pid));
        await client.DisposeAsync().AsTask().WaitAsync(Bound);
        await Expect<ObjectDisposedException>(start);
        Check.True(!Alive(pid));
        Check.Equal(limiter.Applied, limiter.Released);
        NothingHeld(client);
    }

    [Test] public async Task L03_dispose_after_successful_startup_stops_the_worker_and_releases_everything()
    {
        var limiter = new CountingLimiter();
        var client = Make(limiter: limiter);
        Check.True((await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default)).Ok);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        Check.Equal(1, limiter.Applied);
        await client.DisposeAsync();
        Check.True(!Alive(pid));
        Check.Equal(1, limiter.Released);
        Check.Equal(WorkerState.Stopped, (await client.CheckHealthAsync()).State);
        NothingHeld(client);
    }

    [Test] public async Task L04_dispose_during_an_active_request_is_bounded_and_fails_that_request()
    {
        var limiter = new CountingLimiter();
        var client = Make(limiter: limiter);
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var running = client.SendAsync(new WorkerRequest(0, WorkerOps.TestHang), default);
        await WaitUntilBusy(client);
        var watch = Stopwatch.StartNew();
        await client.DisposeAsync().AsTask().WaitAsync(Bound);
        Check.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        await Expect<ObjectDisposedException>(running);
        Check.True(!Alive(pid));
        Check.Equal(limiter.Applied, limiter.Released);
        NothingHeld(client);
    }

    [Test] public async Task L05_dispose_after_a_worker_crash_is_clean()
    {
        var limiter = new CountingLimiter();
        var client = Make(limiter: limiter);
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        Check.Equal(PdfErrorCode.WorkerCrashed, (await Expect<PdfWorkerException>(client.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default))).Code);
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);
        NothingHeld(client);                                       // the crash already released everything
        await client.DisposeAsync();
        Check.True(!Alive(pid));
        Check.Equal(limiter.Applied, limiter.Released);
        Check.Equal(WorkerState.Stopped, (await client.CheckHealthAsync()).State);
    }

    [Test] public async Task L06_a_worker_that_exits_before_connecting_fails_the_start_at_once_and_is_cleaned_up()
    {
        var limiter = new CountingLimiter();
        var client = Make(Fast() with { StartTimeout = TimeSpan.FromSeconds(30) }, limiter, "--test-startup-exit");
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ProcessStartedForTests = pid => started.TrySetResult(pid);
        var watch = Stopwatch.StartNew();
        var error = await Expect<PdfWorkerException>(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default));
        Check.Equal(PdfErrorCode.WorkerUnavailable, error.Code);
        Check.True(watch.Elapsed < TimeSpan.FromSeconds(20));      // did not wait for the 30 s start timeout
        Check.True(!Alive(await started.Task.WaitAsync(Bound)));
        Check.Equal(limiter.Applied, limiter.Released);
        Check.Equal(1, (await client.CheckHealthAsync()).FailuresInWindow);
        NothingHeld(client);
    }

    [Test] public async Task L07_startup_timeout_kills_the_silent_worker_and_cleans_up()
    {
        var limiter = new CountingLimiter();
        var client = Make(Fast() with { StartTimeout = TimeSpan.FromMilliseconds(500) }, limiter, "--test-startup-hang");
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ProcessStartedForTests = pid => started.TrySetResult(pid);
        var error = await Expect<PdfWorkerException>(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default));
        Check.Equal(PdfErrorCode.WorkerUnavailable, error.Code);
        Check.True(!Alive(await started.Task.WaitAsync(Bound)));
        Check.Equal(limiter.Applied, limiter.Released);
        NothingHeld(client);
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);
    }

    [Test] public async Task L08_caller_cancelling_a_start_cleans_up_and_is_not_counted_as_a_worker_failure()
    {
        var limiter = new CountingLimiter();
        var client = Make(Fast() with { StartTimeout = TimeSpan.FromMinutes(5) }, limiter, "--test-startup-hang");
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ProcessStartedForTests = pid => started.TrySetResult(pid);
        using var cts = new CancellationTokenSource();
        var start = client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), cts.Token);
        var pid = await started.Task.WaitAsync(Bound);
        cts.Cancel();
        await Expect<OperationCanceledException>(start);
        Check.True(!Alive(pid));
        Check.Equal(limiter.Applied, limiter.Released);
        Check.Equal(0, (await client.CheckHealthAsync()).FailuresInWindow);
        NothingHeld(client);
    }

    [Test] public async Task L09_repeated_and_concurrent_disposal_is_safe()
    {
        var client = Make(limiter: new CountingLimiter());
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        await Task.WhenAll(client.DisposeAsync().AsTask(), client.DisposeAsync().AsTask(), client.DisposeAsync().AsTask());
        await client.DisposeAsync();
        await client.DisposeAsync();
        NothingHeld(client);
    }

    [Test] public async Task L10_no_request_is_accepted_after_disposal()
    {
        var client = Make();
        await client.DisposeAsync();
        await Expect<ObjectDisposedException>(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default));
        await Expect<ObjectDisposedException>(client.OpenAsync(Path.GetFullPath("x.pdf"), null));
        await Expect<ObjectDisposedException>(client.CloseAsync(new PdfDocumentHandle(1, 1)));
        Check.Equal(WorkerState.Stopped, (await client.CheckHealthAsync()).State);
        Check.Equal(0, client.Generation);
    }

    [Test] public async Task L11_callers_waiting_in_the_queue_are_released_when_the_client_is_disposed()
    {
        var client = Make(Fast() with { QueueTimeout = TimeSpan.FromMinutes(1) });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var running = client.SendAsync(new WorkerRequest(0, WorkerOps.TestHang), default);
        await WaitUntilBusy(client);
        var queued = client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        await client.DisposeAsync().AsTask().WaitAsync(Bound);
        await Expect<ObjectDisposedException>(queued).WaitAsync(Bound);
        await Expect<ObjectDisposedException>(running).WaitAsync(Bound);
    }

    [Test] public async Task L12_repeated_start_and_stop_cycles_leak_no_process_no_job_and_no_host_handles()
    {
        var limiter = new CountingLimiter();
        var client = Make(limiter: limiter);
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);   // warm up the runtime's own handles
        await client.DisposeAsync();
        var before = HostHandles();
        var pids = new List<int>();
        for (var i = 0; i < 12; i++)
        {
            var c = Make(limiter: limiter);
            await c.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
            pids.Add((await c.CheckHealthAsync()).ProcessId);
            await c.DisposeAsync();
            NothingHeld(c);
        }
        Check.True(pids.All(p => !Alive(p)));
        Check.Equal(limiter.Applied, limiter.Released);
        Check.True(HostHandles() - before <= 6);   // 12 cycles would add dozens if pipe or process handles leaked
    }

    private static int HostHandles()
    {
        for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); }
        return OperatingSystem.IsWindows() ? Process.GetCurrentProcess().HandleCount : Directory.GetFileSystemEntries("/proc/self/fd").Length;
    }

    [Test] public async Task L13_a_limiter_that_fails_stops_the_worker_it_was_given_and_nothing_is_kept()
    {
        var client = Make(limiter: new CountingLimiter(fail: true));
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ProcessStartedForTests = pid => started.TrySetResult(pid);
        Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect<PdfWorkerException>(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default))).Code);
        Check.True(!Alive(await started.Task.WaitAsync(Bound)));
        NothingHeld(client);
    }

    // ---- Finding 3: the limiter is mandatory ----

    [Test] public void L14_a_production_client_without_a_limiter_is_refused_at_construction()
    {
        var hash = new string('a', 64);
        var production = new WorkerStartOptions(WorkerPath, Path.GetFullPath("pdfium-not-needed-here"), hash);
        try { _ = new PdfWorkerClient(production, new WorkerLimits(), new QuietLog(), null); throw new Exception("accepted"); }
        catch (ArgumentException) { }
    }

    [Test] public async Task L15_the_worker_refuses_to_start_its_engine_unless_the_job_limits_are_verified_in_the_worker_itself()
    {
        // A limiter that reports success but applies nothing: the host would be fooled, the worker must not be.
        var limiter = new CountingLimiter();
        var production = new WorkerStartOptions(WorkerPath, Path.GetFullPath("pdfium-not-needed-here"), new string('a', 64));
        var client = new PdfWorkerClient(production, new WorkerLimits(), new QuietLog(), limiter);
        _clients.Add(client);
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ProcessStartedForTests = pid => started.TrySetResult(pid);
        var error = await Expect<PdfWorkerException>(client.OpenAsync(Path.GetFullPath("any.pdf"), null));
        Check.Equal(PdfErrorCode.JobLimitNotApplied, error.Code);       // on Windows with a real job this check passes; here no job exists
        Check.True(!Alive(await started.Task.WaitAsync(Bound)));
        Check.Equal(limiter.Applied, limiter.Released);
        NothingHeld(client);
    }
}
