# Tallygrid Windows QA Final Report

Date: 25 December 2026

## 1. Environment and project commit

- Repository: `jamesdude101010-debug/Samples`
- Project: `tallygrid/tg`
- Commit tested: `34527ecd8c83fa110143e1f7422970c44ab54baf`
- Windows PowerShell: 5.1
- Node.js: 26.13.1
- npm: 11.20.0
- PostgreSQL: 18.4
- Chrome: 159.0.8154.113
- Edge: 159.0.4402.78
- LAN address: `10.10.1.34:8000`
- PostgreSQL remained localhost-only and was not exposed to the LAN.

No live database reset, live restore, account/credential change, source-code change or application behavior change was performed.

## 2. Automated results

| Check | Result | Evidence |
|---|---|---|
| `npm ci` | PASS | 231 packages installed; 0 npm vulnerabilities |
| `npm run typecheck` | PASS | Exit code 0 |
| `npm test` | PASS | 29 test files; 132/132 tests |
| `npm run build:web` | PASS | 2277 modules transformed |
| Migration state | PASS | Real PostgreSQL migrations 001-010 present; no new migration in latest commit |
| `restart.bat` | PASS | Latest build started successfully |
| Localhost | PASS | HTTP 200 |
| LAN IP | PASS | HTTP 200 |

## 3. Browser results

- Chrome `e2e/features.py`: 27/27 PASS.
- Chrome and Edge private Filter-view/row script: PASS.
- Chrome and Edge `e2e/collaboration.py`: PASS for viewer/editor roles, concurrent edits, remote selection, range move, refresh and revocation.
- Chrome and Edge Enter/row script: PASS.
- Chrome custom-format script: PASS.
- Chrome XLSX QA: PASS for invalid, corrupt, oversized, valid and multi-sheet checks.
- Chrome range/move script: PASS.
- Edge format smoke: PASS.
- All eight templates: PASS in a disposable Chrome browser script.
- Two-row, two-level pivot: PASS; browser result contained North, South, products and Total 60.

## 4. Previous known findings revisited

### Private Filter view post-refresh

FIXED and confirmed. The private-view script passed in Chrome and Edge. Each account retained independent views and the normal sheet was restored after reload.

### Typecheck fixture

FIXED. `npm run typecheck` passes at the latest commit.

### Invoice template formula test

FIXED. Vitest 132/132 passed, and the browser invoice template returned `$20.00` for a quantity of 2 at unit price 10 and displayed `=IF(B2="","",B2*C2)`.

## 5. Newly executed template checks

The browser script used disposable accounts and documents.

| Template | Result | Actual evidence |
|---|---|---|
| Budget | PASS | Difference displayed `$0.00`; usage displayed `100.00%` |
| Monthly expense tracker | PASS | Formula output and reload behavior passed |
| Project tracker | PASS | Formula and status values passed |
| Task list | PASS | Tick boxes were visible and unchecked |
| Invoice | PASS | Entering 2 and 10 returned `$20.00`; formula was correct |
| Inventory | PASS | Stock value and status formulas passed |
| Attendance | PASS | Days present 4 and attendance 80.00% passed |
| Financial report | PASS | Revenue and financial formula values passed |

## 6. Backup and restore evidence

The live-backup command passed:

- Command: `npx tsx scripts/db.ts backup`
- Output: `data\backups\tallygrid-2026-12-25T10-33-52-615Z-manual.json.gz`
- No live data was deleted or overwritten.

Disposable restore creation was BLOCKED because the configured PostgreSQL role lacks permission to create a database. The live database was not modified or restored.

## 7. Counts

- PASS: 17
- FAIL: 0
- PARTIAL: 9
- NOT RUN: 11
- BLOCKED: 1

## 8. Defects

No reproducible application defect was found in the latest-commit scope actually executed.

## 9. Documented limitations not treated as defects

- Pivot tables support one value field and one filter and require a new pivot after source additions/categories change.
- Drawings cannot be re-edited.
- Pictures are not anchored to cells.
- Group controls are buttons rather than header brackets.
- Charts are not imported/exported by XLSX.
- Data validation does not check formula results or values already in cells.

## 10. Not run or blocked

Sheet reorder/hidden-sheet behavior; fill/text colour sorting; fill-handle fast drag; custom-format XLSX round trip; pictures/drawings and Excel picture verification; remaining chart types and titles; twelve Data Tools; dedicated Ctrl+D/R/date/time/Ctrl+Enter; row/column groups; custom-formula filters; time zones; physical network-drop recovery; disposable restore on a separate PostgreSQL database.

Folders were not repeated on the latest commit and therefore were not counted as latest evidence.

## 11. Overall readiness

**PARTIAL**

The latest commit fixes all three previously recorded known failures and passes a strong automated and browser baseline. It is ready for limited/feature-focused use, but the product is not fully ready for a complete release claim until the remaining chart, sorting, Data Tools, grouping, picture/drawing, custom-filter, time-zone and disposable restore matrices are completed.
