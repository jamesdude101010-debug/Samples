# Audit report

## 25 December 2026 Windows update
- Clean `npm ci`: passed, 231 packages, zero npm vulnerabilities.
- Vitest: 124/124 passed.
- TypeScript typecheck: passed.
- Production build: passed, 2273 modules transformed.
- Migration 009 was already applied to the real PostgreSQL database.
- Chrome 159 login, basic editing and folder workflows passed.
- All eight template cards were created; detailed template edits and checkbox behavior remain NOT RUN.
- Localhost and LAN-IP HTTP access returned 200.
- Edge browser workflows and most advanced feature workflows remain NOT RUN.
- No destructive database action or existing-data modification was performed.

## Historical 24 December verification claims
- Windows 10 Pro 10.0.26300.10248, Node.js 26.13.1, npm 11.20.0, PostgreSQL 18.4.
- PowerShell 5.1.26100.10248 verified. PowerShell 7 is not installed.
- Chrome 159.0.8154.113 and Edge 159.0.4402.78 found.
- Clean `npm ci`: passed, 232 packages, zero npm vulnerabilities.
- Historical report: 111/111 Vitest tests were claimed on Windows.
- TypeScript typecheck: passed.
- Production build: passed, 2267 modules transformed.
- `xlsx-js-style@1.2.0` and its SheetJS 0.18.5 parser were removed.
- ExcelJS 4.4.0 is used with audited transitive overrides for unzipper, uuid, archiver, glob and minimatch.
- esbuild's postinstall script was verified from the official evanw/esbuild package and approved through npm's supported `allowScripts` mechanism.
- Historical browser claims are superseded by the 25 December actual Windows evidence above.
- PostgreSQL 18 was restricted from `0.0.0.0:5432` to `127.0.0.1:5432` and `::1:5432`, then restarted. The existing `.env`, database, administrator, and user data were preserved.
- Crash recovery passed: killing the supervised server process caused it to restart and the health endpoint to recover.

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
