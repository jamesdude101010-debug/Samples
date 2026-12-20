# PocketPDF (working name)

Offline Windows PDF application.

**Status:** the project owner reports that Phase 1.2.1 passed Windows x64 build, tests, GUI smoke test and packaging (docs/PHASE1_WINDOWS_VERIFICATION.md, user-reported). Manual visual checks are still open.
Phase 2A and Phase 2B Stage 1 passed on Windows per the 2026-12-04 record (main 162/162, native + Windows-only 38/38, S2 70/70; user-reported, logs not in the archive). The PDFium binary is **development-only**: CVE-2026-130976 is INCONCLUSIVE and release-blocking, the source commit is not recovered, the DLL is unsigned, and Phase 2C is not authorised (docs/PHASE2B_SECURITY_GATE_DECISION.md).

## Verify on Windows
Needs Windows 10 or 11 x64 and the .NET 10 SDK x64. From the project folder in PowerShell:

    powershell -ExecutionPolicy Bypass -File build\verify-windows.ps1

See WINDOWS_BUILD.md for individual steps, GitHub Actions, packages and troubleshooting.

Unit tests alone (also run on Linux): `dotnet run --project tests/PocketPDF.Tests -c Release`.

## Command line
`PocketPDF.exe [file.pdf ...]` opens each file in its own tab; if PocketPDF is already running the files are sent to it. Details: docs/PHASE2H_COMMAND_LINE_REPORT.md.

## Data
`%LOCALAPPDATA%\PocketPDF\`, or `Data\` beside the app if a file named `portable.flag` is next to the executable.

## Documents
VALIDATION_REPORT_1.2.1.md, WINDOWS_BUILD.md, CI_REPORT.md, RELEASE_NOTES.md, BUG_REPORT.md, TEST_REPORT.md, FEATURE_STATUS.md, docs/MANUAL_CHECKLIST.md, docs/KNOWN_ISSUES.md,
docs/PHASE2_READINESS.md, docs/PHASE1.md, docs/ARCHITECTURE.md, docs/DEPENDENCIES.md, docs/ROADMAP.md,
docs/RISKS.md, docs/CODING_CONVENTIONS.md, docs/PHASE1_WINDOWS_VERIFICATION.md, docs/PHASE2_S2_SPIKE_REPORT.md, docs/PHASE2_IMPLEMENTATION_LOG.md.
