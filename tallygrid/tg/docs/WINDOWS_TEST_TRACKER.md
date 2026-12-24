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
