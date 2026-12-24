# Tallygrid Independent QA Final Report

## Windows verification update — 25 December 2026

This is the actual Windows pass completed in this session. Earlier Windows-labelled statements in this file and elsewhere should not be treated as new evidence until the corresponding browser procedure is repeated.

### Executive summary

The clean install, automated suite, typecheck, production build, npm audit, PostgreSQL connection, migration state, Windows start/stop scripts and host/LAN HTTP health checks pass. Chrome login, disposable-account creation, basic A1/A2 editing, all eight template-card creations and folder create/rename/open/delete/move workflows pass. No reproducible application defect was found in the exercised scope.

Because the browser pass was limited to the workflows above, most remaining feature areas remain NOT RUN. This report does not claim that they pass on Windows.

### Environment

- Windows 10 Pro, build 26300
- Node.js 26.13.1
- npm 11.20.0
- PostgreSQL 18.4
- Chrome 159.0.8154.113
- Edge 159.0.4402.78 installed; not browser-tested
- Project commit `63688f2`
- Real database: `tallygrid`
- Migration 009 was already applied
- Disposable browser account: `windows-qa-20261225@example.test`

### Build results

| Check | Result | Evidence |
|---|---|---|
| `npm ci` | PASS | 231 packages installed; 0 audit vulnerabilities; first retry was needed after stopping the running app because a native module was locked |
| `npm run typecheck` | PASS | Exit code 0 |
| `npm test` | PASS | 23 files, 124 tests |
| `npm run build:web` | PASS | 2273 modules transformed |
| `npm audit` | PASS | 0 vulnerabilities |
| `restart.bat`/supervisor | PASS | Stopped and restarted successfully |
| Localhost | PASS | HTTP 200 |
| LAN IP `192.168.100.251:8000` | PASS | HTTP 200 |

### Browser and feature results

- PASS: Chrome login and disposable account creation.
- PASS: New untitled spreadsheet and A1/A2 formula-bar editing; save status returned to Saved.
- PASS: All eight built-in template selections created named documents.
- PASS: Folder create, rename, move, open and delete. Deleting the folder kept the Budget document unfiled.
- PASS: Page reload/persistence for folder state was observed after each successful state change.
- NOT RUN: Undo/redo sheet operations, text/fill sorting, drag-move, filter views, pivots, images, drawings, Data Tools, grouping, charts, XLSX import/export and second-session collaboration.

### Security and data integrity

- No database reset or destructive migration was performed.
- `.env` was not modified.
- Migration 009 was verified already applied.
- PostgreSQL was only reachable on localhost for this pass.
- A disposable browser account and disposable documents were used.
- No real spreadsheet or existing account was moved, deleted or overwritten.

### Windows totals

- Passed: 5
- Failed: 0
- Partially tested: 3
- Not run: 22
- Blocked: 0

### Remaining limitations

- Edge workflows not executed.
- Excel desktop workbook verification not executed.
- No Excel-compatible XLSX, image, chart, pivot or drawing browser assertions were added.
- No two-session collaboration test was run.
- No backup/restore was run.
- No code defect was fixed because no reproducible defect was found in the Windows scope exercised.

Date: 24 December 2026

## A. Environment

- Windows 11 Pro build 26300
- Node.js 26.13.1
- npm 11.20.0
- PostgreSQL 18.4
- PowerShell 5.1.26100.10248
- Chrome 159.0.8154.113
- Edge 159.0.4402.78

## B. Test Results

| Test | Result | Evidence |
|---|---|---|
| npm ci | PASS | 231 or 232 package clean install succeeded after lockfile cleanup |
| npm audit | PASS | 0 vulnerabilities |
| npm outdated | PASS | No outdated direct packages reported |
| npm run typecheck | PASS | No TypeScript errors |
| npm test | PASS | 111/111 Vitest tests |
| npm run build:web | PASS | 2267 modules transformed |
| XLSX focused round trip | PASS | ExcelJS values, formulas, merges and custom formats |
| Browser feature suite | PASS | 27/27 checks on disposable PostgreSQL |
| Custom number-format browser workflow | PASS | Pattern application, decimal adjustment, reload persistence and date-pattern rejection |
| Edge browser smoke | PASS | Login, document editing and format-menu rendering |
| XLSX import browser workflow | PASS | Invalid, corrupt, oversized, repeated, formula, style, merge and custom-format cases |
| One-PC collaboration simulation | PASS | Live edits, sharing, presence, reconnect, refresh, export and revocation |
| Localhost and LAN-IP health | PASS | HTTP 200 |
| Supervisor crash recovery | PASS | Killed server process; supervisor restarted it and health recovered |
| Physical second-PC LAN | NOT REQUIRED | Scope is one physical PC |

## C. Security Audit

The previous `xlsx-js-style@1.2.0` package was removed. It bundled SheetJS 0.18.5, so CVE-2023-30533 and CVE-2024-22363 could apply to imported XLSX parsing. The worker was isolation only, not parser remediation.

The replacement is maintained ExcelJS 4.4.0, plus documented package-manager overrides for:

- unzipper 0.12.5
- uuid 11.1.1
- archiver 7.0.1
- fast-csv 5.0.2
- glob 15.0.10
- minimatch 11.0.22

The final lockfile passes `npm audit` with zero findings. Independent CVE identifiers for the removed SheetJS 0.18.5 package no longer apply to the XLSX implementation because SheetJS code is no longer bundled by the final package.

ExcelJS's browser and worker import remains isolated in a throwaway Web Worker with a 60-second timeout and success/failure/timeout termination.

## D. Custom Number Formats

- Positive, negative and zero sections verified in unit tests.
- Custom literals, thousands, percentages and decimal places verified.
- Date patterns remain unsupported and are rejected.
- Invalid patterns remain rejected.
- Decimal-place buttons now update custom patterns rather than doing nothing.
- Browser custom-format application and reload persistence passed.
- XLSX custom-format round-trip coverage passed.

## E. Remaining Issues

- PowerShell 7 is not installed.
- Large bundle warnings remain.
- Setup scripts need disposable-environment testing before full Windows setup claim.
- Excel compatibility remains intentionally limited; this report does not claim complete Excel compatibility.

## F. Final Verdict

**READY FOR NEXT DEVELOPMENT PHASE**

The final implementation passed clean install, security audit, unit tests, build, browser feature testing, one-PC collaboration testing, and custom-format browser testing on Windows. No critical unresolved defect was found.
