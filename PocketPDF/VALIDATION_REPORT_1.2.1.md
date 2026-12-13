# Phase 1.2.1 validation report (2026-12-01)

> **Later update:** the project owner has since reported a successful Windows x64 verification. See docs/PHASE1_WINDOWS_VERIFICATION.md (user-reported; manual visual checks still open). The text below is the original report, written before that run.

# NOT APPROVED — WINDOWS VALIDATION NOT EXECUTED

Nothing in this report is Windows evidence. Fields that need a Windows run say NOT RUN rather than PASS or FAIL.

## Why it was not run
| Checked | Result |
|---|---|
| Linked GitHub account | None (repository listing refused: "no GitHub account linked") |
| GitHub token in the workspace shell | Rejected by GitHub as invalid; not used further |
| Git repository for the project | None |
| Linked Windows computer | None |
| Workspace | Linux x86_64; nuget.org unreachable |

## CI status
| Item | Value |
|---|---|
| Workflow run URL, run ID, commit hash | None |
| Windows runner version, Windows .NET SDK | None |
| Build configuration | Release (as configured; not run) |

## Build
| Item | Result |
|---|---|
| Restore | NOT RUN on Windows (fails on Linux: NETSDK1100) |
| Release build | NOT RUN |
| WPF/XAML | NOT RUN |
| Warnings, errors | Unknown |

## Tests
| Item | Windows | Linux (not Windows evidence) |
|---|---|---|
| Executed / passed / failed / skipped | NOT RUN | 75 / 75 / 0 / 0 |
| Duration | NOT RUN | about 1.4 s |

## Application
Process startup, window visibility, GUI automation, settings persistence, document tab and normal shutdown: **all NOT RUN.** There are no screenshots.

## Packaging
Framework-dependent, self-contained and portable packages, integrity, launch and checksums: **all NOT RUN.** No Windows ZIP or checksum exists.

## Artifacts requested
| Artifact | Available |
|---|---|
| Windows build, test, startup, GUI and package logs; verification summary; screenshots; packages; checksums | No |
| Linux unit-test output and script-test results | test-results/unit-tests.txt, test-results/pipeline-script-tests.txt |

## Audit: problems found and fixed
| ID | Finding | Evidence |
|---|---|---|
| W01 | **Blocker.** The compiled-XAML check searched for resource names as one-byte text. .NET stores them as UTF-16, so a good Windows build would have failed with exit 5 | Reproduced on a real assembly containing equivalent resource names; the new search finds them; regression test added. Not yet run on WPF output |
| W02 | Preventive: SDK detection could end in a script error instead of "SDK not found" under Windows PowerShell 5.1 | Based on 5.1 error-stream behaviour; not reproducible here |
| W03 | Preventive: the Release check required exactly one AssemblyInfo file; WPF temporary projects may leave more | Not confirmed to happen; the file is now selected by name |

Phase 1.2 described the XAML check as "unproven". It was wrong, and the Linux script tests did not catch it because they skip Windows-only checks.

Other Windows-only code was compared with the application source (window title, startup log text, self-test arguments and report format, data folder, automation IDs, saved theme text). The PE header offsets read correct values from a real x64 file. No other mismatch was found. This is review, not execution.

## Gaps against the 1.2.1 requirements, now added
Screen captures of the live window during the GUI test; one log per stage; SHA-256 comparison of extracted and published files; checksum read-back; package launch from a new temporary folder outside the project; runtime-mode check of each package; a check that self-contained and portable apps load the .NET runtime from their own folder; commit and run ID in the environment log; extra diagnostics uploads; a fuller .gitignore.
Their Windows-only parts have never run.

## Local verification script (`build\verify-windows.ps1`)
| Behaviour | State |
|---|---|
| Finds the project root from its own location; runs stages in order; stops on failure; exit codes | Tested on Linux with PowerShell 7.4 (stand-in stages) |
| Rejects a non-Windows system | Tested on Linux (exit 2) |
| Detects the SDK; restore, build, tests | Generic parts tested on Linux with a stand-in solution and the real test suite |
| Runs correctly on Windows, including launch, GUI and packaging | **Not verified** |

## Remaining issues
- **External blocker:** no Windows execution is available from this session.
- **Failed tests:** none on Linux. **Skipped on Linux:** none in the unit suite; every Windows check is unexecuted.
- **Bugs:** no confirmed open application bug; limitations are in docs/KNOWN_ISSUES.md. Compile, XAML, warning or startup failures remain possible.
- **Untested:** the whole WPF application, UI Automation, in-app self-test, packages, GitHub workflow, Windows PowerShell 5.1, Windows 10 and 11, scaling, file dialog, drag and drop, visual appearance. No independent code review.

## Gates
| Gate | State |
|---|---|
| Windows build and tests | Open |
| GUI verification | Open |
| Package verification | Open |
| Phase 2 | Not started; not ready |
