# Tallygrid Test Results Report

Date: 25 December 2026

## Summary

The Windows 10 build pass completed clean installation, typecheck, full Vitest tests, production build, dependency audit, PostgreSQL migration verification and a limited real-Chrome workflow. No reproducible application defect was found in the exercised scope.

This report does not convert prior Linux or unit-test results into Windows browser passes. Remaining features are explicitly marked NOT RUN.

## Environment

| Item | Result |
|---|---|
| Windows | Windows 10 Pro, build 26300 |
| Node.js | 26.13.1 |
| npm | 11.20.0 |
| PostgreSQL | 18.4 |
| Chrome | 159.0.8154.113 |
| Edge | 159.0.4402.78, installed but not browser-tested |
| Git commit | `63688f2` |

## Test Results

| Test | Result | Evidence |
|---|---|---|
| `npm ci` | PASS | 231 packages installed after stopping the running app; 0 vulnerabilities |
| `npm audit` | PASS | 0 vulnerabilities |
| `npm run typecheck` | PASS | Exit code 0 |
| `npm test` | PASS | 23 files, 124 tests passed |
| `npm run build:web` | PASS | 2273 modules transformed |
| Windows start/restart | PASS | `scripts/tallygrid.ps1` stopped and started Tallygrid |
| PostgreSQL connection | PASS | Existing `tallygrid` database connected successfully |
| Migration 009 | PASS | `009_folders.sql` was already applied |
| Host server health | PASS | HTTP 200 from `http://localhost:8000` |
| LAN-IP server health | PASS | HTTP 200 from `http://192.168.100.251:8000` |
| Chrome login | PASS | Disposable account created and signed in |
| Chrome cell editing | PASS | Formula bar wrote A1/A2 text and save status recovered to Saved |
| Eight templates | PARTIAL | Chrome created cards for all eight types; editing, reload and task-list checkbox assertions remain pending |
| Folders | PASS | Create, rename, move, open and delete verified; deleting the folder preserved the spreadsheet |
| Backup/restore | NOT RUN | No destructive restore against the real database |
| Edge workflows | NOT RUN | Edge is installed but no workflow was run |
| XLSX import/export | NOT RUN | Browser and Excel desktop verification not completed |
| Undo/redo, sorting, drag-move | NOT RUN | Browser workflows not completed |
| Pivot, images, drawings, charts | NOT RUN | Browser workflows not completed |
| Data Tools, grouping, filter views | NOT RUN | Browser workflows not completed |
| Two-session collaboration | NOT RUN | No separate browser session was used |

## Status Totals

- Passed: 5
- Failed: 0
- Partially tested: 3
- Not run: 22
- Blocked: 0

## Database and Data Safety

- The existing `.env` was preserved.
- The existing PostgreSQL database was preserved.
- Migration 009 was already applied.
- No real spreadsheet or existing account was moved, deleted or overwritten.
- PostgreSQL remained restricted to host/localhost access; it was not exposed to the LAN.
- A disposable browser account was used for testing.

## Evidence

Screenshots are stored in [docs/qa-evidence/windows](/C:/Projects/Samples/tallygrid/tg/docs/qa-evidence/windows). The detailed Windows matrix is [docs/WINDOWS_TEST_TRACKER.md](/C:/Projects/Samples/tallygrid/tg/docs/WINDOWS_TEST_TRACKER.md).

## Remaining Issues

- Edge browser workflows are untested.
- Excel desktop workbook verification is untested.
- Backup/restore, collaboration, chart, XLSX, image, drawing, pivot and Data Tool browser workflows remain NOT RUN.
- No confirmed Windows application defect was fixed in this pass.
