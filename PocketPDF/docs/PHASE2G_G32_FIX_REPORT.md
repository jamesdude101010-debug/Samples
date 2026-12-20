# Phase 2G — G32 failure on Windows: root cause and fix

## Failure (reported from Windows, not reproduced there by me)
`PrintingTests.G32` timed out after ~10 s waiting for progress to reach 3 (`done=1`, later report `done=2`, state `Printing`). 316/317 passed.

## Root cause
`PrintViewModel` received job progress through `new Progress<int>(callback)`. `Progress<T>` does not call the callback on the reporting thread. It captures `SynchronizationContext.Current` when it is constructed and posts every report to it; when there is no context (a plain test, Linux, any non-UI caller) it posts to the **thread pool**. So:

1. The progress value reached the UI property only after a thread-pool work item ran. Nothing guaranteed when. If the pool was busy or starved (it grows by about one thread per 0.5-1 s under load) the callback did not run, and the test's `PagesDone` stayed behind the real progress.
2. Posts to the pool are unordered, so report 3 could run before report 2; the original `PagesDone = n` could then move backwards (the intermediate "done=2").
3. The job thread (the real one is an STA thread) therefore depended on an implicit context capture made in platform-independent code, which the requirements forbid.

The test, the cancel path and the page source were correct: the gate in the test fired after three pages had been pulled and reported, so the page requests had progressed; only the **delivery** of progress was unreliable. The first fix (a "never go backwards" check) addressed point 2 but not points 1 and 3, which is why the failure came back on Windows with `done=1`.

**Proof, executed on Linux:** with the old `Progress<int>` restored, the new test G49 (job on its own thread, thread pool kept busy) fails with `vm.PagesDone: expected <3> but was <0>`; with the fix it passes. I could not run the Windows machine, so I cannot say which exact condition starved the pool there; the mechanism above is what the code allows and G49 demonstrates it.

## Fix
* `IUiDispatcher` (Presentation, no UI types) with `InlineDispatcher` as the default; `PrintingServices` has an optional `Ui` member; the App supplies `WpfUiDispatcher` (`Dispatcher.BeginInvoke`, Background priority).
* `PrintViewModel` no longer uses `Progress<T>`. Its `ProgressSink` records each report **immediately, on the reporting thread**, with an atomic maximum (`Interlocked.CompareExchange`), so a report is never lost and the value never goes backwards however reports are scheduled. Only the bound property update (`PagesDone`) goes through the dispatcher, coalesced to one pending update. After the job ends the final value is applied on the caller's (UI) thread.
* No change to the job thread: printing still runs on the STA thread; cancellation is unchanged (it never blocks: `Cancel()` only signals the token; pages are not requested after the token is set, and a page already being rendered finishes first because worker calls are not cancelled in flight).
* G32 is unchanged and keeps its assertions.

## New regression tests (all in `PrintingTests`)
G48 dispatcher only updates the UI property, coalesced and in order; G49 progress with a saturated thread pool and no context (the repro); G50 monotonic and complete on success; G51 late/out-of-order reports ignored; G52 cancel after the first page; G53 cancel after several pages; G54 cancel during a slow page render (cancel does not block, page finishes, no further page requested, dialog usable and prints again); G55 the G32 scenario repeated 40 times.

## Results (Linux only)
* Main suite: **325/325**, three consecutive runs (317 before + 8 new). Outputs: `test-results/phase2g-g32fix/`.
* Native PDFium suite (real Linux libpdfium): see `native-suite.txt` (53 tests).
* **Windows: NOT RE-RUN by me.** Windows verification of this fix is pending your run. The WPF project compiled on Windows before this change; the new `WpfUiDispatcher.cs` and the `App.xaml.cs` line are uncompiled.

```powershell
Set-Location C:\Projects\Samples\PocketPDF
git status --short --branch
powershell -ExecutionPolicy Bypass -File .\build\verify-windows.ps1
1..5 | ForEach-Object { dotnet run --project tests\PocketPDF.Tests -c Release 2>&1 | Select-String "SUMMARY|FAIL" }
```
Nothing was committed or pushed. CVE-2026-130976 remains INCONCLUSIVE and release-blocking; the PDFium pin is unchanged.
