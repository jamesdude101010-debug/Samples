# Tallygrid Bugs Found

Date: 24 December 2026

## Fixed

### Custom decimal buttons did not change custom formats

- Severity: Medium
- Reproduction: Apply a custom pattern such as `#,##0.00`, then use Increase or Decrease decimal places.
- Previous behavior: The selected cells retained the original custom pattern because custom formatting is handled before the generic decimal setting.
- Root cause: `decimals()` updated only the generic `decimals` style property and did not rewrite custom patterns.
- Fix: Added `setCustomDecimals()` and changed the editor to rewrite all custom-format sections to the requested decimal count.
- Regression test: Added `setCustomDecimals()` unit coverage.
- Browser verification: Custom pattern application, increase, decrease and reload persistence passed.
- Status: FIXED

### Raw XLSX parser errors were shown to users

- Severity: Medium
- Reproduction: Choose an invalid or corrupt `.xlsx` file and start the import.
- Previous behavior: The dialog exposed JSZip internals such as "Can't find end of central directory".
- Root cause: `safeXlsx.ts` forwarded the worker error string directly to the UI.
- Fix: Added `workbookError()` to sanitize worker parser failures into one user-facing message.
- Regression test: Added unit coverage for sanitized parser errors and worker lifecycle failures.
- Browser verification: Invalid and corrupt workbook imports showed "This file is not a readable XLSX workbook." and left existing data unchanged.
- Status: FIXED

## Windows QA — 25 December 2026

No reproducible application defect was found in the Windows scope exercised:

- Chrome login and document creation passed.
- Basic formula-bar editing passed.
- All eight template selections created named documents.
- Folder create, rename, move, open and delete passed.
- Folder deletion preserved the contained spreadsheet.
- No real database data or credentials were modified.

The result is not evidence of correctness for the NOT RUN workflows in `WINDOWS_TEST_TRACKER.md`.

## Enter moved the selection instead of opening the cell (fixed 2026-12-25)
Root cause: the grid key handler in web/src/Editor.tsx mapped Enter to "move down". Fix: Enter on a selected cell opens the editor with the cursor at the end; Enter again commits and moves down. Shift+Enter while not editing still moves up; viewers still move down.
Regression test: e2e/enter_and_rows.py. Result: failed before the fix, passes after (headless Chromium, Linux). Chrome and Edge on Windows: NOT RUN.

## Row numbers skipped or vanished while scrolling (fixed 2026-12-25)
Root cause: web/src/style.css `.layer.left` inherited `top:0` from `.layer`, so the row-number layer stuck to the top and moved away from its rows. Frozen-column cells use the same layer. Fix: `top:auto`.
Regression test: e2e/enter_and_rows.py (scrolling, frozen row, resize, zoom). Before/after: docs/qa-screenshots/rows-before.png, rows-scrolled.png. Result: failed before, passes after (headless Chromium, Linux). Chrome and Edge on Windows: NOT RUN.
Not covered by that test: hidden or filtered rows, frozen columns, row resizing.
