# Tallygrid Windows QA Final Report

Date: 25 December 2026

## 1. Environment and commit

- Repository: `jamesdude101010-debug/Samples`
- Project: `tallygrid/tg`
- Commit: `e42dda5e62d10b652fc416fb500803cb33240b0c`
- Windows PowerShell 5.1
- Node.js 26.13.1
- npm 11.20.0
- PostgreSQL 18.4
- Chrome 159.0.8154.113
- Edge 159.0.4402.78
- Real PostgreSQL service running; migrations 001 through 010 present

No live database reset, live restore, account/credential change, or application-source modification was performed.

## 2. Deliberately not repeated

The existing pass baselines for Enter-to-edit/navigation and row-number alignment were not rerun. The broad automated 127-test baseline was not repeated as a proxy for Windows browser verification.

## 3. Newly executed tests

- Clean `npm ci`
- Typecheck
- Vitest suite
- Production web build
- `restart.bat`
- localhost and LAN HTTP checks
- Chrome broad feature suite: 27/27
- Chrome and Edge two-session collaboration
- Chrome and Edge private-filter-view and row-expansion script
- Chrome custom number-format workflow
- Chrome XLSX import QA
- Chrome row/column move workflow
- Edge format smoke
- Real PostgreSQL migration-name verification

## 4. Counts

Based on the latest Windows execution section in `docs/WINDOWS_TEST_TRACKER.md`:

- PASS: 10
- FAIL: 3
- PARTIAL: 9
- NOT RUN: 17
- BLOCKED: 0

## 5. Defects

### FAIL: Private filter view post-refresh assertion

- Severity: Medium
- Reproduction:
  1. Register two disposable users.
  2. Create a sheet with `Status` in A1 and `Approved`/`Pending` values.
  3. Share the sheet with the second user as viewer.
  4. User A creates `Approved Only`.
  5. User B creates `Pending Only`.
  6. Refresh both browser sessions.
  7. The normal-sheet assertion for `A4 = Approved` fails for the private-view script.
- Evidence: `e2e/views_rows_format.py` failed consistently in Chrome and Edge.
- Scope: exact UI behavior after reload needs manual confirmation; the script does not provide a screenshot.

### FAIL: Typecheck fixture

- Severity: Medium
- Reproduction:
  1. Run `npm run typecheck` at commit `e42dda5`.
- Actual: `web/src/date-export.test.ts(6,63)` reports a missing required `text` property.
- Impact: Windows build is not blocked, but the TypeScript baseline is red.

### FAIL: Invoice template formula unit test

- Severity: Medium
- Reproduction:
  1. Run `npm test` at commit `e42dda5`.
- Actual: `server/app.test.ts` 53 expected `=SUM(D2:D4)`, but the inserted template cells did not contain it.
- Impact: one template application test fails; browser template data was not comprehensively rechecked.

## 6. Screenshots

- Edge format smoke passed without visual defect.
- The private-filter-view script failed before a defect screenshot was captured.
- `docs/screens/chart.png` and the existing QA evidence are from earlier browser runs, not from this latest pass.

## 7. Browser and database evidence

- Chrome 27/27 feature suite passed with no reported page errors.
- Chrome and Edge collaboration passed all eight checked behaviors.
- Chrome custom-format workflow and reload passed.
- Chrome XLSX QA passed valid, invalid, corrupt, oversized and repeated cases.
- Chrome move workflow passed insert/delete and row/column move.
- Edge format smoke passed.
- Chromium private-view and row-expansion script passed row expansion and date-format rejection, but failed private-view refresh behavior.
- PostgreSQL service remained running and 001-010 migrations were present.

## 8. Remaining untested items

Sheet reorder/undo/redo; fill/text sorting; fill-handle fast drag; all eight templates comprehensively; pivot tables; images/drawings and Excel export; stacked/area/donut charts and chart axis/title matrices; all twelve Data Tools and shortcuts; grouping; pictures in Excel; custom-formula filters; custom XLSX-format round trips; time zones; network-drop recovery; backup/restore against a disposable database.

## 9. Readiness assessment

**PARTIAL / NOT READY for a feature-complete claim.**

The application starts and serves HTTP on localhost and LAN, the production build passes, core Chrome feature coverage passes, XLSX/re-move workflows pass, and collaboration passes in Chrome and Edge. However, the latest Vitest/typecheck baseline is red, one private-filter post-refresh assertion fails consistently, and significant feature matrices remain untested.
