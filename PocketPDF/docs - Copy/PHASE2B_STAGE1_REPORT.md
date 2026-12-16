# Phase 2B, Stage 1: PDFium engine and worker integration

> **Superseded in part by `PHASE2B_STAGE1_STABILIZATION_REPORT.md` (2026-12-02) and again by `PHASE2B_STAGE1_CORRECTIVE_REPORT.md` (2026-12-03): limits are now 64 MiB per file and 4 documents; hash and limiter are mandatory; the lifecycle was rewritten; counts are 148 main, 19 native, 8 Windows-only NOT RUN.** Changed after this report: the default file limit fell from 512 MiB to 128 MiB with a 256 MiB aggregate budget (the original numbers contradicted the 1 GiB process limit); health checks, queueing and shutdown are now bounded; the job object also limits active processes to one; the test counts are now 108 main and 18 native. Original text below is kept for the audit trail.

**Verdict: CONDITIONAL — Linux PASS, Windows NOT VERIFIED.** All Stage 1 behaviour was exercised on Linux against the pinned
Linux PDFium library (SHA-256 c76dc0f7…27f9, trusted repository fixtures only). The Windows-only parts (job-object limit, current-user
pipe on Windows, loading pdfium.dll) compile but have **never been executed**. The App/WPF composition root is not wired (see limits). (Superseded: the first Windows run happened on 2026-12-03; see docs/PHASE2B_WINDOWS_REPAIR_REPORT.md.)
This is not a full PASS, and no Windows result is claimed.

## What was implemented
| Area | Where |
|---|---|
| Contracts, error codes, protocol, limits | `src/PocketPDF.Core/Pdf/*` |
| PDFium adapter (Phase 2A bindings, ported, reduced) | `src/PocketPDF.Pdf.Pdfium/{PdfiumNative,PdfiumEngine}.cs` |
| Worker process (pipe client, one request at a time) | `src/PocketPDF.Worker/{Program,WorkerHost}.cs` |
| Host client: start/stop, health, timeout, cancel, crash, restart budget, generations | `src/PocketPDF.Application/PdfWorkerClient.cs` |
| Job-object limit (memory + kill-on-close) | `src/PocketPDF.Platform.Windows/WindowsWorkerLimiter.cs` |

Note: the "existing protocol" and "existing Job Object configuration" lived only in the Phase 2A spike (`tools/s2-spike`, not in the
solution). They were ported into production code, not referenced. Changes from the spike: message cap 4 MB → 64 KB (no pixels use the
pipe), explicit IntegrityCheck (SHA-256 verified *before* the library is loaded), per-worker document limit, file-size limit.

## Behaviour
- PDFium is only ever loaded in the worker. The host never loads it. No form environment and no JavaScript platform is created.
- Worker is started with `--pipe NAME` only. Paths and passwords travel inside pipe messages, never on the command line.
- Pipe: `PipeOptions.CurrentUserOnly`. Frame: 4-byte length + JSON, length validated before allocation.
- One request at a time (host gate + single-threaded worker loop) = PDFium is serialised.
- Timeout → worker killed (process tree). Cancel → 1 s grace for the worker to answer (kept, late-opened document closed), otherwise killed.
- Crash / EOF / garbage / id mismatch → worker torn down, state Failed, next call restarts it (new generation).
- Restart budget: 3 failures in 5 minutes, then `WorkerUnavailable` until the window passes. No infinite retry.
- Generation IDs: a handle from a dead worker is ignored on close and cannot address a document in the new worker.
- Native memory: file bytes in `NativeMemory`, document closed before bytes freed; idempotent, freed on every error path and on dispose.
- Logs: generation, pid, error code only. No path, password, text. (Test W21.)

## Tests
- Main suite: **96 / 96 passed, 0 skipped** (75 existing, unchanged, + 21 new `WorkerTests` W01–W21). These start the real worker with
  `--test-hooks` and **no** PDFium library; they prove process plumbing only.
- `tests/PocketPDF.Worker.IntegrationTests` (new 17th project): **14 / 14 passed** on Linux with `POCKETPDF_PDFIUM_PATH` set; without it
  the run prints `BLOCKED` and exits 3. It is a separate project because the CI rule `skipped=0` has no skip mechanism and the DLL is not
  in the repository.
- Requested coverage: valid open/close N01–N02; invalid/damaged N03; password N04; startup failure W07–W09; crash W12/N08; timeout/cancel
  W13–W16/N09/N10; repeated cycles N05 (200); sequential/multiple documents N01/N06; native cleanup N01/N03/N05/N14 (NativeBytes returns
  to 0); restart W12/W18/W19/N08/N09; host responsive W13.
- No existing test was weakened or removed. Source-scan tests (no network APIs, no pragma, no packages) still pass.

## Known limitations (honest list)
1. Windows: job object, Windows pipe ACL, pdfium.dll load not executed. Limiter compile-checked on net10.0 in a scratch project only
   (Windows targeting pack needs NuGet, blocked here).
2. A short window exists between process start and job assignment (`Process` cannot start suspended). During it the worker is unlimited.
3. PDFium reports a missing and a wrong password as the same code, so `PasswordRequiredOrIncorrect` is the honest result.
4. Passwords exist as managed strings in the host and the worker during open (JSON serialisation); they are not stored or logged but not zeroed.
5. Cancelling an `Open` *mid-flight* is proven only for the test-hook operations (W14/W15). N10 cancels before the call, so the real
   in-flight Open cancel path is not independently proven.
6. `MaxProcessMemoryBytes` is enforced only on Windows. On Linux the worker has no memory limit.
7. Request timeout of 30 s is a starting value, not tuned. No decompression/page-dimension limits yet: nothing renders in Stage 1.
8. App (WPF) does not construct `PdfWorkerClient` yet; no UI uses it. WPF cannot be built here. The worker is not located/packaged by the app.
9. The crash tests print .NET FailFast stack traces to stderr; harmless.
10. The PDFium binary still has the unresolved CVE-2026-130976 status. Trusted test PDFs only; not for public distribution.

## Security review
- **Not a sandbox.** The worker is crash isolation plus (on Windows) a memory limit. It can read the user's files and use the network in
  principle; the network ban is enforced by code and source scans, not by the OS. No sandbox claim is made anywhere.
- Untrusted input reaches PDFium only in the worker. Malformed/truncated/non-PDF/encrypted files were rejected without killing it.
- Worker accepts no operation that touches arbitrary memory; paths must be absolute; test hooks need `--test-hooks`, which the app never passes
  (hook flag is `internal`).
- Library integrity: SHA-256 checked before load when a hash is supplied; the app composition (later) must always supply the pin.
- Pipe name is random per worker; current-user-only; single instance. A same-user attacker is out of scope (same as the worker itself).
- Source PDFs are opened read-only (`FileShare.Read`); hashes verified unchanged after each native test.
- No network, no telemetry, no packages added.

## Files modified / created
Modified: `PocketPDF.sln` (+1 project), `src/PocketPDF.Core` (new `Pdf/` folder only), `src/PocketPDF.Pdf.Pdfium/*.csproj`,
`src/PocketPDF.Worker/*.csproj`, `src/PocketPDF.Application/*.csproj`, `src/PocketPDF.Platform.Windows/*.csproj`,
`tests/PocketPDF.Tests/PocketPDF.Tests.csproj` (+Worker reference), docs.
Created: Core/Pdf/{PdfErrorCode,WorkerProtocol,WorkerLimits,IPdfDocumentService}.cs, Pdfium/{PdfiumNative,PdfiumEngine}.cs,
Worker/{Program,WorkerHost}.cs, Application/PdfWorkerClient.cs, Platform.Windows/WindowsWorkerLimiter.cs,
tests/PocketPDF.Tests/WorkerTests.cs, tests/PocketPDF.Worker.IntegrationTests/{csproj,Entry.cs,NativeTests.cs}.
Unchanged: the PDFium binary (none in the repo), all earlier tests, all security tests.

## Stopped
Stage 2 has not been started.
