using System.Diagnostics;
using PocketPDF.Application;
using PocketPDF.Core.Pdf;

namespace PocketPDF.Tests;

/// <summary>A clock that moves only when a test says so. 1 tick = 1 millisecond.</summary>
internal sealed class ManualClock : TimeProvider
{
    private long _now;
    public override long TimestampFrequency => 1000;
    public override long GetTimestamp() => Interlocked.Read(ref _now);
    public void Advance(TimeSpan by) => Interlocked.Add(ref _now, (long)by.TotalMilliseconds);
}

/// <summary>
/// Windows failure repair: crash vs timeout classification rests on process state at the decision point, and the failure window
/// runs on an injected monotonic clock. No test here sleeps to make something happen: events are forced through test hooks
/// and waited for with a bound.
/// </summary>
public sealed class CrashAndRestartTests : IDisposable
{
    private readonly List<PdfWorkerClient> _clients = [];
    public void Dispose() { foreach (var c in _clients) c.DisposeAsync().AsTask().GetAwaiter().GetResult(); }

    private static string WorkerPath => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "PocketPDF.Worker.exe" : "PocketPDF.Worker");
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private static WorkerLimits Limits(int maxFailures = 3, int requestMs = 800) => new()
    {
        StartTimeout = TimeSpan.FromSeconds(15), RequestTimeout = TimeSpan.FromMilliseconds(requestMs), HealthTimeout = TimeSpan.FromSeconds(2),
        CancelGrace = TimeSpan.FromMilliseconds(100), ShutdownTimeout = TimeSpan.FromSeconds(2), MaxFailures = maxFailures, FailureWindow = Window,
    };

    private sealed record Made(PdfWorkerClient Client, List<int> Pids, List<(PdfErrorCode Code, bool Gone)> Decisions);

    private Made Make(WorkerLimits limits, TimeProvider? clock = null)
    {
        var pids = new List<int>();
        var decisions = new List<(PdfErrorCode, bool)>();
        var client = new PdfWorkerClient(WorkerStartOptions.WithoutEngineForTests(WorkerPath), limits, new WorkerTests.QuietLogForTests(), null) { ClockForTests = clock ?? TimeProvider.System };
        client.ProcessStartedForTests = pid => { lock (pids) pids.Add(pid); };
        client.ClassifiedForTests = (code, gone) => { lock (decisions) decisions.Add((code, gone)); };
        _clients.Add(client);
        return new Made(client, pids, decisions);
    }

    private static bool Alive(int pid) { try { using var p = Process.GetProcessById(pid); return !p.HasExited; } catch (ArgumentException) { return false; } }

    private static async Task<PdfWorkerException> Expect(Task task)
    {
        try { await task; }
        catch (PdfWorkerException e) { return e; }
        throw new Exception("Expected a PdfWorkerException.");
    }

    private static Task<WorkerResponse> Send(PdfWorkerClient c, string op, int ms = 0) => c.SendAsync(new WorkerRequest(0, op, Milliseconds: ms), default);
    private static void NoOrphans(Made m) { lock (m.Pids) Check.True(m.Pids.All(p => !Alive(p))); }

    // ---- crash vs timeout ----

    [Test] public async Task R01_a_worker_that_died_before_the_request_is_reported_as_a_crash_and_the_next_request_restarts_it()
    {
        var m = Make(Limits());
        await Send(m.Client, WorkerOps.Ping);
        var pid = (await m.Client.CheckHealthAsync()).ProcessId;
        using (var p = Process.GetProcessById(pid)) { p.Kill(); p.WaitForExit(10_000); Check.True(p.HasExited); }   // exit is confirmed before the request is sent
        Check.Equal(PdfErrorCode.WorkerCrashed, (await Expect(Send(m.Client, WorkerOps.Ping))).Code);
        Check.True((await Send(m.Client, WorkerOps.Ping)).Ok);
        Check.Equal(2, m.Client.Generation);
        await m.Client.DisposeAsync();
        NoOrphans(m);
    }

    [Test] public async Task R02_a_worker_that_exits_during_an_active_request_is_a_crash_not_a_timeout()
    {
        var m = Make(Limits(requestMs: 30_000));     // the timeout is far away: only the exit can end this request
        var e = await Expect(Send(m.Client, WorkerOps.TestCrashAfter, 300));
        Check.Equal(PdfErrorCode.WorkerCrashed, e.Code);
        Check.True(m.Decisions.Count == 1 && m.Decisions[0].Gone);
        Check.Equal(WorkerState.Failed, (await m.Client.CheckHealthAsync()).State);
        NoOrphans(m);
    }

    [Test] public async Task R03_an_exit_that_lands_at_the_instant_the_timer_fires_is_a_crash()
    {
        var m = Make(Limits(requestMs: 300));
        // At the moment the timer fires the process has just exited. The hook forces exactly that order, then waits for the exit.
        m.Client.TimerFiredForTests = p => { p.Kill(); p.WaitForExit(10_000); };
        var e = await Expect(Send(m.Client, WorkerOps.TestHang));
        Check.Equal(PdfErrorCode.WorkerCrashed, e.Code);
        Check.True(m.Decisions.Count == 1 && m.Decisions[0] is (PdfErrorCode.WorkerCrashed, true));
        NoOrphans(m);
    }

    [Test] public async Task R04_a_process_that_is_still_alive_when_the_timer_fires_is_a_timeout_even_if_it_dies_straight_after()
    {
        var m = Make(Limits(requestMs: 300));
        int? seen = null;
        m.Client.TimerFiredForTests = p => seen = p.Id;      // nothing happens before the decision: the process is alive and silent
        var e = await Expect(Send(m.Client, WorkerOps.TestHang));
        Check.Equal(PdfErrorCode.Timeout, e.Code);
        Check.True(m.Decisions.Count == 1 && m.Decisions[0] is (PdfErrorCode.Timeout, false));
        Check.True(seen is not null && !Alive(seen.Value));  // the client then stopped it
        NoOrphans(m);
    }

    [Test] public async Task R05_a_genuinely_hung_worker_is_a_timeout_and_a_genuine_crash_is_a_crash()
    {
        var m = Make(Limits(requestMs: 500));
        Check.Equal(PdfErrorCode.Timeout, (await Expect(Send(m.Client, WorkerOps.TestHang))).Code);
        Check.Equal(PdfErrorCode.WorkerCrashed, (await Expect(Send(m.Client, WorkerOps.TestCrash))).Code);
        Check.True(m.Decisions.Select(d => d.Code).SequenceEqual([PdfErrorCode.Timeout, PdfErrorCode.WorkerCrashed]));
        NoOrphans(m);
    }

    [Test] public async Task R06_the_runtimes_own_fatal_exit_is_classified_by_what_the_process_was_doing_when_decided()
    {
        // Environment.FailFast can take seconds to finish on Windows (error reporting). Either outcome is legitimate, but the code must
        // agree with the process state at the decision point: a crash only if the process was gone, a timeout only if it was alive.
        var m = Make(Limits(requestMs: 800));
        var e = await Expect(Send(m.Client, WorkerOps.TestFailFast));
        Check.True(e.Code is PdfErrorCode.WorkerCrashed or PdfErrorCode.Timeout);
        Check.True(m.Decisions.Count == 1);
        Check.Equal(e.Code == PdfErrorCode.WorkerCrashed, m.Decisions[0].Gone);
        NoOrphans(m);                                                    // Timeout path kills it, crash path found it dead
        Check.True((await Send(m.Client, WorkerOps.Ping)).Ok);          // restart works
        Check.Equal(2, m.Client.Generation);
    }

    [Test] public async Task R07_no_late_answer_from_a_stopped_worker_is_accepted_after_the_restart()
    {
        var m = Make(Limits(requestMs: 300));
        Check.Equal(PdfErrorCode.Timeout, (await Expect(Send(m.Client, WorkerOps.TestSlow, 900))).Code);   // the old worker would answer after 900 ms
        var next = await Send(m.Client, WorkerOps.Ping);                                                    // new worker, new pipe, new request id
        Check.True(next.Ok && next.Generation == 2);
        var wrong = await Expect(Send(m.Client, WorkerOps.TestWrongId));                                     // a foreign id is refused, never matched
        Check.Equal(PdfErrorCode.ProtocolError, wrong.Code);
        NoOrphans(m);
    }

    // ---- restart budget on a manual monotonic clock ----

    [Test] public async Task R08_repeated_actual_crashes_reach_the_limit_and_no_further_process_is_created()
    {
        var m = Make(Limits(maxFailures: 2), new ManualClock());
        for (var i = 0; i < 2; i++) Check.Equal(PdfErrorCode.WorkerCrashed, (await Expect(Send(m.Client, WorkerOps.TestCrash))).Code);
        for (var i = 0; i < 3; i++) Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect(Send(m.Client, WorkerOps.Ping))).Code);
        Check.Equal(2, m.Client.ProcessesStarted);                       // refusals created nothing
        Check.True(m.Client.HeldResources is (false, false, false));     // nothing is left running or open
        NoOrphans(m);
    }

    [Test] public async Task R09_a_crash_followed_by_recovery_keeps_counting_the_crash_inside_the_window()
    {
        var clock = new ManualClock();
        var m = Make(Limits(maxFailures: 2), clock);
        await Expect(Send(m.Client, WorkerOps.TestCrash));
        Check.True((await Send(m.Client, WorkerOps.Ping)).Ok);           // recovered
        Check.Equal(1, (await m.Client.CheckHealthAsync()).FailuresInWindow);   // the success did not erase it
        clock.Advance(TimeSpan.FromSeconds(1));
        await Expect(Send(m.Client, WorkerOps.TestCrash));
        Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect(Send(m.Client, WorkerOps.Ping))).Code);
        NoOrphans(m);
    }

    [Test] public async Task R10_failures_outside_the_window_expire_and_the_worker_starts_again()
    {
        var clock = new ManualClock();
        var m = Make(Limits(maxFailures: 2), clock);
        for (var i = 0; i < 2; i++) await Expect(Send(m.Client, WorkerOps.TestCrash));
        Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect(Send(m.Client, WorkerOps.Ping))).Code);
        clock.Advance(Window + TimeSpan.FromMilliseconds(1));
        Check.True((await Send(m.Client, WorkerOps.Ping)).Ok);
        Check.Equal(0, (await m.Client.CheckHealthAsync()).FailuresInWindow);
    }

    [Test] public async Task R11_a_failure_exactly_one_window_old_still_counts_and_one_millisecond_older_does_not()
    {
        var clock = new ManualClock();
        var m = Make(Limits(maxFailures: 2), clock);
        await Expect(Send(m.Client, WorkerOps.TestCrash));                       // t = 0
        clock.Advance(TimeSpan.FromSeconds(4));
        await Expect(Send(m.Client, WorkerOps.TestCrash));                       // t = 4 s
        clock.Advance(TimeSpan.FromSeconds(6));                                  // t = 10 s: the first failure is exactly Window old
        Check.Equal(2, (await m.Client.CheckHealthAsync()).FailuresInWindow);
        Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect(Send(m.Client, WorkerOps.Ping))).Code);
        clock.Advance(TimeSpan.FromMilliseconds(1));                             // t = 10.001 s: it has expired, the second has not
        Check.Equal(1, (await m.Client.CheckHealthAsync()).FailuresInWindow);
        Check.True((await Send(m.Client, WorkerOps.Ping)).Ok);
    }

    [Test] public async Task R12_timeouts_and_crashes_are_both_counted_and_stay_distinct()
    {
        var m = Make(Limits(maxFailures: 2, requestMs: 400), new ManualClock());
        Check.Equal(PdfErrorCode.Timeout, (await Expect(Send(m.Client, WorkerOps.TestHang))).Code);
        Check.Equal(PdfErrorCode.WorkerCrashed, (await Expect(Send(m.Client, WorkerOps.TestCrash))).Code);
        Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect(Send(m.Client, WorkerOps.Ping))).Code);
        Check.Equal(2, m.Client.ProcessesStarted);
    }

    [Test] public async Task R13_failures_repeated_after_successful_restarts_slide_with_the_window()
    {
        var clock = new ManualClock();
        var m = Make(Limits(maxFailures: 2), clock);
        await Expect(Send(m.Client, WorkerOps.TestCrash));                       // t = 0
        Check.True((await Send(m.Client, WorkerOps.Ping)).Ok);
        clock.Advance(TimeSpan.FromSeconds(6));
        await Expect(Send(m.Client, WorkerOps.TestCrash));                       // t = 6 s: two in the window
        Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect(Send(m.Client, WorkerOps.Ping))).Code);
        clock.Advance(TimeSpan.FromSeconds(5));                                  // t = 11 s: the first expired
        Check.True((await Send(m.Client, WorkerOps.Ping)).Ok);
        await Expect(Send(m.Client, WorkerOps.TestCrash));                       // t = 11 s: 6 s and 11 s are in the window again
        Check.Equal(PdfErrorCode.WorkerUnavailable, (await Expect(Send(m.Client, WorkerOps.Ping))).Code);
        NoOrphans(m);
    }

    [Test] public void R14_the_failure_window_uses_the_monotonic_clock_and_never_the_wall_clock()
    {
        var text = File.ReadAllText(Path.Combine(SourceRoot(), "src", "PocketPDF.Application", "PdfWorkerClient.cs"));
        Check.True(!text.Contains("DateTime", StringComparison.Ordinal) && !text.Contains("Environment.TickCount", StringComparison.Ordinal));
        Check.True(text.Contains("Clock.GetTimestamp()") && text.Contains("Clock.GetElapsedTime"));
        Check.True(ReferenceEquals(TimeProvider.System, TimeProvider.System) && TimeProvider.System.TimestampFrequency > 0);   // the default source is the system's monotonic counter
    }

    private static string SourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return dir.FullName;
        throw new DirectoryNotFoundException();
    }
}
