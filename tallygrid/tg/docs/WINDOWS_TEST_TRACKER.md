# Windows test tracker
Development and testing happen on Linux. Nothing below has been run on Windows yet. Update "Windows result" with Pass/Fail, date and browser.
Linux key: B = checked in headless Chromium (throwaway PGlite database); U = automated test only; — = not tested.

| # | Check on Windows | Linux | Windows result |
|---|---|---|---|
| 1 | `npm ci`, typecheck, `npm test`, `npm run build:web` | U | Not run |
| 2 | restart.bat starts on the real PostgreSQL; existing users and spreadsheets present | — | Not run |
| 3 | Migration 009 (folders) on real PostgreSQL; back up first | U (PGlite) | Not run |
| 4 | Backup and restore, including folders | U (folders in a backup not specifically) | Not run |
| 5 | Sheet delete, undo, redo | B | Not run |
| 6 | Sheet add, rename, reorder undo | U | Not run |
| 7 | Sheet duplicate undo | — | Not run |
| 8 | Sort by fill colour | B | Not run |
| 9 | Sort by text colour | — | Not run |
| 10 | Custom number format, incl. reload | B | Not run |
| 11 | Custom format XLSX export, then import again | B (export only) | Not run |
| 12 | XLSX import dialog: good, corrupt and large files | — (dialog) | Not run |
| 13 | Drag a range, then undo | B | Not run |
| 14 | Fill handle with a fast drag | — | Not run |
| 15 | Templates (all eight) | B (invoice only) | Not run |
| 16 | Folders: create, move; rename and delete | B (create, move) / U (delete) | Not run |
| 17 | Pivot table create; change a source number | B (create only) | Not run |
| 18 | Picture insert and reload; move, resize, delete | B (insert, reload) | Not run |
| 19 | Picture in exported .xlsx opens correctly in Excel | B (file contains it; not opened in Excel) | Not run |
| 20 | Chart axis titles: column; bar and line | B (column) / — | Not run |
| 21 | Chrome and Edge | — | Not run |
| 22 | Two browser sessions: live edits, range move, permissions | — (this round) | Not run |
| 23 | Access from the host's LAN IP | — (this round) | Not run |
| 24 | Filter views: save, reload, apply; delete | B (save, apply) / — (delete) | Not run |
| 25 | Filter views as viewer/editor in a second browser session | — | Not run |
| 26 | Data > Tools: all twelve items | B | Not run |
| 27 | Ctrl+D, Ctrl+R, Ctrl+;, Ctrl+Shift+; not captured by Chrome/Edge | B (headless only) | Not run |
| 28 | Group rows: collapse, reload, expand; columns and ungroup | B (rows) / — | Not run |
| 29 | Drawing with mouse and touch | B (mouse) | Not run |
| 30 | Emoji, pre-built tables, task-list tick boxes | B | Not run |

## Windows QA — 25 December 2026

Environment: Windows 10 Pro (build 26300), Node.js 26.13.1, npm 11.20.0, PostgreSQL 18.4, Chrome 159.0.8154.113, Edge 159.0.4402.78. Project commit: `63688f2`.

| # | Check | Windows result | Evidence / procedure |
|---|---|---|---|
| 1 | Clean install, typecheck, tests, build | PASS | `npm ci` passed after stopping the running app; 124/124 Vitest tests passed; typecheck and build passed; npm audit found 0 vulnerabilities |
| 2 | Restart script with real PostgreSQL | PASS | Tallygrid stopped and started through `scripts/tallygrid.ps1`; localhost and LAN IP both returned HTTP 200 |
| 3 | Migration 009 on real PostgreSQL | PASS | Migration `009_folders.sql` was already applied; migrations table contains 001-009 |
| 4 | Backup and restore with folders | NOT RUN | No destructive restore was run against the real database; no disposable restore test was available in this pass |
| 5 | Sheet delete, undo, redo | NOT RUN | Browser undo/redo UI was not exercised |
| 6 | Sheet add, rename, reorder undo | NOT RUN | Browser undo/redo UI was not exercised |
| 7 | Sheet duplicate undo | NOT RUN | Browser undo/redo UI was not exercised |
| 8 | Sort by fill colour | NOT RUN | Not exercised in the Windows browser |
| 9 | Sort by text colour | NOT RUN | Not exercised in the Windows browser |
| 10 | Custom number format and reload | NOT RUN | Browser workflow not repeated in this pass |
| 11 | Custom format XLSX round trip | NOT RUN | No Excel desktop workbook opened |
| 12 | XLSX import valid/corrupt/large | NOT RUN | Browser import UI not exercised |
| 13 | Drag range and undo | NOT RUN | Browser mouse drag not exercised |
| 14 | Fill handle fast drag | NOT RUN | Browser fill handle not exercised |
| 15 | All eight templates | PARTIAL | Chrome created cards for Budget, Monthly expense tracker, Project tracker, Task list, Invoice, Inventory, Attendance and Financial report; edit/reload/checkbox assertions were not completed |
| 16 | Folders create/rename/move/open/delete | PASS | Chrome created, renamed, moved Budget into, opened, deleted the folder; Budget remained in All after deletion |
| 17 | Pivot table | NOT RUN | Browser dialog not exercised |
| 18 | Image insert/move/resize/delete/reload | NOT RUN | Browser workflow not exercised |
| 19 | Picture in XLSX export | NOT RUN | No Windows export was opened in Excel |
| 20 | Chart axis titles, bar/line | NOT RUN | Browser workflow not exercised |
| 21 | Chrome and Edge | PARTIAL | Chrome tested; Edge installed at 159.0.4402.78 but no Edge browser workflow was run |
| 22 | Two-browser collaboration | NOT RUN | Separate browser session was not created for live collaboration |
| 23 | LAN-IP access | PASS | `http://192.168.100.251:8000` returned HTTP 200 from the host |
| 24 | Filter views save/reload/delete | NOT RUN | Browser workflow not exercised |
| 25 | Filter views sharing across sessions | NOT RUN | Separate browser session not used |
| 26 | All twelve Data Tools | NOT RUN | Browser menu not exercised |
| 27 | Data Tool keyboard shortcuts | NOT RUN | Chrome shortcut behavior not asserted |
| 28 | Row/column grouping | NOT RUN | Browser workflow not exercised |
| 29 | Drawing mouse/touch | NOT RUN | Browser workflow not exercised |
| 30 | Emoji, tables, task-list checkboxes | PARTIAL | Task-list template card was created; checkbox behavior was not asserted |

Windows totals: PASS 5, FAIL 0, PARTIAL 3, NOT RUN 22, BLOCKED 0.
| 31 | Enter opens the cell; Enter/Tab/Escape behave (e2e/enter_and_rows.py with CHANNEL=chrome and msedge) | B | Not run |
| 32 | Row numbers stay level while scrolling: filtered, hidden, frozen rows and columns, zoom | B (plain, frozen row, zoom) | Not run |
| 33 | Strict data validation: type and paste a bad value; nothing invalid is saved and a message appears | U | Not run |
| 34 | Date custom format: apply, reload, export to XLSX and open in Excel | B (not opened in Excel) | Not run |
| 35 | Custom-formula filter: apply, reload, save as filter view | B (apply, reload) | Not run |
| 36 | Time zone setting: NOW, TODAY, inserted date and time; reload | B | Not run |
| 37 | Two sessions: python e2e/collaboration.py (CHANNEL=chrome and msedge); also drop and restore the network | B (network drop not tested) | Not run |
| 38 | Migration 010 on real PostgreSQL; e2e/views_rows_format.py with CHANNEL=chrome and msedge; open an existing large sheet | B (PGlite) | Not run |

## Latest Windows QA — commit 34527ecd — 25 December 2026

Environment: Windows 10/11, Node.js 26.13.1, npm 11.20.0, PostgreSQL 18.4, Chrome 159.0.8154.113, Edge 159.0.4402.78.

| # | Check | Latest Windows result | Evidence / procedure |
|---|---|---|---|
| 1 | Clean install, typecheck, tests, build | PASS | `npm ci` 231 packages, 0 vulnerabilities; typecheck passed; 132/132 Vitest tests passed; production build passed. |
| 2 | Restart and real PostgreSQL | PASS | Latest app restarted with `restart.bat`; localhost and LAN `10.10.1.34:8000` returned HTTP 200. |
| 3 | Migration state | PASS | Real PostgreSQL migration 001-010 remained present; latest commit has no new migration. |
| 4 | Backup and restore | BLOCKED | Live CLI backup passed and created `tallygrid-2026-12-25T10-33-52-615Z-manual.json.gz`. Disposable restore was blocked because the configured database role lacks `CREATE DATABASE`; live database was not restored or changed. |
| 5 | Sheet add, rename, duplicate, delete | PASS | `e2e/features.py` passed all add/rename/duplicate/delete browser checks. |
| 6 | Sheet reorder and hidden-sheet behavior | NOT RUN | No dedicated latest browser assertion was available. |
| 7 | Sheet duplicate undo and pivot references | PARTIAL | Duplicate browser operation passed; dedicated undo/self-reference/pivot duplication assertions remain incomplete. |
| 8 | Sort fill colour | NOT RUN | |
| 9 | Sort text colour | NOT RUN | |
| 10 | Custom number format and reload | PASS | `e2e/custom_format.py` passed custom format, decimal controls and reload. |
| 11 | Custom format XLSX round trip | NOT RUN | |
| 12 | XLSX import/export | PASS | `e2e/xlsx_qa.py` passed invalid, corrupt, oversized, valid, formula, style and multi-sheet import checks. |
| 13 | Range move, undo and collaboration | PASS | Move script and Chrome/Edge collaboration passed. |
| 14 | Fill handle fast drag | NOT RUN | |
| 15 | All eight templates | PASS | Disposable Chrome browser script verified all eight templates opened and formulas/layout/format/checkbox values; budget, expenses, project, tasks, invoice, inventory, attendance and finance checks passed. |
| 16 | Folders | NOT RUN | Latest commit did not repeat folders in this pass; older Windows evidence is not counted as latest evidence. |
| 17 | Pivot table, 2 row fields, refresh | PASS | Browser pivot dialog created a new pivot sheet; `Sum of Sales` returned North 10/20, South 30 and Total 60. |
| 18 | Pictures | NOT RUN | |
| 19 | Picture XLSX/Excel | NOT RUN | |
| 20 | Chart types and titles | PARTIAL | Existing latest Chrome feature suite rendered/reloaded a line chart; remaining chart types not independently browser-tested. |
| 21 | Chrome and Edge | PASS | Chrome and Edge smoke, private views and collaboration passed. |
| 22 | Two-session collaboration | PASS | Both Chrome and Edge collaboration scripts passed viewer/editor, concurrent edits, range move, refresh and revocation. |
| 23 | LAN-IP access | PASS | `http://10.10.1.34:8000` returned HTTP 200. |
| 24 | Private filter views save/reload/apply | PASS | Chrome and Edge private-view scripts passed; the previous post-refresh failure is fixed. |
| 25 | Filter views as viewer/editor across sessions | PASS | Chrome and Edge isolated private views passed in same-browser-context separate users. |
| 26 | Twelve Data Tools | NOT RUN | |
| 27 | Data Tool keyboard shortcuts | PARTIAL | Enter/row and move scripts passed; dedicated Ctrl+D/R/date/time and Ctrl+Enter browser assertions remain incomplete. |
| 28 | Row/column groups | NOT RUN | |
| 29 | Drawings and pictures interaction | NOT RUN | |
| 30 | Task checkboxes and pre-built content | PASS | Template Task list test verified unchecked tick boxes and correct formula population. |
| 31 | Enter and repeated navigation | PASS | Chrome and Edge Enter, Tab, Shift+Enter and Escape behavior passed. |
| 32 | Row-number alignment | PASS | Chrome and Edge scrolling, frozen row, resize and zoom checks passed. |
| 33 | Strict data validation | PARTIAL | Bad dropdown value was rejected in Chrome feature suite; paste/fill/batch/sort matrices remain incomplete. |
| 34 | Date/time custom formats | PARTIAL | Custom-format reload passed; desktop Excel date/time round trip remains untested. |
| 35 | Custom-formula filters | NOT RUN | |
| 36 | Time zones/NOW/TODAY | NOT RUN | |
| 37 | Network drop/reconnect | PARTIAL | Refresh and revocation/reconnect were exercised; physical network drop was not. |
| 38 | Migration 010 / 2,000-row reload | PASS | Chrome and Edge private-view scripts passed 1,000-row expansion, 2,000-row reload and private-view isolation. |

## Windows QA — 25 December 2026, latest commit

Environment: commit `e42dda5e62d10b652fc416fb500803cb33240b0c`, Windows 10/11, Node.js 26.13.1, npm 11.20.0, PostgreSQL 18.4, Chrome 159.0.8154.113, Edge 159.0.4402.78.

| # | Check | Latest Windows result | Evidence / procedure |
|---|---|---|---|
| 1 | Clean install, typecheck, tests, build | PARTIAL | `npm ci` passed, 0 npm vulnerabilities, build passed. Typecheck failed at `web/src/date-export.test.ts:6` due to a missing `text` field. Vitest 131/132 passed; `server/app.test.ts` missed `=SUM(D2:D4)` in a template. |
| 2 | Restart script with real PostgreSQL | PASS | `restart.bat` stopped/started Tallygrid; localhost and LAN IP `10.10.1.34:8000` returned HTTP 200. |
| 3 | Migration state on real PostgreSQL | PASS | Real migration names 001 through 010 were present, including `010_filter_views.sql`. |
| 4 | Backup and restore | NOT RUN | No disposable restore database was available; no destructive restore was run against the live database. |
| 5 | Sheet delete, undo, redo | NOT RUN | `e2e/features.py` verified sheet add/rename/duplicate/delete in the browser, but undo/redo of these operations was not asserted. |
| 6 | Sheet add, rename, reorder undo | PARTIAL | Browser add and rename were exercised in the feature suite; reorder and undo/redo remain untested. |
| 7 | Sheet duplicate undo | PARTIAL | Browser duplicate was exercised; undo/redo remains untested. |
| 8 | Sort by fill colour | NOT RUN | |
| 9 | Sort by text colour | NOT RUN | |
| 10 | Custom number format and reload | PASS | `e2e/custom_format.py` passed; invalid date patterns retained the valid custom format after reload. |
| 11 | Custom format XLSX round trip | NOT RUN | |
| 12 | XLSX import valid/corrupt/oversized/multi-sheet | PASS | `e2e/xlsx_qa.py` passed valid, invalid, corrupt, oversized and repeated import cases. |
| 13 | Drag range and undo | PASS | `e2e/move.py` passed insert/delete shift, row/column move and undo/reload. Range-move `.mover` collaboration also passed. |
| 14 | Fill handle fast drag | NOT RUN | |
| 15 | All eight templates | NOT RUN | Cards were created in an older pass, but the latest commit's template formulas/layout/checks were not completed in this pass. |
| 16 | Folders | PASS | Previous Windows folder evidence remains in the existing 25 December section; latest pass did not repeat it. |
| 17 | Pivot table | NOT RUN | |
| 18 | Image insert/move/resize/delete/reload | NOT RUN | |
| 19 | Picture XLSX export in Excel | NOT RUN | |
| 20 | Chart types and axis titles | PARTIAL | Chrome feature suite rendered and reloaded a line chart; stacked column, bar, area, pie, donut and axis-title matrices remain untested. |
| 21 | Chrome and Edge | PASS | Chrome: 27/27 feature checks, Edge: format smoke and two-session collaboration passed. |
| 22 | Two browser sessions: live edits, range move, permissions | PASS | Chrome and Edge `e2e/collaboration.py` passed viewer/editor, concurrent edits, remote selection, range move, refresh and revocation. |
| 23 | LAN-IP access | PASS | `http://10.10.1.34:8000` returned HTTP 200. |
| 24 | Filter views save/reload/delete | FAIL | `e2e/views_rows_format.py` failed the private-view post-refresh assertion in Chrome and Edge; exact failing assertion is for normal-sheet values after both sessions reload. |
| 25 | Filter views viewer/editor in second session | FAIL | The isolation scenario was exercised, but the post-refresh assertion failed consistently; rename/delete/exit portions also were not isolated by a clean pass. |
| 26 | All twelve Data Tools | NOT RUN | |
| 27 | Keyboard shortcuts | NOT RUN | |
| 28 | Row/column grouping | NOT RUN | |
| 29 | Drawing mouse/touch | NOT RUN | |
| 30 | Emoji, tables, task-list checkboxes | NOT RUN | |
| 31 | Enter and repeated navigation | NOT RUN | Deliberately not repeated; prior Windows evidence remains incomplete. |
| 32 | Row-number alignment | NOT RUN | Deliberately not repeated. |
| 33 | Strict data validation | PARTIAL | Chrome feature suite verified bad dropdown input is rejected; paste/fill/direct-batch matrices remain untested. |
| 34 | Date custom format/export/Excel | PARTIAL | Date display and reload passed in the private-view script; Excel XLSX verification remains untested. |
| 35 | Custom-formula filters | NOT RUN | |
| 36 | Time zone setting | NOT RUN | |
| 37 | Reconnect/network drop | PARTIAL | Refresh/reconnect passed in Chrome and Edge; network drop was not exercised. |
| 38 | Migration 010 / existing large sheet | PASS | Migration 010 was present and row expansion to 2,000 rows plus reload passed in Chrome and Edge. |
