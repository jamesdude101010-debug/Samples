# Phase 2B Stage 1: corrective stabilization pass

Date 2026-12-03. Input: `PocketPDF-phase2b-stabilization.zip` (SHA-256 c3fe5c8bf94b97cb1f331026d42c52839f1fe812360392be3c8c0faa5ee4c9d1). Environment: Linux only; **no Windows machine was available**.
Nothing here is a Windows result. Phase 2C was not started. CVE-2026-130976 is unchanged: **INCONCLUSIVE, release blocker**. The PDFium binary, its hashes and its provenance were not changed.

## Final verdict: CONDITIONAL PASS

The implementation of all seven findings is corrected and verified on Linux. The Windows-specific parts (job object enforcement, pipe ACL, Windows CI run, Windows file-sharing behaviour during the hash check) are written and compile-checked but **have not been executed**, so Stage 1 cannot be called stable.

| Question | Conclusion |
|---|---|
| 1. Corrective implementation | **CONDITIONAL PASS** (all seven addressed; two cannot be proven without Windows) |
| 2. Linux validation | **PASS** (main 148/148, native 19/19, S2 68 passed/0 failed/2 Windows-only skips, 0 warnings) |
| 3. Windows validation | **INCONCLUSIVE**: every Windows test is NOT RUN |
| 4. Phase 2B Stage 1 readiness | **CONDITIONAL PASS**: ready for genuine Windows validation; not stable |
| 5. Phase 2C readiness | **BLOCKED**: Windows validation and CVE open; needs your explicit approval |
| 6. Distribution readiness | **BLOCKED**: CVE-2026-130976 INCONCLUSIVE; binary is development-only |

## Findings

| Finding | Status | Code changes | Regression tests | Evidence |
|---|---|---|---|---|
| 1. Lifecycle cleanup | **FIXED AND VERIFIED** (Linux) | `PdfWorkerClient` rewritten: states NotStarted/Starting/Running/Failed/Stopping/Stopped; process, pipe and job tracked from the moment the process exists as one `Resources` unit released once; disposal cancels a start, stops accepting requests, bounds every wait and force-stops a stuck worker; start fails at once if the worker exits before connecting | L01-L13 (dispose before / during startup / after startup / during a request / after a crash; exit before connecting; startup timeout; caller-cancelled start; repeated and concurrent disposal; request after disposal; queued callers released; 12 start/stop cycles with no process, job or host handle growth) | main-suite-run1-3.txt |
| 2. Mandatory SHA-256 | **FIXED AND VERIFIED** (Linux). The Windows file-sharing hold during hash and load is not executed | `Sha256Pin` (exactly 64 hex, lower-cased). `WorkerStartOptions` requires an absolute library path and a valid hash; the only engine-less start is an internal test factory. `PdfiumEngine.Initialize` rejects a missing or malformed hash before opening the file, hashes the file while it is held open with write/delete sharing denied, and calls the loader only after an exact match; diagnostic lists expected and actual hash only | I01-I10 (missing, empty, short, long, non-hex, wrong-but-valid, tampered file, correct hash incl. upper case, no loader call after any refusal via `LoadAttempts`, worker refuses a hand-made Init without a hash); N12 (real library, right and wrong hash) | main-suite, native-linux.txt |
| 3. Mandatory Windows limiter | **FIXED — NOT EXECUTED** | Client constructor refuses a null limiter (only an internal test flag allows it); a failed limiter stops the worker; the worker verifies its own job limits with `QueryInformationJobObject` **before** hash and load and refuses with `JobLimitNotApplied`. Limiter applies memory limit, one active process, die-on-unhandled-exception, kill-on-close; fail-closed fault paths; open-job counter | L13, L14, L15 (Linux: a limiter that applies nothing is caught by the worker); WIN01, WIN06-WIN08 (NOT RUN) | main-suite; Windows NOT RUN |
| 4. Memory-budget validation | **FIXED AND VERIFIED** | `WorkerLimits.Validate` rewritten (see below) | V01-V08 | main-suite |
| 5. Job Object test accuracy | **FIXED — NOT EXECUTED** | WIN tests rewritten: control run without limit, worker-reported limits, job accounting, `ResourceExhausted` required (not `Internal`), harness timeout reported as NOT VERIFIED | WIN01-WIN08 (NOT RUN; compile-checked) | WindowsOnlyTests.cs |
| 6. Cancellation accuracy | **FIXED AND VERIFIED** (limitation documented) | Tests renamed and split by stage; native in-flight cancellation **NOT SUPPORTED** | W14, W15, W16, W30 (renamed), C01, C02, N10 (renamed), N19 | main-suite, native-linux.txt |
| 7. Windows CI | **FIXED — NOT EXECUTED** | `build/ci-native.ps1`, `third-party/pdfium-pin.json`, workflow step after the main tests | Ci tests (4); script run in script-test mode here | native-ci-script-test.txt |

## Finding 4 details: the memory calculation

Worst case = `MaxAggregateDocumentBytes x ParseOverheadFactor + ManagedReserveBytes + RenderReserveBytes`, which must be at most `MaxProcessMemoryBytes`. Defaults: 256 MiB x 2.0 + 96 MiB + 256,000,000 B (one 64 Mpx BGRA bitmap) = **893,534,208 B (about 852 MiB)** of 1 GiB. This replaces the figure "864 MiB" in the earlier stabilization report, which was wrong (it counted the render reserve as 256 MiB instead of 256,000,000 B).
Per-file default is now **64 MiB with at most 4 documents** (aggregate 256 MiB): `Validate` rejects any configuration in which count x file size exceeds the aggregate, as the finding requires. That lowers the earlier 128 MiB limit and is a user-visible decision for you: larger files need a larger process limit and aggregate, which the validator allows up to its ceilings.
Assumptions, stated not measured: overhead factor 2.0 (allowed 1..16) and managed reserve 96 MiB. Hard ceilings: file 1 GiB, process 16 GiB, 64 documents, queue 1024. Rejected: negative or zero reserves and limits, NaN, infinities, factors outside 1..16, overflow (a double is used for the product, `checked` for the sum), worst case above the limit, count x file above the aggregate. Nothing is clamped. The worker also refuses requests with non-positive limits, and the aggregate admission check stays as defence in depth (N15 drives it with raw requests).

## Worker-side job verification (Finding 3, design decision)

`Process` cannot start a process suspended, so assignment to the job necessarily happens after the worker runtime starts. Starting suspended through hand-written `CreateProcess` P/Invoke was rejected: it cannot be verified here and replaces working code. Instead the worker asks Windows for its own job and limits and refuses to load PDFium or open anything unless they match what the host promised (memory limit exactly equal, active-process limit 1, kill-on-close, die-on-unhandled-exception). **An uncontained window still exists** (runtime startup before assignment), but no document, library or untrusted input reaches it. This is established by Linux tests of the refusal logic and is **not** established on Windows until WIN tests run.

## Cancellation (Finding 6)

| Stage | Behaviour | Test |
|---|---|---|
| Before the request | rejected, no worker started | W16, N10 (pre-cancelled; this is all N10 ever tested) |
| While waiting for the gate | `OperationCanceledException`, worker untouched | C01 |
| During IPC | `Cancelled`; kept if it answers within the 1 s grace, else killed | W14, W15, W30 (artificial slow operation, not PDFium) |
| After the grace period | worker killed, generation increments, next request restarts | W14, C02, N19 |
| Documents after forced kill | gone with the worker; stale handles ignored; new open works | N19 |
| **During a running PDFium open** | **NOT SUPPORTED.** `FPDF_LoadMemDocument64` has no cancel hook. `FPDF_LoadCustomDocument` with a read callback that fails could abort an open, but needs a second reader on the pipe, native function-pointer callbacks and concurrent state in a worker that is deliberately single-threaded; not built | none (cannot be tested honestly) |

## Windows CI (Finding 7)

`ci-native.ps1` reads the single pin file, downloads the pinned wheel, verifies the wheel and DLL SHA-256, builds, runs the integration project (which on Windows includes the Windows-only tests), fails on any failure, on `NOT RUN`, on a skip, or if the run count differs from the declared `[Test]` count, and writes logs and a summary under `artifacts/`, which the existing `if: always()` upload collects. If the wheel cannot be downloaded or verified the stage is BLOCKED and fails; no other binary is used. Verified here: the pinned wheel downloads and both hashes match; a bogus wheel fails closed (exit 2); extraction and DLL verification pass; on Linux the Windows DLL cannot load so the tests fail there, as expected. A guard for `Get-AuthenticodeSignature` was added after the script test found it missing on Linux. The workflow itself has **never run**.

## Test counts

Main suite 148 (was 108): +15 lifecycle, +10 integrity, +8 limits, +2 cancellation, +4 CI contract, +1 hook refusal. Native Linux 19 (was 18). Windows-only 8 (was 4), NOT RUN. S2 spike unchanged: 68/0/2. Main suite also run 3 times in parallel under load without a failure (the earlier unexplained single failure did not recur).

## Existing tests: nothing removed, some changed (disclosed)

Test files other than WorkerTests and the integration project are byte-identical to the input. Changed: W07 and W09 now expect state `Failed` after a failed start (was `NotStarted`; the new lifecycle reports it more accurately); W28 now expects `ObjectDisposedException` from the interrupted request (was a crash/timeout code); W14, W15, W16, W30 and N10 were renamed with unchanged assertions; old N15 (client-level aggregate test, impossible under the stricter validation) became a raw-request worker test with the same boundaries plus the mandatory-limit check; WIN01-04 were replaced by the stronger WIN01-08. See `renamed-or-missing-tests.txt`.

## Defects I introduced earlier and fixed now
Wrong worst-case figure in the earlier report; `WorkerLimits.Validate` accepted negative reserves; optional hash and optional limiter; incomplete cleanup paths; WIN02 accepted `Internal`; N10/W30 names overstated what they tested.

## Not done
No Windows runs; no measurement of the overhead factor; no native in-flight cancellation; the app still does not use the worker; the CVE is unchanged.
