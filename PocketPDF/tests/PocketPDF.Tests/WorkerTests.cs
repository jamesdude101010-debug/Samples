using System.Diagnostics;
using PocketPDF.Application;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Tests;

/// <summary>
/// Process-plumbing tests. They start the real worker executable with --test-hooks and without a PDFium library, so they prove
/// start, IPC, timeout, cancellation, crash, restart and disposal. Nothing here pretends to render or parse a PDF; the tests
/// that open real PDFs are in tests/PocketPDF.Worker.IntegrationTests and need the PDFium library.
/// </summary>
public sealed class WorkerTests : IDisposable
{
    internal sealed class QuietLogForTests : IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    private sealed class CaptureLog : IAppLog
    {
        public List<string> All { get; } = [];
        public void Info(string message) { lock (All) All.Add(message); }
        public void Warn(string message) { lock (All) All.Add(message); }
        public void Error(string message, Exception? exception = null) { lock (All) All.Add(message + exception?.Message); }
    }

    private sealed class RecordingLimiter(bool fail = false) : IWorkerProcessLimiter
    {
        public int Applied;
        public int Released;
        public IDisposable Apply(Process process, WorkerLimits limits)
        {
            if (fail) throw new InvalidOperationException("limit refused");
            Applied++;
            return new Release(this);
        }
        private sealed class Release(RecordingLimiter owner) : IDisposable { public void Dispose() => owner.Released++; }
    }

    private readonly CaptureLog _log = new();
    private readonly List<PdfWorkerClient> _clients = [];

    public void Dispose() { foreach (var c in _clients) c.DisposeAsync().AsTask().GetAwaiter().GetResult(); }

    private static string WorkerPath => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "PocketPDF.Worker.exe" : "PocketPDF.Worker");

    private static WorkerLimits Fast(int maxFailures = 3) => new()
    {
        StartTimeout = TimeSpan.FromSeconds(10), RequestTimeout = TimeSpan.FromMilliseconds(800), HealthTimeout = TimeSpan.FromMilliseconds(800),
        CancelGrace = TimeSpan.FromMilliseconds(100), ShutdownTimeout = TimeSpan.FromSeconds(2), MaxFailures = maxFailures,
    };

    private PdfWorkerClient Make(WorkerLimits? limits = null, string? worker = null, IWorkerProcessLimiter? limiter = null)
    {
        var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(worker ?? WorkerPath), limits ?? Fast(), _log, limiter);
        _clients.Add(client);
        return client;
    }

    private static bool Alive(int pid) { try { using var p = Process.GetProcessById(pid); return !p.HasExited; } catch (ArgumentException) { return false; } }

    private static async Task<PdfWorkerException> Expect(Task task)
    {
        try { await task; }
        catch (PdfWorkerException e) { return e; }
        throw new Exception("Expected a PdfWorkerException.");
    }

    // ---- protocol ----

    [Test] public async Task W01_wire_round_trips_a_message()
    {
        var stream = new MemoryStream();
        await Wire.WriteAsync(stream, new WorkerRequest(7, WorkerOps.Ping), CancellationToken.None);
        stream.Position = 0;
        var back = await Wire.ReadAsync<WorkerRequest>(stream, CancellationToken.None);
        Check.Equal(7, back.Id);
        Check.Equal(WorkerOps.Ping, back.Op);
    }

    [Test] public async Task W02_wire_rejects_bad_lengths_before_allocating()
    {
        foreach (var length in new[] { 0, 1, -5, Wire.MaxMessageBytes + 1, int.MaxValue })
        {
            var stream = new MemoryStream(BitConverter.GetBytes(length));
            try { await Wire.ReadAsync<WorkerRequest>(stream, CancellationToken.None); throw new Exception("accepted " + length); }
            catch (InvalidDataException) { }
        }
    }

    [Test] public async Task W03_wire_rejects_malformed_json_and_oversize_writes()
    {
        var bad = new byte[] { 3, 0, 0, 0, (byte)'x', (byte)'y', (byte)'z' };
        try { await Wire.ReadAsync<WorkerRequest>(new MemoryStream(bad), CancellationToken.None); throw new Exception("accepted"); }
        catch (InvalidDataException) { }
        try { await Wire.WriteAsync(new MemoryStream(), new WorkerRequest(1, "x", Path: new string('a', Wire.MaxMessageBytes)), CancellationToken.None); throw new Exception("accepted"); }
        catch (InvalidDataException) { }
    }

    [Test] public void W04_request_text_never_contains_the_password_or_path()
    {
        var text = new WorkerRequest(1, WorkerOps.Open, Path: "/secret/folder/file.pdf", Password: "hunter2-secret").ToString();
        Check.True(!text.Contains("hunter2") && !text.Contains("secret") && !text.Contains("file.pdf"));
    }

    // ---- start, health, shutdown ----

    [Test] public async Task W05_worker_starts_answers_health_and_runs_in_its_own_process()
    {
        var limiter = new RecordingLimiter();
        var client = Make(limiter: limiter);
        Check.Equal(WorkerState.NotStarted, (await client.CheckHealthAsync()).State);
        var response = await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        Check.True(response.Ok);
        var health = await client.CheckHealthAsync();
        Check.Equal(WorkerState.Ready, health.State);
        Check.Equal(1, health.Generation);
        Check.True(health.ProcessId != 0 && health.ProcessId != Environment.ProcessId);
        Check.Equal(1, limiter.Applied);
    }

    [Test] public async Task W06_dispose_stops_the_worker_releases_the_limit_and_rejects_later_use()
    {
        var limiter = new RecordingLimiter();
        var client = Make(limiter: limiter);
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        await client.DisposeAsync();
        Check.True(!Alive(pid));
        Check.Equal(1, limiter.Released);
        try { await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default); throw new Exception("used after dispose"); }
        catch (ObjectDisposedException) { }
        await client.DisposeAsync(); // idempotent
    }

    [Test] public async Task W07_startup_failure_is_reported_and_the_host_stays_responsive()
    {
        var client = Make(worker: Path.Combine(_temp(), "does-not-exist"));
        var error = await Expect(client.OpenAsync(Path.Combine(_temp(), "a.pdf"), null));
        Check.Equal(PdfErrorCode.WorkerUnavailable, error.Code);
        var health = await client.CheckHealthAsync();
        Check.Equal(WorkerState.Failed, health.State);       // lifecycle change: a start that failed is Failed, not NotStarted
        Check.Equal(1, health.FailuresInWindow);
    }

    [Test] public async Task W08_a_program_that_exits_without_connecting_counts_as_a_failed_start()
    {
        // A program that starts, never connects to the pipe and exits: the start must fail within the start timeout.
        var bad = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/true"), Fast() with { StartTimeout = TimeSpan.FromSeconds(1) }, _log, null);
        _clients.Add(bad);
        var error = await Expect(bad.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default));
        Check.Equal(PdfErrorCode.WorkerUnavailable, error.Code);
    }

    [Test] public async Task W09_a_limit_that_cannot_be_applied_means_the_worker_is_not_used()
    {
        var client = Make(limiter: new RecordingLimiter(fail: true));
        var error = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default));
        Check.Equal(PdfErrorCode.WorkerUnavailable, error.Code);
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);   // lifecycle change, see W07
    }

    [Test] public async Task W10_without_a_pdfium_library_opening_fails_honestly()
    {
        var client = Make();
        var error = await Expect(client.OpenAsync(Path.Combine(_temp(), "x.pdf"), null));
        Check.Equal(PdfErrorCode.EngineNotInitialized, error.Code);
        Check.Equal(WorkerState.Ready, (await client.CheckHealthAsync()).State); // a refused request is not a worker failure
    }

    [Test] public async Task W11_unknown_operations_and_hook_operations_without_hooks_are_refused()
    {
        var plain = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(WorkerPath, hooks: false), Fast(), _log, null);
        _clients.Add(plain);
        var error = await Expect(plain.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default));
        Check.Equal(PdfErrorCode.InvalidRequest, error.Code);
        var again = await Expect(plain.SendAsync(new WorkerRequest(0, "no.such.op"), default));
        Check.Equal(PdfErrorCode.InvalidRequest, again.Code);
        Check.Equal(WorkerState.Ready, (await plain.CheckHealthAsync()).State);
    }

    // ---- failure handling ----

    [Test] public async Task W12_crash_during_an_operation_is_reported_and_the_worker_restarts()
    {
        var client = Make();
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var first = (await client.CheckHealthAsync()).ProcessId;
        var error = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default));
        Check.Equal(PdfErrorCode.WorkerCrashed, error.Code);
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);   // restart on demand
        var health = await client.CheckHealthAsync();
        Check.Equal(WorkerState.Ready, health.State);
        Check.Equal(2, health.Generation);
        Check.True(health.ProcessId != first);
        Check.True(!Alive(first));
    }

    [Test] public async Task W13_a_hung_worker_times_out_is_killed_and_the_host_keeps_running()
    {
        var client = Make();
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var hang = client.SendAsync(new WorkerRequest(0, WorkerOps.TestHang), default);
        var heartbeat = Task.Delay(100);      // the calling side is not blocked while the worker hangs
        await heartbeat;
        Check.True(!hang.IsCompleted);
        var error = await Expect(hang);
        Check.Equal(PdfErrorCode.Timeout, error.Code);
        Check.True(!Alive(pid));
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);
    }

    [Test] public async Task W14_cancel_during_ipc_wait_ends_the_call_and_kills_a_worker_that_ignores_it_after_the_grace()
    {
        var client = Make(Fast() with { RequestTimeout = TimeSpan.FromSeconds(20) });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
        var watch = Stopwatch.StartNew();
        var error = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestSlow, Milliseconds: 10_000), cts.Token));
        Check.Equal(PdfErrorCode.Cancelled, error.Code);
        Check.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Check.True(!Alive(pid));
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);   // usable again
    }

    [Test] public async Task W15_cancel_during_ipc_wait_keeps_the_worker_when_it_answers_inside_the_grace()
    {
        var client = Make(Fast() with { RequestTimeout = TimeSpan.FromSeconds(20), CancelGrace = TimeSpan.FromSeconds(3) });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        var error = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestSlow, Milliseconds: 600), cts.Token));
        Check.Equal(PdfErrorCode.Cancelled, error.Code);
        Check.Equal(pid, (await client.CheckHealthAsync()).ProcessId);
    }

    [Test] public async Task W16_pre_cancelled_token_is_rejected_before_any_worker_is_started()
    {
        var client = Make();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        try { await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), cts.Token); throw new Exception("ran"); }
        catch (OperationCanceledException) { }
        Check.Equal(WorkerState.NotStarted, (await client.CheckHealthAsync()).State);
    }

    [Test] public async Task W17_garbage_from_the_worker_is_a_protocol_error_not_a_hang()
    {
        var client = Make();
        var error = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestGarbage), default));
        Check.True(error.Code is PdfErrorCode.ProtocolError or PdfErrorCode.WorkerCrashed);
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);
    }

    [Test] public async Task W18_repeated_failures_stop_restarts_instead_of_retrying_forever()
    {
        var client = Make(Fast(maxFailures: 2));
        for (var i = 0; i < 2; i++)
            Check.Equal(PdfErrorCode.WorkerCrashed, (await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default))).Code);
        var error = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default));
        Check.Equal(PdfErrorCode.WorkerUnavailable, error.Code);
        Check.Equal(2, client.Generation);   // no third process was started
    }

    [Test] public async Task W19_many_sequential_requests_and_restarts_leave_no_stray_processes()
    {
        var client = Make(Fast(maxFailures: 50));
        var pids = new List<int>();
        for (var i = 0; i < 5; i++)
        {
            await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
            pids.Add((await client.CheckHealthAsync()).ProcessId);
            await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default));
        }
        Check.Equal(5, pids.Distinct().Count());
        Check.True(pids.All(p => !Alive(p)));
        for (var i = 0; i < 30; i++) Check.True((await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default)).Ok);
    }

    [Test] public async Task W20_stale_handles_from_an_earlier_worker_are_ignored_on_close()
    {
        var client = Make();
        await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default));
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        await client.CloseAsync(new PdfDocumentHandle(1, 1));   // generation 1 is gone: nothing to close, no error
        Check.Equal(WorkerState.Ready, (await client.CheckHealthAsync()).State);
    }

    [Test] public async Task W21_logs_never_contain_paths_or_passwords()
    {
        var secretPath = Path.Combine(_temp(), "very-private-name.pdf");
        var client = Make();
        await Expect(client.OpenAsync(secretPath, "hunter2-secret"));
        await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default));
        string[] lines; lock (_log.All) lines = [.. _log.All];
        Check.True(lines.Length > 0);
        Check.True(lines.All(l => !l.Contains("hunter2") && !l.Contains("very-private") && !l.Contains(_temp())));
    }

    // ---- stabilization: budget, bounded waits, correlation ----

    [Test] public void W22_default_limits_are_internally_consistent()
    {
        var d = new WorkerLimits();
        d.Validate();
        Check.True(d.WorstCaseBytes <= d.MaxProcessMemoryBytes);
        Check.True(d.MaxFileBytes <= d.MaxAggregateDocumentBytes);
        // The Stage 1 numbers (512 MiB per file, 8 documents, 1 GiB process) were contradictory and must stay rejected.
        var stage1 = d with { MaxFileBytes = 512L << 20, MaxAggregateDocumentBytes = 8 * (512L << 20) };
        try { stage1.Validate(); throw new Exception("accepted"); } catch (ArgumentException) { }
    }

    [Test] public void W23_validation_rejects_each_kind_of_contradiction()
    {
        var d = new WorkerLimits();
        WorkerLimits[] bad =
        [
            d with { MaxFileBytes = d.MaxAggregateDocumentBytes + 1 }, d with { MaxFileBytes = 0 }, d with { MaxOpenDocuments = 0 },
            d with { MaxProcessMemoryBytes = d.WorstCaseBytes - 1 }, d with { ParseOverheadFactor = 0.5 }, d with { MaxFailures = 0 },
            d with { RequestTimeout = TimeSpan.Zero }, d with { MaxQueuedRequests = -1 }, d with { MaxProcessMemoryBytes = 0 },
        ];
        foreach (var limits in bad)
        {
            try { limits.Validate(); throw new Exception("accepted " + limits); } catch (ArgumentException) { }
        }
        (d with { MaxProcessMemoryBytes = d.WorstCaseBytes }).Validate();   // the exact boundary is allowed
    }

    [Test] public void W24_the_client_refuses_inconsistent_limits_at_construction()
    {
        try { _ = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(WorkerPath), new WorkerLimits { MaxProcessMemoryBytes = 1L << 20 }, _log, null); throw new Exception("accepted"); }
        catch (ArgumentException) { }
    }

    [Test] public void W25_render_limits_refuse_oversize_nan_and_overflow()
    {
        Check.True(RenderLimits.TryPixelSize(612, 792, 1, 0, out var w, out var h) && w == 612 && h == 792);
        Check.True(RenderLimits.TryPixelSize(8000, 8000, 1, 0, out _, out _));              // exactly 64,000,000 pixels
        Check.True(!RenderLimits.TryPixelSize(8000, 8001, 1, 0, out _, out _));             // one row over
        Check.True(RenderLimits.TryPixelSize(32767, 1, 1, 0, out _, out _));                // side limit, inclusive
        Check.True(!RenderLimits.TryPixelSize(32768, 1, 1, 0, out _, out _));
        Check.True(!RenderLimits.TryPixelSize(1, 32768, 1, 1, out _, out _));               // rotation swaps sides
        Check.True(!RenderLimits.TryPixelSize(double.NaN, 100, 1, 0, out _, out _));
        Check.True(!RenderLimits.TryPixelSize(100, 100, double.PositiveInfinity, 0, out _, out _));
        Check.True(!RenderLimits.TryPixelSize(1e300, 1e300, 1e300, 0, out _, out _));
        Check.True(RenderLimits.TryPixelSize(0, -5, 1, 0, out var a, out var b) && a == 1 && b == 1);   // never zero-sized
        Check.Equal(256_000_000L, RenderLimits.MaxBitmapBytes);
    }

    [Test] public async Task W26_requests_beyond_the_queue_are_refused_at_once_and_health_never_blocks()
    {
        var client = Make(Fast() with { RequestTimeout = TimeSpan.FromSeconds(20), MaxQueuedRequests = 1, QueueTimeout = TimeSpan.FromSeconds(10), CancelGrace = TimeSpan.FromMilliseconds(100) });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var running = client.SendAsync(new WorkerRequest(0, WorkerOps.TestSlow, Milliseconds: 1500), default);
        await Task.Delay(200);
        var watch = Stopwatch.StartNew();
        var health = await client.CheckHealthAsync();
        Check.Equal(WorkerState.Busy, health.State);
        Check.True(watch.ElapsedMilliseconds < 1500);
        var queued = client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);        // the one allowed to wait
        await Task.Delay(100);
        watch.Restart();
        var refused = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default));
        Check.Equal(PdfErrorCode.Busy, refused.Code);
        Check.True(watch.ElapsedMilliseconds < 1500);
        Check.True((await running).Ok);
        Check.True((await queued).Ok);       // the refused request did not disturb the others
        Check.Equal(1, client.Generation);
    }

    [Test] public async Task W27_a_request_that_waits_too_long_for_its_turn_is_refused_without_touching_the_worker()
    {
        var client = Make(Fast() with { RequestTimeout = TimeSpan.FromSeconds(20), QueueTimeout = TimeSpan.FromMilliseconds(300), MaxQueuedRequests = 4 });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var running = client.SendAsync(new WorkerRequest(0, WorkerOps.TestSlow, Milliseconds: 1200), default);
        await Task.Delay(100);
        var error = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default));
        Check.Equal(PdfErrorCode.Busy, error.Code);
        Check.True((await running).Ok);
        Check.Equal(1, client.Generation);
    }

    [Test] public async Task W28_dispose_does_not_wait_behind_a_running_request()
    {
        var client = Make(Fast() with { RequestTimeout = TimeSpan.FromSeconds(30), ShutdownTimeout = TimeSpan.FromMilliseconds(300) });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var running = client.SendAsync(new WorkerRequest(0, WorkerOps.TestHang), default);
        await Task.Delay(150);
        var watch = Stopwatch.StartNew();
        await client.DisposeAsync();
        Check.True(watch.Elapsed < TimeSpan.FromSeconds(3));
        try { await running; throw new Exception("the request succeeded"); }                 // the request fails; it does not hang
        catch (ObjectDisposedException) { }
        Check.True(!Alive(pid));
    }

    [Test] public async Task W29_an_answer_with_the_wrong_request_id_is_never_accepted()
    {
        var client = Make();
        var error = await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestWrongId), default));
        Check.Equal(PdfErrorCode.ProtocolError, error.Code);
        Check.Equal(WorkerState.Failed, (await client.CheckHealthAsync()).State);
        Check.True((await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default)).Ok);   // fresh pipe: nothing stale can arrive
    }

    [Test] public async Task W30_after_cancel_timeout_kill_of_an_artificial_slow_operation_no_late_answer_reaches_the_next_request()
    {
        var client = Make(Fast() with { RequestTimeout = TimeSpan.FromSeconds(20) });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestSlow, Milliseconds: 700), cts.Token));
        await Task.Delay(900);                                    // the slow request would have answered by now
        var next = await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        Check.True(next.Ok && next.Generation == 2);
    }

    [Test] public async Task W31_the_restart_window_expires_so_failures_do_not_lock_the_worker_out_forever()
    {
        // Rewritten for the Windows repair: the window runs on an injected monotonic clock, so the test no longer depends on how long a
        // crash takes to finish. The original used a 600 ms real-time window; on Windows two crashes took longer than that.
        var clock = new ManualClock();
        var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(WorkerPath), Fast(maxFailures: 2) with { FailureWindow = TimeSpan.FromMilliseconds(600) }, _log, null) { ClockForTests = clock };
        _clients.Add(client);
        for (var i = 0; i < 2; i++) await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestCrash), default));
        Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default))).Code);
        clock.Advance(TimeSpan.FromMilliseconds(601));
        Check.True((await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default)).Ok);
    }

    // ---- stabilization: PDF action surface ----

    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }

    [Test] public void W32_the_pdfium_bindings_import_exactly_the_audited_functions_and_no_action_or_form_api()
    {
        var text = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.Pdf.Pdfium", "PdfiumNative.cs"));
        var imported = System.Text.RegularExpressions.Regex.Matches(text, @"\[LibraryImport\(Lib\)\][^;]*?\b(FPDF\w+)\(").Select(m => m.Groups[1].Value).Order().ToArray();
        // Phase 2C deliberately extends the six Stage 1 functions by the eight render functions that the Phase 2A spike exercised
        // (docs/PHASE2C_RENDER_PATH_REPORT.md), the viewer step adds the ten text-search and coordinate functions the same spike used for its search check, and the outline step adds five bookmark functions (title, destination, first child, next sibling, destination page). The outline step deliberately does NOT import FPDFBookmark_GetAction or any action reader: the ban list below (FPDFAction, FPDFLink_GetAction, ...) is unchanged and a bookmark can only mean "go to page N". The list is still exact: any other import, and every banned name below, still fails.
        Check.Equal("FPDF_CloseDocument,FPDF_ClosePage,FPDF_DestroyLibrary,FPDF_GetLastError,FPDF_GetPageCount,FPDF_GetPageHeightF,FPDF_GetPageWidthF,FPDF_InitLibraryWithConfig,FPDF_LoadMemDocument64,FPDF_LoadPage,FPDF_PageToDevice,FPDF_RenderPageBitmap,FPDFBitmap_CreateEx,FPDFBitmap_Destroy,FPDFBitmap_FillRect,FPDFBookmark_GetDest,FPDFBookmark_GetFirstChild,FPDFBookmark_GetNextSibling,FPDFBookmark_GetTitle,FPDFDest_GetDestPageIndex,FPDFText_ClosePage,FPDFText_CountRects,FPDFText_FindClose,FPDFText_FindNext,FPDFText_FindStart,FPDFText_GetRect,FPDFText_GetSchCount,FPDFText_GetSchResultIndex,FPDFText_LoadPage", string.Join(",", imported));
        foreach (var banned in new[] { "FORM_", "FPDFDOC_Init", "FPDFAction", "FPDFLink_GetAction", "FPDF_FFL", "FPDFDOC_ExitFormFill", "FPDFAnnot", "FPDF_FORMFILLINFO", "FSDK_", "IPDF_JS", "SetFormFieldHighlight", "FPDFDoc_Get" })
            Check.True(!text.Contains(banned, StringComparison.Ordinal), banned);
        // The init config must keep V8 out: no isolate, no embedder slot, no platform.
        var engine = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.Pdf.Pdfium", "PdfiumEngine.cs"));
        Check.True(engine.Contains("Version = 2") && !engine.Contains("Isolate =") && !engine.Contains("Platform ="));
    }

    [Test] public void W33_the_protocol_offers_no_operation_that_asks_the_host_to_act_and_answers_carry_no_text()
    {
        var ops = typeof(WorkerOps).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).Where(v => !v.StartsWith("test.")).Order().ToArray();
        // Phase 2C adds pagesize and render, the viewer step adds search, the outline step adds outline. They describe pixels, sizes, match rectangles and bookmark titles with page numbers; the titles are display-only text in a string[] field (no plain string field exists), and no operation asks the host to act (checked below).
        Check.Equal("close,init,open,outline,pagesize,ping,render,search,shutdown", string.Join(",", ops));
        Check.True(typeof(WorkerResponse).GetProperties().All(p => p.PropertyType != typeof(string)));   // nothing a host could open, run or send
        var hostSource = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.Application", "PdfWorkerClient.cs"));
        foreach (var banned in new[] { "Process.Start(\"", "UseShellExecute = true", "Launch" })
            Check.True(!hostSource.Contains(banned, StringComparison.Ordinal), banned);
    }

    // ---- cancellation, by the stage at which it happens (Finding 6) ----

    [Test] public async Task C01_cancel_while_waiting_in_the_queue_never_reaches_the_worker_and_leaves_it_untouched()
    {
        var client = Make(Fast() with { RequestTimeout = TimeSpan.FromSeconds(20), MaxQueuedRequests = 2, QueueTimeout = TimeSpan.FromSeconds(20) });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var running = client.SendAsync(new WorkerRequest(0, WorkerOps.TestSlow, Milliseconds: 1500), default);
        while ((await client.CheckHealthAsync()).State != WorkerState.Busy) await Task.Yield();   // the slow request is in flight
        using var cts = new CancellationTokenSource();
        var queued = client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), cts.Token);
        cts.Cancel();
        try { await queued; throw new Exception("ran"); } catch (OperationCanceledException) { }
        Check.True((await running).Ok);                                 // the running request was not disturbed
        var health = await client.CheckHealthAsync();
        Check.Equal(pid, health.ProcessId);
        Check.Equal(1, health.Generation);
    }

    [Test] public async Task C02_cancel_during_ipc_followed_by_forced_termination_restarts_with_a_new_generation()
    {
        var client = Make(Fast() with { RequestTimeout = TimeSpan.FromSeconds(20) });
        await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default);
        var first = (await client.CheckHealthAsync()).ProcessId;
        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
        Check.Equal(PdfErrorCode.Cancelled, (await Expect(client.SendAsync(new WorkerRequest(0, WorkerOps.TestSlow, Milliseconds: 10_000), cts.Token))).Code);
        Check.True(!Alive(first));                                       // terminated after the grace period
        var health = await client.CheckHealthAsync();
        Check.Equal(WorkerState.Failed, health.State);
        Check.Equal(0, health.FailuresInWindow);                         // a cancellation is not a worker failure
        Check.True((await client.SendAsync(new WorkerRequest(0, WorkerOps.Ping), default)).Ok);
        var again = await client.CheckHealthAsync();
        Check.Equal(2, again.Generation);
        Check.True(again.ProcessId != first);
    }

    [Test] public async Task W34_every_test_hook_operation_is_refused_by_a_worker_started_without_hooks()
    {
        var plain = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(WorkerPath, hooks: false), Fast(), _log, null);
        _clients.Add(plain);
        var hookOps = typeof(WorkerOps).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).Where(v => v.StartsWith("test.")).ToList();
        Check.True(hookOps.Count >= 9);   // grows with the hooks; the loop covers whatever exists
        foreach (var op in hookOps)
            Check.Equal(PdfErrorCode.InvalidRequest, (await Expect(plain.SendAsync(new WorkerRequest(0, op, Bytes: 1, Milliseconds: 1), default))).Code);
        Check.Equal(WorkerState.Ready, (await plain.CheckHealthAsync()).State);   // refused, not crashed, not hung
    }

    private string? _tempPath;
    private string _temp() => _tempPath ??= Path.GetFullPath(Path.Combine(Path.GetTempPath(), "pocketpdf-w-" + Guid.NewGuid().ToString("N")));
}
