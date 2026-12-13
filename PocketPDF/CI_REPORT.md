# CI report: Phase 1.2, updated for 1.2.1 (2026-12-01)

The current evidence and gate status are in VALIDATION_REPORT_1.2.1.md. **NOT APPROVED — WINDOWS VALIDATION NOT EXECUTED.**

> Later: the project owner reports a local Windows verification passed (docs/PHASE1_WINDOWS_VERIFICATION.md). No GitHub run has been reported.

**The Windows pipeline has never run.** No GitHub repository was connected, the workspace is Linux, and nuget.org was blocked.
There are no Windows build, test, smoke-test or artifact results.

## Architecture
One script per stage in `build\`, used both locally and by the workflow. `ci-common.ps1` holds exit codes, logging and result files; `gui-smoke.ps1` holds the UI Automation steps. Each stage writes `artifacts\results\<stage>.json` as PASS, FAIL or INCOMPLETE. A skipped check can never produce PASS, a stage with no checks fails, and `verify-windows.ps1` clears old results before running and rejects script-test results in normal mode.

## Workflow
`.github/workflows/windows-ci.yml`: environment report, checkout, .NET 10 setup, build, test, smoke, package, summary, uploads. Triggers: push (all branches), pull request, manual. `windows-latest`, 30-minute limit, read-only permissions, no `continue-on-error`. Pinned actions: checkout 7.0.1, setup-dotnet 6.1.0, upload-artifact 7.0.2. actionlint 1.7.12 reported no problems; that is not a run.

## Results
| Item | Windows | What was done on Linux |
|---|---|---|
| Restore of whole solution | Not run | Fails for the WPF project: NETSDK1100 (script exit 3) |
| Release build, XAML compilation | Not run | Not possible |
| Automated tests | Not run | 75 of 75 passed |
| Executable verification | Not run | Generic checks passed on a two-project console stand-in; Windows-only checks skipped |
| Start-up test | Not run | Script logic tested with a stand-in |
| Main window and GUI smoke | Not run | Never executed |
| Packaging and package launch | Not run | Logic tested with stand-in folders; no Windows ZIP |
| Log and artifact upload | Not run | Not testable |

Script scenarios and observed exit codes: test-results/pipeline-script-tests.txt.

## Paths a Windows run is expected to produce
| Path | Content |
|---|---|
| `artifacts\verification-summary.txt` | Overall result |
| `artifacts\logs\` | environment, restore, build, unit-tests, publish, process output, app logs |
| `artifacts\results\` | Stage results, test-summary.txt, app.json |
| `artifacts\smoke\<label>\ui\` | In-app self-test reports and renderings |
| `artifacts\smoke\<label>\gui\` | Screen captures of the live window |
| `artifacts\logs\stage-*.log` | One log per stage |
| `artifacts\packages\` | `PocketPDF-0.1.2.N-{framework-dependent,self-contained,portable}-win-x64.zip`, SHA256SUMS.txt, build-info.json |

## Limitations
- UI Automation on a hosted runner is unproven. The element IDs are checked only as text.
- The runner is Windows Server. It does not establish Windows 10 or 11 compatibility, visual quality, scaling, the file dialog or drag and drop.
- The compiled-XAML check was wrong in 1.2 and is fixed (W01). It has not run on real WPF output.
- The package launch test on the build machine does not show that a package works on a PC without .NET installed.
- Logs contain file paths from the build machine. Screenshots can show paths.

## Remaining blockers
1. No Windows execution. Either run `build\verify-windows.ps1` on Windows and share the summary and logs, or put the project in a GitHub repository and run the workflow.
2. Whatever that first run reveals: compile errors, XAML errors or warnings in the WPF project are all still possible.
3. Manual checklist on a real Windows 10 or 11 PC.

## Acceptance criteria
| Criterion | State |
|---|---|
| Windows workflow exists | Met (file only; never run) |
| Full solution restores | **Not met** |
| Full Release compile on Windows | **Not met** |
| WPF XAML compiles | **Not met** |
| All required tests execute and pass | **Not met on Windows** (75 of 75 on Linux) |
| Failures fail the workflow | **Not proven** (script exit codes tested; workflow never run) |
| Executable verified | **Not met** |
| Start-up smoke test works | **Not met on Windows** |
| Logs saved and artifacts uploaded | **Not met** (script logs tested; no upload) |
| Local verification script works on Windows | **Not met** |
| Strict warnings restored or documented | Setting restored; clean WPF build unproven |
| No Phase 2 work | Met |
| Documents updated; feature status reflects evidence | Met |

**Verdict: Phase 1.2 is INCOMPLETE. NOT APPROVED. Not ready for Phase 2.**

## Corrective pass 2026-12-03
A native stage (`build/ci-native.ps1`) was added to the workflow after the main tests. It has not run on Windows; its script logic was exercised in script-test mode on Linux (test-results/corrective/native-ci-script-test.txt).
