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
