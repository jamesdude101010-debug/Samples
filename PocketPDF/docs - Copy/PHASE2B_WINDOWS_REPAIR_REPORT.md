# Phase 2B Windows repair report

## Verdict: CONDITIONAL PASS

Implementation corrected and verified on Linux; **no Windows test was executed in this pass**, so every Windows result is NOT RUN. Stage 1 is **not** declared stable. CVE-2026-130976: **INCONCLUSIVE, release blocker** (unchanged).

## Separate conclusions
| # | Question | Conclusion |
|---|---|---|
| 1 | Six-failure repair | CONDITIONAL PASS: all six repaired in code and tests; none executed on Windows |
| 2 | Windows main suite | NOT RUN (baseline 145/148 stands) |
| 3 | Windows native suite | NOT RUN (baseline 24/27 stands); Windows-only tests now 19 |
| 4 | Windows S2 | Baseline 70/0/0 as reported by you; not re-run; the spike code is unchanged |
| 5 | Linux regression | PASS: main 162/162 (148 + 14 new), native 19/19, S2 68/0/2 skips, builds 0 warnings 0 errors |
| 6 | Stage 1 readiness | CONDITIONAL: ready for the next Windows run, not stable |
| 7 | Phase 2C readiness | BLOCKED: not started, not approved |
| 8 | Distribution readiness | BLOCKED: CVE open, binary unsigned, no Windows validation |

## Repair table
Status vocabulary as required. Windows result is NOT RUN for all rows.

| Failure | Root cause | Fix | Regression test | Windows result |
|---|---|---|---|---|
| W12 | Timeout won the race against a slow-ending crash; process state never examined. Mechanism reproduced on Linux (STRONGLY SUPPORTED on Windows). | Client watches the process, re-checks it when the timer fires; crash only if the process is gone, timeout only if alive. `test.crash` is a deterministic hard exit; the FailFast path has its own test. | R01 to R07 (R03 fails on the old logic) | **FIXED — NOT EXECUTED** |
| W18 | Same defect as W12 | Same fix (no separate workaround) | R08, R09, R12, W18 unchanged | **FIXED — NOT EXECUTED** |
| W31 | 600 ms real-time window on a wall-clock queue; Windows crashes outlast it | Monotonic injected clock (`TimeProvider`); test rewritten on a manual clock | W31, R10, R11, R13, R14 | **FIXED — NOT EXECUTED** |
| N17 | Machine-wide process count: invalid evidence | Global count removed; per-worker job accounting with positive control | WIN15, WIN16, WIN17 (N17 kept, reduced to what it can prove) | **FIXED — NOT EXECUTED** |
| WIN01 | Second job member of unknown identity. Leading hypothesis: console host. NOT ESTABLISHED. | Worker built as `WinExe` (no console); test lists member ids and names and keeps the exact expectation | WIN01, WIN10, WIN11 | **FIXED — NOT EXECUTED** (a failure of WIN01 on Windows would be a finding, not a surprise: the cause is a hypothesis) |
| WIN02 | Control worker inherited a job from the test launcher; premise "no job at all" was wrong | Control must only be outside **our** job limits; prints the control's job report | WIN02, WIN02b, WIN03 | **FIXED — NOT EXECUTED** |

## What changed (code)
- `PdfWorkerClient`: failure window on `TimeProvider.GetTimestamp` (no `DateTime`); process-exit task joins the wait; classification at the decision point; internal hooks (`ClockForTests`, `ClassifiedForTests`, `TimerFiredForTests`, `LimitForTests`, `ProcessesStarted`). Public API unchanged. A failure exactly one window old still counts; one tick older has expired.
- Worker: `test.crash` hard exit; new `test.crashafter`, `test.failfast`; build as `WinExe`.
- `Platform.Windows/JobProbe.cs`: host-side job accounting and a limit-free monitor job. It compiles in the real `net10.0-windows` project.
- Production behaviour kept: SHA-256 mandatory, Job Object mandatory (worker verifies it before loading anything), PDFium only in the worker, no V8, no network code, pinned DLL untouched.

## Job accounting: meaning of each value
See the comment on `JobProbe`. TotalProcesses = every process ever in the job (grows only; catches millisecond-lived children). ActiveProcesses = members now. ProcessIds = active member identities. A process refused by ActiveProcessLimit is not counted, so the production job cannot count what it blocked; the limit-free monitor job is used for that reason.

## Tests (mapping, no silent change of denominators)
Main suite: 148 → **162**. New: R01–R14 (+14). Rewritten, same id: W31 (manual clock). Unchanged body, changed hook behaviour: W11, W12, W18, W19, W20, W21, L05, N08 (they now crash by hard exit; `test.failfast` is covered by R06/WIN03/WIN18).
Native suite (runs on every OS): 19 → **19**. N17 weakened? **No assertion of safety was removed that had value**: the global count could not prove anything; the remaining assertions are unchanged, plus `OpenDocuments == 0`. The safety claim moved to WIN15–17, which are stronger and have a positive control. On Linux that claim is reported **NOT VERIFIED** in the test output.
Windows-only: 8 → **19**. WIN01 renamed (`..._the_job_contains_exactly_the_worker_and_never_the_host`, old name in `test-results/windows-repair/renamed-or-missing-tests.txt`); WIN02 rewritten; new WIN02b, WIN09–WIN18. WIN03–WIN08 unchanged.
So the Windows native+Windows-only total is 19 + 19 = **38**, not 27; target 27 was a count of the old tests. The previously passing 24 identical tests are WIN03–08 plus N01–N16, N18, N19 (24).

| New Windows-only test | Covers |
|---|---|
| WIN09 | unexpected child detected even after exit |
| WIN10 | active count through start, exit, stop; handle released |
| WIN11 | restarts: no stale member, one job per worker |
| WIN12 | worker not truly in the job refuses to open anything (`JobLimitNotApplied`) |
| WIN13 / WIN14 | kill-on-close: killed host → worker ends; control without job → worker survives |
| WIN15–17 | hostile PDFs start no process; positive control; production job |
| WIN18 | timing diagnostic |

## Kill-on-close (WIN13/WIN14)
A separate harness process (`KillOnCloseHarness`, the same executable with an argument) starts a worker that only waits and never connects, so a broken pipe cannot end it; the test kills the harness and observes the worker. Without a job (control) the worker survives, so the job is the cause. **NOT EXECUTED**; if WIN13 passes and WIN14 passes, the previous "kill-on-close not covered" limitation closes; until then it stays open.

## N17 and what is and is not verified (Windows)
| Required item | Method | Status |
|---|---|---|
| Worker/descendant process creation | job TotalProcesses with positive control | WIN15–17: NOT EXECUTED |
| URI/Launch/SubmitForm/JavaScript do not act | no callback is bound (W32 scan, banned symbols), S2 matrix on real binary; process monitor above | structural PASS (Linux); dynamic NOT EXECUTED |
| Host callbacks recorded and rejected/approved | **There are none**: no form environment, no action API, no JS platform is created. Policy: nothing to approve. | by construction |
| Network requests | no network code in `src` (source scan); no dynamic socket monitoring exists | **NOT VERIFIED dynamically** |
| File access outside approved operations | worker opens only the path it is asked for, by bytes; no dynamic file monitoring | **NOT VERIFIED dynamically** |

## JavaScript marker reconciliation
See `docs/PHASE2B_WINDOWS_VALIDATION_MATRIX.md`, section 4. Result: 20 markers; 15 had a required delivery signal; 17 showed one; 3 (Names, F, C) none; 0 of 20 executed a script. The earlier "15" was the required set, the list of "17" the observed one.

## Documentation reconciliation
- **A. CVE-2026-130976:** INCONCLUSIVE, release blocker. DLL not replaced. No inference from the version number.
- **B. Platform.Windows build:** both statements were about different things. `src/PocketPDF.Platform.Windows` **does** compile on Linux (`net10.0-windows` without WPF needs no Windows pack): `dotnet build src/PocketPDF.Platform.Windows/PocketPDF.Platform.Windows.csproj --no-incremental -c Release` on Ubuntu 24.04.5, SDK 10.0.115, exit 0, DLL produced. The statement "App and Platform.Windows cannot build on Linux" in the earlier log was **wrong for Platform.Windows**; it is true for `src/PocketPDF.App` (WPF), which fails with NETSDK1100. The older TEST_REPORT line ("not compiled in this phase") was true for that phase. Evidence: `test-results/windows-repair/build-log.txt`.
- **C.** Section 4 of the matrix.
- **D. Unsigned DLL.** SHA-256 `42d87f68957d745ce9377dfb1d8d63691e19082a7ec29ff421d22779d3142b29`. Provenance: file `pypdfium2_raw/pdfium.dll` inside the PyPI wheel `pypdfium2-5.15.2-py3-none-win_amd64.whl` (wheel SHA-256 `74d1bace34fb01c660d0b64344d5a4b7d276942b7c6623c88ab59ea21c5acfbd`), pinned in `third-party/pdfium-pin.json`; the exact PDFium source commit is **not** proven (see CVE note). The package verifies this hash before loading (mandatory since the corrective pass). Authenticode status `NotSigned` was reported from your Windows run; I could not check it here. A matching hash proves only that the file is the pinned one; it does **not** make an unsigned binary signed, trusted or safe. Signing the third-party DLL with our own certificate would assert only that we shipped it, and product signing (our exe/installer) is separate and does not vouch for it. Distribution policy: unchanged, development only, until the CVE is resolved with evidence and the build provenance and signing decision are made.
- **E.** Kill-on-close: see above.

## Not done / limits
- No Windows execution. No CI run. Network and file-access monitoring on Windows not built (would need ETW or similar). Native in-flight PDFium cancellation still NOT SUPPORTED. Overhead factor 2.0 still unmeasured.
- The Windows logs were not part of the request, so root causes marked STRONGLY SUPPORTED / HYPOTHESIS rest on code and the reported figures.

## How to validate
`tools\stage1-windows\run-stage1-windows.ps1` (or push to run `.github/workflows/windows-ci.yml`), then send the logs. Expected output lines to look at: `TIMING ...` (WIN18), `control worker job report ...` (WIN02), and any `Job: total=... members=[...]` failure text (WIN01).
