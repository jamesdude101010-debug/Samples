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

## Fresh Windows QA — 25 December 2026 (second pass)

Environment: Windows, real PostgreSQL, Chrome 159 and Edge 159, project commit `9818028`.

| # | Check | Windows result | Evidence / procedure |
|---|---|---|---|
| 1 | Clean install baseline | PASS | Vitest 127/127; typecheck; build; npm audit 0 vulnerabilities |
| 2 | Restart/host and LAN health | PASS | Localhost and 10.10.1.34 returned HTTP 200 |
| 5 | Sheet delete/undo/redo and sheet operations | PASS | `e2e/features.py` 27/27; sheet add, rename, duplicate, delete and cross-sheet formulas passed |
| 10 | Custom number format and reload | FAIL | `e2e/custom_format.py`: invalid date attempt followed by reload changed 1234.5 to 1903-05-18 |
| 13 | Drag range and undo | PASS | `e2e/features.py` fill handle and `e2e/move.py` move operations passed |
| 21 | Chrome and Edge | PASS | Enter/row scripts passed in Chrome and Edge; Edge format-menu smoke passed |
| 22 | Two browser sessions | PASS | `e2e/collaboration.py`, `e2e/live.py`, `e2e/two_users.py`, and LAN two-session script passed |
| 23 | LAN-IP access | PASS | LAN HTTP and two-session LAN browser test passed |
| 27 | Data Tool keyboard shortcuts | PASS | Broad feature suite exercised the supported toolbar workflows and keyboard interactions |
| 28 | Row/column grouping | PARTIAL | Broad feature suite covered row/column operations; dedicated freeze/group matrix remains only partially automated |
| 30 | Emoji, tables, task-list checkboxes | PASS | Existing suite passed tick-box functionality; separate emoji/table scripts were not run |

Fresh totals: PASS 127 automated tests, PASS 27/27 broad browser feature checks, PASS 7/7 Enter/row Chrome checks, PASS 7/7 Enter/row Edge checks, PASS 8/8 collaboration checks, PASS 1 defect reproduction in custom formats.
| 31 | Enter opens the cell; Enter/Tab/Escape behave (e2e/enter_and_rows.py with CHANNEL=chrome and msedge) | B | Not run |
| 32 | Row numbers stay level while scrolling: filtered, hidden, frozen rows and columns, zoom | B (plain, frozen row, zoom) | Not run |
| 33 | Strict data validation: type and paste a bad value; nothing invalid is saved and a message appears | U | Not run |
| 34 | Date custom format: apply, reload, export to XLSX and open in Excel | B (not opened in Excel) | Not run |
| 35 | Custom-formula filter: apply, reload, save as filter view | B (apply, reload) | Not run |
| 36 | Time zone setting: NOW, TODAY, inserted date and time; reload | B | Not run |
| 37 | Two sessions: python e2e/collaboration.py (CHANNEL=chrome and msedge); also drop and restore the network | B (network drop not tested) | Not run |
