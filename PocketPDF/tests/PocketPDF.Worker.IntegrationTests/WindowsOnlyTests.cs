using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using PocketPDF.Application;
using PocketPDF.Core.Abstractions;
using PocketPDF.Core.Pdf;
using PocketPDF.Platform.Windows;
using PocketPDF.Tests;

namespace PocketPDF.Worker.IntegrationTests;

/// <summary>
/// Windows-only evidence about the job object and the pipe ACL. On other systems the entry point reports these as NOT RUN.
/// They have never been executed on Windows. Each test is built so that a pass has one explanation: a control run without the
/// limit shows that the same request succeeds, the worker itself reports the limits it is under, and a harness problem (timeout,
/// control failure) is reported as "NOT VERIFIED", never as a pass.
/// </summary>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed partial class WindowsOnlyTests : IDisposable
{
    private sealed class NullLog : IAppLog
    {
        public void Info(string message) { }
        public void Warn(string message) { }
        public void Error(string message, Exception? exception = null) { }
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsProcessInJob(nint process, nint job, [MarshalAs(UnmanagedType.Bool)] out bool result);

    private const long MiB = 1L << 20;
    private static readonly string Library = Environment.GetEnvironmentVariable(NativeTests.EnvVar)!;
    private readonly List<PdfWorkerClient> _clients = [];
    public void Dispose() { foreach (var c in _clients) c.DisposeAsync().AsTask().GetAwaiter().GetResult(); foreach (var m in _monitors) m.Dispose(); }

    /// <summary>A small, valid budget: worst case 192 MiB inside a 300 MiB job limit.</summary>
    private static WorkerLimits Tight() => new()
    {
        MaxProcessMemoryBytes = 300 * MiB, MaxFileBytes = 8 * MiB, MaxOpenDocuments = 4, MaxAggregateDocumentBytes = 32 * MiB,
        ManagedReserveBytes = 64 * MiB, RenderReserveBytes = 64 * MiB, RequestTimeout = TimeSpan.FromSeconds(30), StartTimeout = TimeSpan.FromSeconds(30),
    };

    private PdfWorkerClient Make(WorkerLimits limits, IWorkerProcessLimiter? limiter, bool unlimited = false)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "PocketPDF.Worker.exe");
        var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Library)));
        var client = new PdfWorkerClient(new WorkerStartOptions(path, Library, hash) { TestHooks = true, AllowUnlimitedForTests = unlimited }, limits, new NullLog(), limiter);
        _clients.Add(client);
        return client;
    }

    /// <summary>Sends a request. A timeout is the harness failing, so it is reported as such and can never look like a limit result.</summary>
    private static async Task<WorkerResponse> Run(PdfWorkerClient client, WorkerRequest request)
    {
        try { return await client.SendAsync(request, default); }
        catch (PdfWorkerException e) when (e.Code == PdfErrorCode.Timeout) { throw new Exception("NOT VERIFIED: the test harness timed out; this says nothing about the job limit."); }
    }

    private static async Task<PdfWorkerException> RunExpectingError(PdfWorkerClient client, WorkerRequest request)
    {
        try { await Run(client, request); }
        catch (PdfWorkerException e) { return e; }
        throw new Exception("The request succeeded but an error was expected.");
    }

    private static bool Alive(int pid) { try { using var p = Process.GetProcessById(pid); return !p.HasExited; } catch (ArgumentException) { return false; } }

    private static int HostHandles() { for (var i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); } return Process.GetCurrentProcess().HandleCount; }

    private static string Members(JobProbe.Snapshot s) => s.ToString();

    private static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }

    /// <summary>Waits for a condition with a deadline. This is polling for an event, not a delay: it returns the moment the condition holds.</summary>
    private static async Task<bool> Eventually(Func<bool> condition, int timeoutMs = 10_000)
    {
        var deadline = Environment.TickCount64 + timeoutMs;
        while (!condition()) { if (Environment.TickCount64 > deadline) return false; await Task.Delay(10); }
        return true;
    }

    [Test] public async Task WIN01_the_job_contains_exactly_the_worker_and_never_the_host()
    {
        var limits = Tight();
        var client = Make(limits, new WindowsWorkerLimiter());
        var j = await Run(client, new WorkerRequest(0, WorkerOps.TestJobLimits));   // the start itself already required the worker to verify these
        Check.True(j.EngineReady);                                                  // the worker is in a job
        Check.Equal(limits.MaxProcessMemoryBytes, j.JobLimitBytes);
        Check.Equal((uint)JobObjectLayout.RequiredFlags, j.JobFlags & JobObjectLayout.RequiredFlags);
        Check.Equal(1, j.JobActiveProcessLimit);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var snap = JobProbe.Query((SafeHandle)client.LimitForTests!);               // the host's own view of the job it created
        Require(snap.ProcessIds.SequenceEqual([pid]), $"The job must contain exactly the worker (pid {pid}); host pid is {Environment.ProcessId}. Job: {Members(snap)}. Worker's own report: active={j.JobActiveProcesses}.");
        Require(!snap.ProcessIds.Contains(Environment.ProcessId), "The host process is a member of the worker's job.");
        Require(snap.ActiveProcesses == 1 && snap.TotalProcesses == 1, $"Accounting disagrees: {Members(snap)}");
        Require(j.JobActiveProcesses == 1, $"The worker's own query reports {j.JobActiveProcesses} active processes; host view: {Members(snap)}");
        using var worker = Process.GetProcessById(pid);
        Check.True(IsProcessInJob(worker.Handle, 0, out var inJob) && inJob);
    }

    [Test] public async Task WIN02_the_job_memory_limit_is_what_refuses_the_allocation_not_the_machine_or_the_harness()
    {
        var limits = Tight();
        // Control: the same 400 MiB request with no limiter of ours must succeed, or the test proves nothing.
        var control = Make(limits, null, unlimited: true);
        var controlResult = await Run(control, new WorkerRequest(0, WorkerOps.TestAlloc, Bytes: 400 * MiB));
        if (!controlResult.Ok) throw new Exception("NOT VERIFIED: the control worker could not allocate 400 MiB without a limit.");
        var c = await Run(control, new WorkerRequest(0, WorkerOps.TestJobLimits));
        // What the control must NOT be is under OUR job. It may legitimately be in a job it inherited from whatever launched the tests
        // (a terminal, CI runner or IDE); that is reported, not hidden, and cannot be mistaken for our limit because the values differ.
        Console.WriteLine($"    control worker job report: inJob={c.EngineReady} memoryLimit={c.JobLimitBytes} flags=0x{c.JobFlags:x} activeLimit={c.JobActiveProcessLimit} active={c.JobActiveProcesses}");
        Require(!(c.EngineReady && c.JobLimitBytes == limits.MaxProcessMemoryBytes && c.JobActiveProcessLimit == 1), "The control worker is under the job limits this test configured, so it is not a control.");

        var client = Make(limits, new WindowsWorkerLimiter());
        Check.True((await Run(client, new WorkerRequest(0, WorkerOps.TestAlloc, Bytes: 50 * MiB))).Ok);          // below the limit: works
        var before = await Run(client, new WorkerRequest(0, WorkerOps.TestJobLimits));
        Check.Equal(limits.MaxProcessMemoryBytes, before.JobLimitBytes);
        Check.True(before.JobPeakBytes >= 50 * MiB && before.JobPeakBytes <= limits.MaxProcessMemoryBytes);
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var refused = await RunExpectingError(client, new WorkerRequest(0, WorkerOps.TestAlloc, Bytes: 400 * MiB));   // over the limit
        Check.Equal(PdfErrorCode.ResourceExhausted, refused.Code);                  // an allocation refusal, not a crash, not Internal, not a timeout
        var after = await Run(client, new WorkerRequest(0, WorkerOps.TestJobLimits));
        Check.True(after.JobPeakBytes <= limits.MaxProcessMemoryBytes);             // accounting: the process never exceeded the limit
        Check.Equal(pid, (await client.CheckHealthAsync()).ProcessId);              // refused, and the worker is still the same, working process
    }

    [Test] public async Task WIN02b_an_allocation_failure_in_a_worker_without_our_job_is_not_attributed_to_the_job_limit()
    {
        var limits = Tight();
        var control = Make(limits, null, unlimited: true);
        var impossible = await RunExpectingError(control, new WorkerRequest(0, WorkerOps.TestAlloc, Bytes: 1L << 46));   // 64 TiB: refused by the machine, whatever any job says
        Check.Equal(PdfErrorCode.ResourceExhausted, impossible.Code);               // same code as a limit refusal...
        var report = await Run(control, new WorkerRequest(0, WorkerOps.TestJobLimits));
        Check.True(!(report.EngineReady && report.JobLimitBytes == limits.MaxProcessMemoryBytes));   // ...but the evidence of our limit is absent, so it is not attributable to it
    }

    [Test] public async Task WIN03_a_worker_that_dies_from_the_refused_allocation_is_replaced_under_the_same_limits_and_a_small_one_does_not_die()
    {
        var limits = Tight();
        var control = Make(limits, null, unlimited: true);
        if (!(await Run(control, new WorkerRequest(0, WorkerOps.TestAllocFatal, Bytes: 400 * MiB))).Ok) throw new Exception("NOT VERIFIED: control failed.");
        var client = Make(limits, new WindowsWorkerLimiter());
        Check.True((await Run(client, new WorkerRequest(0, WorkerOps.TestAllocFatal, Bytes: 50 * MiB))).Ok);       // below the limit: no crash
        var first = (await client.CheckHealthAsync()).ProcessId;
        Check.Equal(PdfErrorCode.WorkerCrashed, (await RunExpectingError(client, new WorkerRequest(0, WorkerOps.TestAllocFatal, Bytes: 400 * MiB))).Code);
        Check.True(!Alive(first));
        var j = await Run(client, new WorkerRequest(0, WorkerOps.TestJobLimits));   // restarted worker
        Check.Equal(limits.MaxProcessMemoryBytes, j.JobLimitBytes);
        Check.Equal(2, client.Generation);
    }

    [Test] public async Task WIN04_a_job_limited_worker_cannot_start_a_child_process_while_an_unlimited_control_can()
    {
        var limits = Tight();
        var control = Make(limits, null, unlimited: true);
        if (!(await Run(control, new WorkerRequest(0, WorkerOps.TestSpawn))).Ok) throw new Exception("NOT VERIFIED: the control worker could not start cmd.exe.");
        var client = Make(limits, new WindowsWorkerLimiter());
        Check.Equal(PdfErrorCode.Internal, (await RunExpectingError(client, new WorkerRequest(0, WorkerOps.TestSpawn))).Code);   // Process.Start failed in the worker
        Check.Equal(1, (await Run(client, new WorkerRequest(0, WorkerOps.TestJobLimits))).JobActiveProcessLimit);
    }

    [Test] public async Task WIN05_the_pipe_grants_access_to_the_current_user_only()
    {
        var client = Make(Tight(), new WindowsWorkerLimiter());
        await Run(client, new WorkerRequest(0, WorkerOps.Ping));
        var me = WindowsIdentity.GetCurrent().User!;
        var rules = client.PipeForTests!.GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<PipeAccessRule>().ToList();
        Check.True(rules.Count > 0);
        Check.True(rules.Where(r => r.AccessControlType == AccessControlType.Allow).All(r => r.IdentityReference.Equals(me)));
    }

    [Test] public async Task WIN06_stopping_the_worker_closes_its_job_and_repeated_cycles_leak_no_job_or_handles()
    {
        var baselineJobs = WindowsWorkerLimiter.OpenJobHandles;
        var warm = Make(Tight(), new WindowsWorkerLimiter());
        await Run(warm, new WorkerRequest(0, WorkerOps.Ping));
        await warm.DisposeAsync();
        Check.Equal(baselineJobs, WindowsWorkerLimiter.OpenJobHandles);
        var handles = HostHandles();
        var pids = new List<int>();
        for (var i = 0; i < 10; i++)
        {
            var c = Make(Tight(), new WindowsWorkerLimiter());
            await Run(c, new WorkerRequest(0, WorkerOps.Ping));
            Check.Equal(baselineJobs + 1, WindowsWorkerLimiter.OpenJobHandles);      // exactly one job while the worker runs
            pids.Add((await c.CheckHealthAsync()).ProcessId);
            await c.DisposeAsync();
            Check.Equal(baselineJobs, WindowsWorkerLimiter.OpenJobHandles);          // released on stop
        }
        Check.True(pids.All(p => !Alive(p)));
        Check.True(HostHandles() - handles <= 8);
    }

    [Test] public async Task WIN07_a_job_object_that_cannot_be_created_configured_or_assigned_stops_the_worker_and_leaks_nothing()
    {
        var baselineJobs = WindowsWorkerLimiter.OpenJobHandles;
        foreach (var fault in new[] { WindowsWorkerLimiter.Fault.Create, WindowsWorkerLimiter.Fault.Configure, WindowsWorkerLimiter.Fault.Assign })
        {
            var client = Make(Tight(), new WindowsWorkerLimiter { FaultForTests = fault });
            var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
            client.ProcessStartedForTests = pid => started.TrySetResult(pid);
            Check.Equal(PdfErrorCode.WorkerUnavailable, (await RunExpectingError(client, new WorkerRequest(0, WorkerOps.Ping))).Code);
            Check.True(!Alive(await started.Task.WaitAsync(TimeSpan.FromSeconds(10))));      // the worker was terminated
            Check.Equal(baselineJobs, WindowsWorkerLimiter.OpenJobHandles);
            Check.True(client.PipeNameForTests is null);
        }
    }

    [Test] public void WIN08_a_production_client_cannot_be_built_without_a_limiter_on_windows()
    {
        var hash = Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Library)));
        var options = new WorkerStartOptions(Path.Combine(AppContext.BaseDirectory, "PocketPDF.Worker.exe"), Library, hash);
        try { _ = new PdfWorkerClient(options, Tight(), new NullLog(), null); throw new Exception("accepted"); }
        catch (ArgumentException) { }
    }

    // ===================== Windows repair: membership, accounting, monitoring, kill-on-close =====================

    private PdfWorkerClient MakeMonitored(out JobProbe.MonitorJob monitor, WorkerLimits? limits = null)
    {
        var job = JobProbe.CreateMonitor();
        monitor = job;
        _monitors.Add(job);
        var client = Make(limits ?? Tight(), null, unlimited: true);
        client.ProcessStartedForTests = _ => { };
        return AttachMonitor(client, job);
    }

    private readonly List<JobProbe.MonitorJob> _monitors = [];

    private static PdfWorkerClient AttachMonitor(PdfWorkerClient client, JobProbe.MonitorJob job)
    {
        // Assigned synchronously, right after the process exists and before the client sends it any request.
        client.ProcessStartedForTests = pid => { using var p = Process.GetProcessById(pid); JobProbe.Assign(job, p); };
        return client;
    }

    private static string Fixture(params string[] parts)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "PocketPDF.sln"))) return Path.GetFullPath(Path.Combine([dir.FullName, .. parts]));
        throw new DirectoryNotFoundException("repository root not found");
    }

    private static readonly string[][] Hostile =
    [
        ["tests", "fixtures", "pdf", "actions.pdf"],
        ["tools", "s2-spike", "fixtures", "javascript.pdf"],
        ["tools", "s2-spike", "fixtures", "javascript-triggers.pdf"],
    ];

    [Test] public async Task WIN09_an_unexpected_child_process_is_detected_even_when_it_has_already_exited()
    {
        var client = MakeMonitored(out var monitor);
        Check.True((await Run(client, new WorkerRequest(0, WorkerOps.TestSpawn))).Ok);   // the unlimited control worker starts and waits for cmd.exe
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var snap = JobProbe.Query(monitor);
        Require(snap.TotalProcesses >= 2, $"A child was started in the monitored job but not counted. {Members(snap)}");
        Console.WriteLine($"    monitor after spawn: {Members(snap)} (worker pid {pid})");
    }

    [Test] public async Task WIN10_the_active_count_follows_start_exit_and_stop()
    {
        var baseline = WindowsWorkerLimiter.OpenJobHandles;
        var client = Make(Tight(), new WindowsWorkerLimiter());
        Check.Equal(null, client.LimitForTests);                                          // nothing before the start
        await Run(client, new WorkerRequest(0, WorkerOps.Ping));
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var job = (SafeHandle)client.LimitForTests!;
        var running = JobProbe.Query(job);
        Require(running.ActiveProcesses == 1 && running.ProcessIds.SequenceEqual([pid]), $"after start: {Members(running)}");
        using (var p = Process.GetProcessById(pid)) { p.Kill(); p.WaitForExit(10_000); Require(p.HasExited, "worker did not exit"); }
        Require(await Eventually(() => JobProbe.Query(job).ActiveProcesses == 0), $"after exit the job still lists members: {Members(JobProbe.Query(job))}");   // exit removes the entry
        Require(JobProbe.Query(job).TotalProcesses == 1, "the total must still say one process was ever in the job");
        await client.DisposeAsync();
        Check.Equal(baseline, WindowsWorkerLimiter.OpenJobHandles);                       // the job handle was released
        Check.Equal(null, client.LimitForTests);
    }

    [Test] public async Task WIN11_repeated_restarts_leave_no_stale_member_and_each_worker_gets_its_own_job()
    {
        var baseline = WindowsWorkerLimiter.OpenJobHandles;
        var limits = Tight() with { MaxFailures = 20 };
        var client = Make(limits, new WindowsWorkerLimiter());
        var seen = new List<int>();
        for (var i = 0; i < 4; i++)
        {
            await Run(client, new WorkerRequest(0, WorkerOps.Ping));
            var pid = (await client.CheckHealthAsync()).ProcessId;
            seen.Add(pid);
            var snap = JobProbe.Query((SafeHandle)client.LimitForTests!);
            Require(snap.ProcessIds.SequenceEqual([pid]) && snap.TotalProcesses == 1, $"restart {i}: {Members(snap)}, expected only {pid}");
            Check.Equal(baseline + 1, WindowsWorkerLimiter.OpenJobHandles);                // exactly one job alive
            Check.Equal(PdfErrorCode.WorkerCrashed, (await RunExpectingError(client, new WorkerRequest(0, WorkerOps.TestCrash))).Code);
            Check.Equal(baseline, WindowsWorkerLimiter.OpenJobHandles);                    // the crashed worker's job is gone
        }
        Check.Equal(4, seen.Distinct().Count());
        Check.True(seen.All(p => !Alive(p)));
    }

    private sealed class NoopLimiter : IWorkerProcessLimiter
    {
        public IDisposable Apply(Process process, WorkerLimits limits) => new Nothing();
        private sealed class Nothing : IDisposable { public void Dispose() { } }
    }

    [Test] public async Task WIN12_a_production_worker_that_is_not_really_in_the_job_refuses_to_start_its_engine_and_opens_nothing()
    {
        var client = Make(Tight(), new NoopLimiter());                                    // claims to have applied limits, applied none
        var started = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        client.ProcessStartedForTests = pid => started.TrySetResult(pid);
        var e = await Expect(client.OpenAsync(Fixture("tests", "fixtures", "pdf", "one-page.pdf"), null));
        Check.Equal(PdfErrorCode.JobLimitNotApplied, e.Code);                             // the worker itself checked its job and said no
        Check.True(!Alive(await started.Task.WaitAsync(TimeSpan.FromSeconds(10))));
    }

    private static async Task<PdfWorkerException> Expect(Task task)
    {
        try { await task; }
        catch (PdfWorkerException e) { return e; }
        throw new Exception("Expected a PdfWorkerException.");
    }

    private static async Task<(Process Harness, Process Worker)> StartHarness(string mode)
    {
        var exe = Path.Combine(AppContext.BaseDirectory, "PocketPDF.Worker.IntegrationTests.exe");
        if (!File.Exists(exe)) throw new Exception("NOT VERIFIED: the harness executable was not found next to the tests.");
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
        info.ArgumentList.Add(KillOnCloseHarness.Argument); info.ArgumentList.Add(mode);
        var harness = Process.Start(info) ?? throw new Exception("NOT VERIFIED: the harness did not start.");
        try
        {
            var line = await harness.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30));
            if (line is null || !line.StartsWith("WORKER ")) throw new Exception($"NOT VERIFIED: the harness reported '{line}'.");
            var worker = Process.GetProcessById(int.Parse(line["WORKER ".Length..]));     // handle opened before the harness is killed: no pid reuse
            return (harness, worker);
        }
        catch { try { harness.Kill(true); } catch (InvalidOperationException) { } throw; }
    }

    [Test] public async Task WIN13_when_the_host_is_killed_the_job_ends_the_worker()
    {
        var (harness, worker) = await StartHarness("job");
        using (harness) using (worker)
        {
            try
            {
                Require(!worker.HasExited, "NOT VERIFIED: the worker was not running before the host was killed.");
                harness.Kill(); harness.WaitForExit(10_000);                               // forced termination: no cleanup code in the host runs
                Require(harness.HasExited, "the harness did not die");
                Require(worker.WaitForExit(15_000), "The host was killed but its worker is still running: kill-on-close did not end it.");
            }
            finally { try { if (!worker.HasExited) worker.Kill(); } catch (InvalidOperationException) { } }
        }
    }

    [Test] public async Task WIN14_control_without_a_job_the_worker_outlives_a_killed_host()
    {
        // Attribution: a worker that merely waits (it never connects, so it does not exit on a broken pipe). Without the job it survives.
        var (harness, worker) = await StartHarness("nojob");
        using (harness) using (worker)
        {
            try
            {
                Require(!worker.HasExited, "NOT VERIFIED: the control worker was not running.");
                harness.Kill(); harness.WaitForExit(10_000);
                Require(!worker.WaitForExit(3_000), "The control worker ended by itself, so WIN13 cannot be attributed to the job.");   // a bounded observation of absence
            }
            finally { try { if (!worker.HasExited) { worker.Kill(); worker.WaitForExit(10_000); } } catch (InvalidOperationException) { } }
        }
    }

    [Test] public async Task WIN15_hostile_documents_start_no_process_at_all_in_a_monitored_worker()
    {
        var client = MakeMonitored(out var monitor);
        foreach (var parts in Hostile)
        {
            var doc = await client.OpenAsync(Fixture(parts), null);
            Check.True(doc.PageCount >= 1);
            await client.CloseAsync(doc.Handle);
        }
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var snap = JobProbe.Query(monitor);
        // TotalProcesses counts every process ever in the job, so a child that lived for a millisecond would still be counted.
        Require(snap.TotalProcesses == 1 && snap.ProcessIds.SequenceEqual([pid]), $"The worker or something it started changed the process set: {Members(snap)}, worker pid {pid}");
    }

    [Test] public async Task WIN16_positive_control_the_same_monitor_does_report_a_child_when_one_is_created()
    {
        var client = MakeMonitored(out var monitor);
        Check.True((await Run(client, new WorkerRequest(0, WorkerOps.TestSpawn))).Ok);
        Require(JobProbe.Query(monitor).TotalProcesses >= 2, "The monitor did not report a deliberately created child, so WIN15 would prove nothing.");
    }

    [Test] public async Task WIN17_hostile_documents_start_no_process_in_the_production_job_either()
    {
        var client = Make(Tight(), new WindowsWorkerLimiter());
        foreach (var parts in Hostile)
        {
            var doc = await client.OpenAsync(Fixture(parts), null);
            await client.CloseAsync(doc.Handle);
        }
        var pid = (await client.CheckHealthAsync()).ProcessId;
        var snap = JobProbe.Query((SafeHandle)client.LimitForTests!);
        Require(snap.TotalProcesses == 1 && snap.ProcessIds.SequenceEqual([pid]), $"production job: {Members(snap)}, worker pid {pid}");
    }

    [Test] public async Task WIN18_timing_diagnostic_start_crash_failfast_and_stop_are_measured_not_assumed()
    {
        var limits = Tight() with { MaxFailures = 20, RequestTimeout = TimeSpan.FromSeconds(60) };
        var client = Make(limits, new WindowsWorkerLimiter());
        var sw = Stopwatch.StartNew();
        await Run(client, new WorkerRequest(0, WorkerOps.Ping));
        var start = sw.ElapsedMilliseconds;
        sw.Restart();
        await RunExpectingError(client, new WorkerRequest(0, WorkerOps.TestCrash));
        var crash = sw.ElapsedMilliseconds;
        await Run(client, new WorkerRequest(0, WorkerOps.Ping));
        sw.Restart();
        var failfast = await RunExpectingError(client, new WorkerRequest(0, WorkerOps.TestFailFast));
        var ff = sw.ElapsedMilliseconds;
        await Run(client, new WorkerRequest(0, WorkerOps.Ping));
        sw.Restart();
        await client.DisposeAsync();
        var stop = sw.ElapsedMilliseconds;
        Console.WriteLine($"    TIMING first start+ping={start} ms; hard kill -> WorkerCrashed={crash} ms; FailFast -> {failfast.Code}={ff} ms; dispose={stop} ms");
        Require(failfast.Code == PdfErrorCode.WorkerCrashed, $"FailFast produced {failfast.Code} with a 60 s timeout");
        Require(crash < 30_000 && ff < 60_000 && stop < 30_000, "a lifecycle step took unreasonably long");
    }
}
