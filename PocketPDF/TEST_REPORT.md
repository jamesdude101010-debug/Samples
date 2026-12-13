# Test report

## Phase 2A (2026-12-01)
Linux: application tests 75/75 passed; S2 spike 50 passed, 0 failed, 2 skipped (test-results/s2-linux/). Spike not run on Windows. Windows results for Phase 1.2.1 are user-reported: docs/PHASE1_WINDOWS_VERIFICATION.md. Sections below are earlier records.

## Phase 1.2.1 (2026-12-01), Linux only
**No test ran on Windows.** `ci-test.ps1`: **75 run, 75 passed, 0 failed, 0 skipped** (test-results/unit-tests.txt). Two new tests cover how .NET encodes resource names (with a check that the build script uses that search) and the saved theme text the GUI test looks for. In a copy with the new search removed, the first test failed.
Script tests: 39 stage scenarios with expected exit codes and 14 helper cases (test-results/pipeline-script-tests.txt). The same 75 tests passed from a Git checkout with Windows line endings, on Linux. WPF code was neither compiled nor changed. The GUI smoke steps were not executed.

---

## Earlier: Phase 1.2

Environment: Linux, .NET SDK 10.0.115, PowerShell 7.4.6. **No test of any kind ran on Windows.**

### Automated tests
`dotnet run --project tests/PocketPDF.Tests -c Release` through `ci-test.ps1`: **73 run, 73 passed, 0 failed, 0 skipped** at that time.
64 earlier tests, 5 for the rules behind Phase 1.1 fixes (CoverageTests), 4 pipeline contracts (PipelineContractTests). The contracts are text checks.

Evidence that checks can fail:
- Four badly declared tests (runner audit) each failed with exit 1; a filter matching nothing also gave exit 1.
- In a copy with an unquoted automation-ID binding, a warning suppression, `continue-on-error` and a wrong manifest version, all 4 new contract tests failed.

Also: a CRLF copy with a German locale passed the 69 tests that existed at that point. With CI_BUILD_NUMBER=42 a library build was stamped file version 0.1.2.42, informational 0.1.2+build.42. The recent-files seed written by the smoke script loads in the application's storage class.

Limits: no test draws or operates the WPF interface. Windows-specific calls are not executed. Coverage was not measured.

### Pipeline scripts
test-results/pipeline-script-tests.txt. Stand-in programs only; not Windows validation. The GUI smoke script was only parsed and checked for matching IDs.

### Builds
| Target | Result |
|---|---|
| Libraries and tests | Build and run on Linux |
| Platform.Windows, WPF application | **Not compiled in this phase.** The 17 C# files were syntax-checked only (no syntax errors) |
| XAML compilation, Windows Release executable | **Not done / not produced** |

### Not performed
Windows build, launch, UI Automation, in-app self-test, manual checklist, screenshots, display scaling, Windows 10 and 11, GitHub workflow, Windows PowerShell 5.1, independent code review.
Test PDF fixtures and their expected behaviour are unchanged from Phase 1.1: damaged-but-valid-header and password-protected files open as information tabs.

**Phase 1.2 is not complete.**

## Corrective pass 2026-12-03 (Linux)
Main suite 148 passed, 0 failed, 0 skipped. Native integration 19 passed. S2 Linux spike 68 passed, 0 failed, 2 Windows-only skipped. Windows-only tests (8), Windows CI and S2 Windows: NOT RUN. Logs: test-results/corrective/.
