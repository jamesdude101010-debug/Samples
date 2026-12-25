# Feature progress
## Custom number formats (Format > Number > Custom number format…)
Implementation: COMPLETED for number patterns (0 # , . % literals, positive;negative;zero). Date patterns: NOT STARTED.
Files: shared/format.ts, shared/format.test.ts, server/ops.ts, web/src/Editor.tsx, web/src/files.ts. No database migration.
Verification: Windows typecheck and production build passed; Vitest 111/111 passed. Browser custom-format workflow and XLSX round trip passed in Chrome against disposable data. Decimal-place buttons now rewrite custom patterns. Date patterns remain NOT STARTED.

## Isolated XLSX import
Implementation: COMPLETED (parsing in a throwaway Web Worker, 60 s limit). Files: web/src/xlsx.worker.ts, safeXlsx.ts, safeXlsx.test.ts, panels.tsx.
Verification: Windows typecheck, production build and full Vitest suite passed. Chrome completed valid, invalid, corrupt, oversized, repeated, formula, style, merge, custom-format and multiple-sheet XLSX import checks against disposable PostgreSQL. Edge completed login, document editing and format-menu smoke. Worker success, failure, timeout and transfer-failure lifecycle tests pass.

## Undo/redo of sheet operations (2026-12-24)
Status: Implemented but not fully verified. Covers add, duplicate, delete, rename, reorder (server/ops.ts, web/src/sync.ts). No migration.
Evidence: server/sheets.test.ts (add, delete, rename, move; duplicate not tested); `npm test` 112 passed, typecheck, build, `npm audit` 0, on Linux. Browser and Windows: not run.
Limits: undo is refused if someone else typed in a sheet being removed. Sheet colour and hide are unchanged by this work.

## Sort by fill or text colour (2026-12-24)
Status: Implemented but not fully verified. Swatches in the filter column menu (server/ops.ts, web/src/panels.tsx); matching rows move to the top. Filtering by colour already existed. Filter views: not implemented.
Evidence: server/colorsort.test.ts (fill colour only), `npm test`, typecheck, build on Linux. Browser and Windows: not run.

## Drag to move a range (2026-12-24)
Status: Implemented but not fully verified. Drag the round handle at the top left of the selection. Values, styles and references to moved cells follow; undoable.
Limits: refused over merges, protected, named, validated, rule-formatted, charted or commented cells; 10,000 cells at most; same sheet only. Another user's edit still in transit may land at the old location.
Evidence: server/rangemove.test.ts (overlapping move, formula, undo), `npm test`, typecheck, build on Linux. Mouse drag in a browser and Windows: not run.

## Templates (2026-12-24)
Status: Implemented but not fully verified. Home page "From a template…": budget, monthly expenses, project tracker, task list, invoice, inventory, attendance, financial report. Files: server/templates.ts, server/app.ts, web/src/main.tsx. No migration.
Limits: default column widths; task list "Done" cells are TRUE/FALSE text, not tick boxes. No user-made templates.
Evidence: server/templates.test.ts, server/app.test.ts, `npm test`, typecheck, build on Linux. Browser and Windows: not run.

## Folders (2026-12-24)
Status: Implemented but not fully verified. Private per-user folders: create, rename, delete, move a spreadsheet. Sharing and ownership unchanged.
Database: migrations/009_folders.sql (new table `folders`, new column `document_members.folder_id`); backup/restore includes folders. Rollback: restore the backup taken before upgrading.
Limits: no nested folders, no folder trash; deleting a folder keeps its spreadsheets.
Evidence: server/app.test.ts, server/folders.test.ts, `npm test`, typecheck, build on Linux (PGlite). Real PostgreSQL, browser and Windows: not run.

## Pivot tables, first version (2026-12-24)
Status: Implemented but not fully verified. Insert > Pivot table: one row field, optional column field, one value (Sum, Count, Average, Min, Max), one equals-filter. Written to a new sheet as formulas (shared/pivot.ts, web/src/PivotDialog.tsx). No migration.
Refresh: figures follow edits inside the source range. New categories or added rows need a new pivot table.
Limits: 200 row and 50 column groups; blank categories left out; not an editable pivot object.
Evidence: shared/pivot.test.ts, `npm test`, typecheck, build on Linux. Dialog, large-data speed and Windows: not run.

## Pictures, first version (2026-12-24)
Status: Implemented but not fully verified. Insert > Image (PNG, JPEG, WebP): move, resize, delete, undo. Shrunk in the browser and stored in sheet data, so it is saved and backed up with the sheet. No migration.
Limits: 8 per sheet; placed by position, not anchored to cells; included in XLSX export only (not import, not CSV); no drawings; each picture adds to version and undo storage; animated images become still.
Evidence: server/images.test.ts (data validation, undo), `npm test`, typecheck, build on Linux. Browser and Windows: not run.

## Browser checks (headless Chromium on Linux, throwaway PGlite database)
Passed: colour sort by fill; sheet delete undo/redo; custom number format incl. reload; drag move incl. undo (5 runs); pivot table creation; picture insert incl. reload; template creation and moving into a folder.
Fixed: a fast drag could drop one cell short (release arrived before the re-render); web/src/Editor.tsx. The fill handle uses the older pattern and was not tested for this.
Not run: Windows, Chrome/Edge, real PostgreSQL, XLSX round-trip, two-user collaboration.

## Chart axis titles (2026-12-24)
Status: Verified for column charts in headless Chromium on Linux (entry and reload); bar and line charts not viewed. Optional horizontal and vertical titles in the chart editor. Files: web/src/Chart.tsx, panels.tsx, server/ops.ts. No migration. Screenshot: docs/screens/chart-axis-titles.png. Windows: not run.

## Pictures in XLSX export (2026-12-24)
Exported pictures keep size and approximate position; WebP is converted to PNG. Import of pictures is not supported; hidden rows/columns are not accounted for in placement.
Evidence: web/src/pictures-export.test.ts; headless Chromium download contains the picture and custom number format. Not opened in Excel. Windows: see WINDOWS_TEST_TRACKER.md.

## Filter views (2026-12-24)
Data > Filter views: save the current filter under a name, apply it, delete it (20 per sheet). No migration.
Limits: views and the applied filter are shared by everyone on the sheet (not private per user); saving with an existing name replaces that view.
Evidence: headless Chromium on Linux (save, remove filter, reload, apply); `npm test`, typecheck, build. Delete was not tested.

## Selection tools (2026-12-24), Data > Tools
Fill down (Ctrl+D), fill right (Ctrl+R), insert date (Ctrl+;), insert time (Ctrl+Shift+;), change case, convert text to numbers, number the rows, reverse row order, shuffle rows, column statistics, word count, download selection as CSV.
Files: shared/tools.ts, web/src/Editor.tsx. No migration. Limits: 20,000 cells; reverse and shuffle rearrange only the selected columns; "Number the rows" overwrites the first selected column.
Evidence: shared/tools.test.ts; all twelve exercised in headless Chromium on Linux.

## Compared with the Google Sheets screenshots (2026-12-24)
Added: View > Group (rows/columns, collapse, ungroup); Insert > Drawing (freehand, saved as a picture); Insert > Pre-built tables; Insert > Emoji; real tick boxes in the Task list template. No migration.
Limits: group controls are buttons above the grid, not header brackets; collapsing hides for everyone and overlapping groups share hidden state; drawings cannot be re-edited; emoji list is 20 items. Sheet grouping is not built.
Still open from the screenshots: spelling, calculation settings, time zone, custom-formula filters, smart chips, themes, extensions.
Evidence: headless Chromium on Linux (group, emoji, table, drawing, tick box); `npm test`, typecheck, build.

## Windows QA verification (25 December 2026)
Clean install, 124-test Vitest suite, typecheck, production build and npm audit pass on Windows 10 build 26300 with PostgreSQL 18.4.

Chrome 159 browser verification passed for disposable registration/login, basic formula-bar editing, creation of all eight template types, and folder create/rename/open/move/delete behavior. Deleting a folder preserved its spreadsheet under All.

Localhost and LAN-IP HTTP access returned 200. Edge was installed but not browser-tested in this pass. The remaining feature matrix items are recorded as NOT RUN rather than inferred from Linux or unit-test evidence.

## Server-side data validation (2026-12-25)
Strict rules are now enforced by the server on cell writes (typing, paste, fill, clearing tools, direct WebSocket messages); a batch with any invalid value is rejected as a whole. Rules: shared/valid.ts. No migration.
Not re-checked: formulas, values already in cells, sorting, range moves (refused on validated cells), undo, restore and import into new sheets. Warning-only rules are unchanged.
Evidence: server/validation.test.ts; `npm test` 125 passed; e2e/features.py 27/27 and e2e/enter_and_rows.py pass in headless Chromium on Linux. Windows: not run.

## Date and time custom formats (2026-12-25)
Tokens: yyyy yy mmmm mmm mm m dddd ddd dd d hh h ss s AM/PM, separators / - . , : and space, quoted text. m is minutes after hours or before seconds. Month and day names are English. Files: shared/format.ts, web/src/files.ts. XLSX export writes real dates so Excel applies the format. No migration.
Limits: a typed time without a date is not treated as a time value; XLSX import still keeps only the date part of date cells.
Evidence: shared/dates.test.ts, `npm test` 126 passed; headless Chromium on Linux (display, reload, XLSX export). Not opened in Excel. Windows: not run.

## Custom-formula filters (2026-12-25)
Filter by condition > Custom formula is. Write the formula for the first data row (e.g. =B2>A2); it moves down row by row. Use $ to keep a reference fixed. Works with saved filter views. No migration.
Limits: a row whose formula returns an error, FALSE, 0 or blank is hidden.
Evidence: headless Chromium on Linux (apply, reload); `npm test`, typecheck, build. Windows: not run.

## Time zone setting (2026-12-25)
File > Settings > Time zone (20 zones; default is each computer's own). Applies to TODAY, NOW, Insert date and Insert time for that spreadsheet. No migration.
Not affected: typed dates, version history and comment timestamps.
Evidence: shared/clock.test.ts, `npm test` 127 passed; headless Chromium on Linux (NOW, reload, insert time). Windows: not run.

## Two-session collaboration check (2026-12-25)
Headless Chromium on Linux, throwaway database: e2e/two_users.py, live.py, typing_shift.py, move.py and the new e2e/collaboration.py (viewer, role change, concurrent edits to different cells, remote selection, range move, refresh, shared filter view, revocation) all passed. No defects found.
Not covered: simultaneous edits to the same cell, network drop and reconnect, commenter role, LAN address, Windows.

## Row expansion, private filter views, date-pattern fix (2026-12-25)
Rows shown = max(1000, added rows, used rows rounded up to 1,000). "+ Add 1,000 more rows" (editors) stores `rowCount` in sheet data. The 100,000 stable row IDs of existing sheets are unchanged; IDs are appended only beyond them (limit 500,000).
Filter views: now private per user (table `filter_views`), for any role; values/condition/colour filters and one sort column; the ordinary shared filter is unchanged. Views saved by the previous shared version remain and can be copied.
Number format: date patterns are refused on plain numbers in the Custom number format box (a deliberate difference from Google Sheets).
Migration: migrations/010_filter_views.sql (adds one table and index). Update: back up, stop.bat, copy files, `npm run build:web`, restart.bat, then Ctrl+F5 in each browser. Rollback: restore the backup and previous files.
Limits: selecting a whole column covers the rows currently shown; in a sorted view a dragged selection follows stored row order, not screen order; views are not copied with a duplicated spreadsheet; an open view is closed by a page reload (reopen it from the menu).
Evidence: `npm test` 132 passed, typecheck, build, e2e/views_rows_format.py, features.py 27/27, collaboration.py, enter_and_rows.py, headless Chromium on Linux with PGlite. Real PostgreSQL and Windows: not run.

## Feature pass, 25 December 2026 (written, NOT run)
None of the following has been type-checked, built or tested. No database migration, no new packages.
See UPGRADE_2026-12-25.md.

- Sheets: an added or duplicated sheet opens; deleting selects a neighbour; move left/right skips hidden sheets;
  duplicated self-references and pivot sources follow the copy.
- Sorting and filters: up to 10 sort levels (several colours per column); filter menu covers rows added below;
  sorting and range moves are refused if they would break a strict validation rule.
- Editing: fill continues day and month names and numbered labels; dragging scrolls at the edges; Escape cancels a
  drag; Ctrl+Enter fills the selection; Space toggles tick boxes; tools skip hidden and filtered rows.
- Templates: sample content, drop-down lists, attendance percentage, profit margin.
- Pivot tables: Data > Refresh pivot table (tables created from now on).
- Groups keep their own collapsed state and survive row and column changes better.
- XLSX: dates and times stay dates; TRUE/FALSE stay logical; links and named ranges exported; links and pictures
  imported; imported dates keep the time.
- Bar charts have value gridlines. Backups include the registration setting. Command-line backup and restore.
- Filter views: the "last view" offer is remembered per account.

Not done: pivot tables have one value field and one filter; drawings cannot be re-edited; pictures are not anchored
to cells; group controls are buttons rather than header brackets; sheet grouping is not built; charts are not
imported or exported in XLSX; data validation does not check formula results or values already in cells.
