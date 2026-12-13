# Release notes

## Phase 2B Stage 1 and stabilization (2026-12-02)
Worker, PDFium adapter and client added; not wired into the app; no viewer. Development use only: the PDFium binary has an unresolved CVE status and must not be distributed. See docs/PHASE2B_STAGE1_STABILIZATION_REPORT.md.

## Phase 2A (2026-12-01)
PDFium spike and report only; no change to the application. See docs/PHASE2_S2_SPIKE_REPORT.md. Older entries below describe what was known then.

## Phase 1.2.1 (2026-12-01), version still 0.1.2
Pipeline and repository changes only; the application is unchanged. **Windows validation was not executed.**
- Fixed a check that would have failed every successful Windows build (W01); two preventive script fixes.
- Added live-window screen captures, stage logs, package integrity, checksum, isolation and runtime checks.
- Fuller .gitignore; GitHub first-run steps; VALIDATION_REPORT_1.2.1.md.
- 2 more tests (75).

## 0.1.2 (Phase 1.2, 2026-12-01)

Source-only development snapshot. **Never compiled or run on Windows. No executable is included.** No PDF viewing or editing.

## Added
- GitHub Actions Windows workflow and shared local scripts; one-command verification.
- Start-up test, UI Automation smoke test, and packaging scripts for framework-dependent, self-contained and portable ZIPs.
- Automation IDs on navigation, Open File, theme, recent-file and page elements.
- Build-number versioning.
- 9 more tests (73 in total); `.gitattributes`.

## Changed
- Warnings are errors for the WPF project too.
- Stricter test runner with totals, duration and timeout.
- Theme selection, maximized-state memory and panel resizing logic moved into testable classes.
- `build.ps1` and `self-test.ps1` now wrap the new scripts; output is under `artifacts\`.

## Fixed
Pipeline, test and preventive items P01 to P08 in BUG_REPORT.md. No new confirmed application bug.

## Corrective pass (2026-12-03)
No user-visible change. Worker client hardened; PDFium hash and resource limiter now mandatory; development use only.
