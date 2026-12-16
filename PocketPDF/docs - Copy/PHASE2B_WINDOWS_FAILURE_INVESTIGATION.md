# Phase 2B Windows failure investigation

Scope: the six failures of the first Windows validation (2026-12-03). No Phase 2C work, no viewer, no new user-facing PDF feature.

## 0. Evidence available, and what it limits

| Item | State |
|---|---|
| The original Windows log files | **Not supplied with the request.** Only the figures in the request are available. They are recorded in section 1 exactly as given. |
| A Windows machine in this session | **None.** No Windows test was executed in this repair pass. |
| Source and test code of the baseline ZIP (`PocketPDF-phase2b-corrective.zip`) | Read in full for the affected paths. |
| Linux | Executed (section 9 of the repair report). |

Consequence: a root cause below is labelled **ESTABLISHED** (follows from the code and the reported failure alone), **STRONGLY SUPPORTED** (mechanism reproduced here, Windows trigger inferred), or **HYPOTHESIS** (not established; the repair also makes the next Windows run print the missing evidence). Nothing is claimed as a Windows pass.

The request names `tests/PocketPDF.Worker.Tests/WorkerTests.cs`; in this repository the file is `tests/PocketPDF.Tests/WorkerTests.cs`.

## 1. Baseline (preserved, not edited)

| Suite | Windows (as reported) | Linux (baseline ZIP) |
|---|---|---|
| Main | 145/148; W12, W18, W31 failed | 148/148 |
| Native + Windows-only | 24/27; N17, WIN01, WIN02 failed | 19/19 (8 Windows-only NOT RUN) |
| S2 spike | 70 passed, 0 failed, 0 skipped | 68 passed, 0 failed, 2 Windows-only skips |

Reported slow tests on Windows: L05 about 8306 ms (Linux 170), N08 about 5813 ms (359), L12 about 5793 ms (2086).

## 2. W12 and W18 share one defect (one fix, not two workarounds)

Observed: `WorkerCrashed` expected, `Timeout` received.

What the baseline did (`PdfWorkerClient.RoundTripAsync`): waited for either the pipe read or the request timer (800 ms in these tests). If the timer won, it returned `Timeout` **without looking at the process**. A crash was recognised only when the pipe reported end-of-stream before the timer. So the classification depended on which of two events arrived first, not on what had happened to the process.

Why Windows differs: the test hook `test.crash` called `Environment.FailFast`. On Windows that path goes through the runtime's fatal-error handling and Windows error reporting before the process ends; the process and its pipe handle stay alive until then. On Linux it ends at once.

Evidence for this explanation:
- **Reproduced here (ESTABLISHED as a mechanism):** test R03 makes the process exit exactly when the timer fires. Against the baseline logic it fails (`Timeout`); see `test-results/windows-repair/mutation-old-classification.txt`.
- **Windows timing profile (STRONGLY SUPPORTED, not proven):** the slow tests are precisely the ones that crash a worker (L05, N08), and some crash tests passed while W12 failed, which fits a variable delay racing an 800 ms timer and does not fit a constant one.
- **Not confirmed:** the actual FailFast latency on the validation machine. WIN18 and R06 now measure and print it.

Other candidates from the request, and what the code shows:
| Candidate | Finding |
|---|---|
| Exit notification after the timeout | Possible; this is the mechanism above. |
| Pipe closure not observed promptly | Not separately shown. The client now also watches the process itself, so a prompt exit no longer depends on the pipe. |
| Blocked read not cancelled | The read is cancelled through `hard` on every failure path; not the cause. |
| Timeout takes precedence over process state | **Yes, this is the defect.** |
| Exit code not checked after IPC failure | Process state was never checked after a timer win. |
| Different termination timing | Yes (FailFast), see above. |

W18 needed two crashes each classified as `WorkerCrashed`; the same race hit it. Failure counting itself was correct (crashes and timeouts both call `RecordFailure`; a success does not clear the queue).

## 3. W31

Observed: "Expected a PdfWorkerException" (the third request succeeded when it should have been refused).

Cause (STRONGLY SUPPORTED): the test used a **600 ms real-time window** on a **wall-clock** (`DateTime.UtcNow`) failure queue. If the first crash takes longer than 600 ms to finish, that failure is older than the window by the time the second is recorded; only one failure is in the window, the budget (2) is not reached, and the next request starts a worker and succeeds. The test therefore made an assumption about crash speed, and the implementation used a clock that can jump. Both are fixed: monotonic injected clock, and the test no longer depends on real time.

## 4. N17

Cause (ESTABLISHED): the assertion compared `Process.GetProcesses().Length` before and after. That counts every process on the machine; any unrelated process starting makes it false, and the test can never prove safety even when it passes. It tested nothing about the worker.

Replacement: per-worker monitoring with a Windows job object as a **counter** (section 6 of the repair report), with a mandatory positive control.

## 5. WIN01 (active processes 2, expected 1)

Established by the failure itself: the earlier assertions in that test passed (memory limit, flags, active-process limit 1), so the worker was in **the job the host created**, and that job held two active processes when the worker queried it.

Not established: what the second process was. The baseline test could only read a count. Candidate list from the request, with what the code shows:
| Candidate | Finding |
|---|---|
| Test harness in the job | No: the job is created per worker and only `process.Handle` of the worker is assigned. |
| Wrong process assigned | No: `AssignProcessToJobObject(job, process.Handle)` with the process just started. |
| Worker started a child | The worker has no code path that does, outside the test hooks (not called here). |
| Worker duplicated or restarted | Generation was 1 in the same test (assertion order). Not seen. |
| Accounting before cleanup | Nothing had exited. Not applicable. |
| **Console host** | **Leading HYPOTHESIS.** The worker was a console-subsystem executable started with `CreateNoWindow`; Windows then creates a console host (`conhost.exe`) for it. |

Change made on that hypothesis: the worker is now built as a Windows-subsystem executable (`WinExe`), so it has no console and no console host. Because the hypothesis is unconfirmed, the rewritten WIN01 does **not** change the expected count. It lists the members of the job by process id and name (`JobObjectBasicProcessIdList`) and fails with that list if it is not exactly the worker. The next Windows run will therefore either pass or name the second member.

## 6. WIN02 (control assertion failed)

Failed assertion: `!(await Run(control, TestJobLimits)).EngineReady`. In the worker, `EngineReady` on that hook means "this process is in some job".

Established by code: the control client has **no limiter** (`AllowUnlimitedForTests`, limiter `null`), and the client applies a job only through a limiter. So the control worker was in a job **the host did not create**. A child process inherits its parent's job on Windows; terminals, CI runners and IDEs commonly run tools inside one.

So the test's own premise ("a control is in no job at all") was wrong for a test runner started inside a job; the memory-limit behaviour was not what failed. What a control must guarantee is "not under **our** limits".

The rewritten WIN02 keeps the 400 MiB control allocation and every limited-worker assertion, replaces the premise with "the control worker is not under the job limits this test configured" (memory limit and active-process limit), and prints the control worker's complete job report. Added WIN02b: a failure unrelated to our job (a 64 TiB request in an unlimited worker) returns the same error code but carries none of our limit evidence, so it is not attributable to the limit.

Comparison with the S2 spike (512 MB cap, about 448 MB reached): the spike assigned its job in the host and observed an allocation failure in the worker; it did not prove the worker had itself verified the job, did not run a no-job control, and did not check accounting. Stage 1 keeps its stronger structure; the spike's method was not copied.

## 7. Timing (section 8 of the request)

No Windows timing data was available beyond the three figures. Findings from the code:
- **Crash tests (L05, N08):** the baseline crash path is `Environment.FailFast`. A worker in fatal-error handling is waited for until its pipe ends or the timer fires, and `Release` waits up to 5 s for exit after killing. This is the probable bottleneck, and it is a **defect of the test hook** (a deliberate hard exit is now used for `test.crash`), not of the product's safety timeouts, which are unchanged.
- **L12 (12 start/stop cycles, about 480 ms per cycle):** process creation, .NET runtime start and security-software scanning of the worker's files are typical Windows costs. I did not measure them; classified as **probably expected overhead, unmeasured**.
- **N08:** two crash/restarts with the engine loaded (hash and load PDFium twice) on top of the FailFast latency.

WIN18 now prints: first start, hard-kill classification time, FailFast classification time and dispose time. No timeout was reduced.

## 8. What remains unknown until a Windows run

1. The FailFast latency, and whether R06 ends as `WorkerCrashed` or `Timeout` (both are correct if consistent with process state).
2. The identity of the second job member in WIN01, if it still appears.
3. Whether the harness runs inside a job (WIN02 prints the control's report).
