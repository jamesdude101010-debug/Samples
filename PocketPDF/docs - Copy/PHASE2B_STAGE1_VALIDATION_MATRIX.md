# Phase 2B Stage 1: validation matrix (2026-12-03)

Legend: **EXECUTED** run here (Linux) with a log in `test-results/corrective/`; **NOT RUN** needs Windows; **NOT SUPPORTED**; **REVIEWED** read, not run.
Totals: main suite 148 passed / 0 failed / 0 skipped; native integration 19 / 0 / 0 (8 Windows-only tests NOT RUN and excluded from the totals);
S2 Linux spike 68 passed / 0 failed / 2 Windows-only skips; build 0 warnings, 0 errors (App and Platform.Windows cannot be built on Linux; the limiter source and the Windows-only tests are compiled in the test project).

## Linux and platform-neutral

| Area | Tests | Result |
|---|---|---|
| Lifecycle: dispose before / during startup, after startup, during a request, after a crash | L01-L05 | EXECUTED, PASS |
| Pipe/process failure after creation, startup timeout, caller-cancelled start | L06-L08 | EXECUTED, PASS |
| Repeated and concurrent disposal; request after disposal; queued callers released | L09-L11 | EXECUTED, PASS |
| No leaked process, limiter handle or host handle over 12 cycles (Linux file descriptors) | L12 | EXECUTED, PASS |
| Limiter failure stops the worker; limiter mandatory; worker refuses without verified job | L13-L15 | EXECUTED, PASS |
| SHA-256 mandatory: missing/empty/short/long/non-hex/wrong/tampered; correct accepted; loader not called after refusal | I01-I10, N12 | EXECUTED, PASS |
| Memory-budget validation | V01-V08 | EXECUTED, PASS |
| Cancellation by stage | W14-W16, W30, C01, C02, N10, N19 | EXECUTED, PASS |
| Native in-flight PDFium open cancellation | none | **NOT SUPPORTED** |
| Aggregate admission, boundaries, no leak | N15, N06, N11 | EXECUTED, PASS |
| Valid, damaged, password, many documents, restart, host stays responsive | N01-N09 and W-tests | EXECUTED, PASS |
| Host never loads PDFium; worker does | N16 | EXECUTED, PASS (Linux) |
| PDF actions and JavaScript inert; action API absent | W32, W33, N17 | EXECUTED, PASS |
| Pixel limits | W25 | EXECUTED, PASS |
| CI wiring and pin consistency | four CI contract tests | EXECUTED, PASS |
| `ci-native.ps1`: wheel and DLL hash verification, fail-closed | script test | EXECUTED (non-Windows script test; not a Windows validation) |
| S2 spike | S2Spike run | EXECUTED, 68/0/2 |

## Windows-specific

| Test | What it establishes | Result |
|---|---|---|
| WIN01 worker's own job report equals the configured limits; accounting shows one process; host agrees | job membership and limits | **NOT RUN** |
| WIN02 control without limit succeeds; with limit 50 MiB succeeds, 400 MiB returns `ResourceExhausted`; peak never exceeds limit; same worker survives | the job limit caused the refusal | **NOT RUN** |
| WIN03 fatal allocation over the limit kills only the limited worker; replacement has the same limits | termination after exceeding | **NOT RUN** |
| WIN04 child process blocked under the job, allowed in the control | active-process limit | **NOT RUN** |
| WIN05 pipe ACL contains only the current user | pipe access control | **NOT RUN** |
| WIN06 job closed on stop; 10 cycles leak no job or host handle | release | **NOT RUN** |
| WIN07 create / configure / assign failure terminates the worker and leaks nothing | fail-closed | **NOT RUN** |
| WIN08 production client without limiter is refused | mandatory limiter | **NOT RUN** (the same rule is EXECUTED as L14) |
| pdfium.dll loads in the worker; hash check with the file held open | Windows load | **NOT RUN** |
| Kill-on-close when the host is killed | | **NOT RUN, no test exists** |
| Windows CI workflow | | **NOT RUN** |
| S2 Windows spike and JavaScript matrix | | **NOT RUN** |
| Phase 1 Windows verification | | USER-REPORTED pass; manual checklist open |

A pass in a Windows test is not accepted when the control fails or the harness times out: those paths throw "NOT VERIFIED".
To run: `tools\s2-spike\run-s2-windows.ps1`, then `tools\stage1-windows\run-stage1-windows.ps1` (or the new workflow step), and return the logs.


## Superseded in part
The first Windows run (2026-12-03) failed W12, W18, W31, N17, WIN01 and WIN02. Current status: `docs/PHASE2B_WINDOWS_VALIDATION_MATRIX.md`. Statements above that say the Windows-only tests "have never been executed" or that kill-on-close is untested are superseded by that file.
