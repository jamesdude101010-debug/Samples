# Audit report, 24 December 2026

## Fixed
- A queued or offline edit now follows its cell through insert/delete cells; its formulas are re-pointed.
- An edit aimed at a deleted cell, row or column is refused and the typed text is shown.
- Typing while someone else inserts cells saves to the cell that was opened.
- An edit queued before a version restore is refused.
- Validation, conditional formats, charts, filter and band ranges, named and protected ranges, and comments follow shifted cells, with undo and redo.
- Reversed ranges such as C3:C1 no longer turn into #REF!.
- Notes and links can no longer be pushed off the sheet.
- Redo of a row or column delete is no longer refused because of your own earlier redos.
- Server reliability: a supervisor restarts the server after a crash, start waits for a database health check (/api/health), and `tallygrid.ps1 doctor` reports common problems.

## Tests run (Linux, PostgreSQL 16, Chromium)
- Vitest: 87/87 before changes; 100/100 after (12 new in server/integrity.test.ts, 11 of which failed on the original code; 1 supervisor test).
- TypeScript typecheck and production build: passed.
- Browser scripts: features (27/27), move, two_users, live, admin_undo, restore, typing_shift (new), latency (median 22 ms, p95 37 ms), lan: passed.
- lan ran on one machine through its network address, without a server restart. This is a simulation, not a physical LAN test.

## Not done or not verified
- Windows: not run on Windows. The scripts parse in PowerShell 7.4; start, duplicate start, crash, database outage, restart and stop were exercised on Linux with stand-ins for Get-CimInstance and Start-Process. firewall, doctor, autostart, setup.ps1 and Windows PowerShell 5.1 were not run.
- Physical multi-computer LAN test: not run. Use `python3 e2e/lan.py http://<host-ip>:8000` from a second computer, then check by hand.
- Screenshots: all 57 viewed and three inventory rows corrected. No side-by-side visual comparison; checklist.md is unchanged.
- UI: fixed lost keyboard focus after context-menu and menu-bar actions (e2e/focus.py). No other UI changes.
- docs/guide.md covers server management, client access, backup and troubleshooting.

## Known limitations
- When an offline edit follows a shifted cell, the "two people edited the same cell" notice can appear even though only one person typed there.
- Filter column settings were not tested against cell shifting.
- Offline edits made across a cell shift performed before this update are not re-targeted.
- All browser scripts were rerun after the last change and passed.
- Added paint format (e2e/paint.py).
