# Tallygrid Fresh Windows QA Report

Date: 25 December 2026  
Project commit: `9818028`  
Environment: Windows, Node.js 26.13.1, npm 11.20.0, PostgreSQL 18.4, Chrome 159, Edge 159

## A. Executive summary

The current Tallygrid implementation passed the fresh automated baseline and the majority of exercised real-browser workflows. Enter-to-edit, repeated Enter navigation, row-number alignment, Edge, XLSX import, LAN access, broad spreadsheet features and two-session collaboration all passed. One reproducible medium defect was found in custom number-format persistence after an invalid date-pattern attempt.

## B. Automated verification

| Check | Result |
|---|---|
| `npm test` | PASS: 26 files, 127 tests |
| `npm run typecheck` | PASS |
| `npm run build:web` | PASS: 2274 modules transformed |
| `npm audit` | PASS: 0 vulnerabilities |
| Localhost HTTP | PASS: 200 |
| LAN HTTP | PASS: 200 |

## C. Reported bug verification

### Enter-key behavior

- Chrome: PASS.
- Edge: PASS.
- Verified: single click selects, Enter opens, repeated Enter moves down, Escape cancels, Tab/Shift+Tab commit and navigate, Shift+Enter moves up, double-click opens, direct typing works, and formula-bar editing remains synchronized.

### Row-number alignment

- Chrome: PASS.
- Edge: PASS.
- Verified top, middle, distant, fast and slow scrolling, frozen-row behavior, combined horizontal/vertical movement, window resize and zoom.
- No duplicate, skipped or misaligned row numbers were reproduced.

## D. Browser feature results

The broad Chromium feature suite passed 27/27 checks, including formulas, formatting, sorting, filtering, conditional formatting, validation, merge, insert/delete, fill handle, find/replace, named ranges, charts, comments, versions, sheets, imports/exports, print, context menus, settings, home operations, data cleanup, borders, wrapping, rotation, paste special and advanced filters.

Additional scripts passed:

- Edge format-menu smoke
- XLSX invalid/corrupt/oversized/valid/multi-sheet import
- Row and column move
- Concurrent typing during cell insertion
- Live collaboration
- LAN two-user collaboration
- Focus and paint-format checks

## E. Collaboration

The following passed:

- Viewer cannot edit.
- Editor role can edit.
- Concurrent edits in different cells.
- Remote selection visibility.
- Range move synchronization.
- Refresh/reconnection.
- Shared filter views.
- Access revocation.
- Permission revocation after refresh.
- LAN presence and same-cell conflict handling.
- Offline editing/reconnect behavior.

One-PC collaboration latency: 40 samples, median 32 ms, p95 60 ms, max 394 ms.

## F. Defect

**Medium — Custom number format lost after invalid date-pattern attempt**

1. Enter `1234.5` in A1.
2. Apply custom format `#,##0.000`.
3. Confirm `1,234.500`.
4. Attempt `yyyy-mm-dd` as a custom date format.
5. Reload.

Actual: A1 displays `1903-05-18`.  
Expected: the last valid custom format remains `1,234.500`, or the invalid attempt leaves persisted formatting unchanged.

Reproduced twice by `e2e/custom_format.py`. No source fix was made.

## G. Database and safety

The real PostgreSQL database was not reset or recreated. Existing accounts and spreadsheets were not deleted or overwritten. Test accounts and documents were used for browser workflows. PostgreSQL remains restricted to localhost listeners; LAN clients use the Tallygrid HTTP application port.

## H. Limitations and untested areas

- Backup/restore against a disposable database copy was not fully run.
- The Admin-only credential assumptions in `e2e/admin_undo.py` do not match the preserved live credentials and were therefore blocked without changing them.
- No destructive migration or existing-data restore was run.
- Physical second-computer testing was not required and was not performed.
- Dedicated exhaustive template/pivot/image/chart/filter-view matrices remain dependent on feature-specific browser scripts; the broad 27-check suite passed the implemented UI areas it covers.
