# Feature checklist

Statuses: **Not started**, **In progress**, **Implemented** (built, not exercised by a test),
**Tested** (automated unit or API test), **Verified** (exercised in a real browser with assertions).

Evidence keys: `F` e2e/features.py, `L` e2e/lan.py, `V` e2e/live.py, `T` e2e/two_users.py, `U` vitest (server/, shared/).
Last run 2026-12-24:
- Windows Vitest: 111/111 passed.
- Clean `npm ci`: passed, zero npm vulnerabilities.
- Typecheck and production build: passed.
- Existing browser scripts were run safely against a disposable PostgreSQL database; 27/27 feature checks passed.
- One-PC LAN simulation passed with two isolated browser sessions. Physical second-computer LAN testing is outside the requested scope.

## Accounts and administration
| Feature | Status | Evidence / gaps |
|---|---|---|
| Administrator can close and reopen registration | Verified | e2e/restore.py. While closed, nobody can be added: there is no administrator "create user" yet |
| Administrator creates a user (one-hour set-password link) | Verified | e2e/admin_undo.py, one Linux machine |
| Register, login | Verified | L, T |
| Logout, password reset (link issued by administrator or server log) | Tested | U; no mail server |
| Display name, account deletion | Implemented | |
| Administrator account from .env | Tested | U |
| Admin: users, disable, roles, sessions, reset link, audit log | Tested | U (API); screens viewed, buttons not clicked in a browser test |
| Admin: connected users, LAN address | Implemented | screen viewed |
| Backup, restore, download | Tested | U, and a restore on real PostgreSQL by script; restore button not browser-tested |
| Accessibility settings | Not started | labels and keyboard use exist; no screen-reader audit |

## Documents and sharing
| Feature | Status | Evidence / gaps |
|---|---|---|
| Create, open, share, owner/editor/viewer | Verified | T, V, L |
| Commenter role | Tested | U |
| Document rename | Tested | U |
| Immediate revocation, also after refresh | Verified | V, L |
| Ownership transfer, permanent delete | Tested | U |
| Make a copy, star, bin, restore | Verified | F |
| Home search, sort, filters, grid/list, date groups | Implemented | |
| Templates (built in) | Implemented | unit tested, not browser tested |
| Folders (private, one level) | Implemented | tested with PGlite, not browser tested |
| Link sharing, email invitations | Not started | |

## Collaboration and persistence
| Feature | Status | Evidence / gaps |
|---|---|---|
| Live edits, presence, remote cursor | Verified | L, V |
| Same-cell conflict reported | Verified | L, V |
| Selection, remote cursor and presence | Verified | L, V; remote range highlight not asserted |
| Edits queued before a restore are rejected | Verified | server/restore.test.ts, e2e/restore.py |
| Duplicate delivery ignored | Tested | U |
| Data from the Phase 3 database kept after upgrade | Tested | database seeded by the original server, opened by this one: cells, sheets and revision identical (4 cells, 2 sheets) |
| Offline queue, reconnect, server restart | Verified | L, V |
| Undo/redo of your own changes | Verified | F, V, U; also row/column insert and delete (server/structure.test.ts; rows in e2e/admin_undo.py, columns not tested); not sheet operations |
| Remote edit within 300 ms | Verified on one machine | e2e/latency.py: median 24 ms, p95 32 ms, max 59 ms, 40 edits. Real network delay not measured |
| 100,000 rows | Verified on one machine | e2e/perf.py, 500,000 cells: opens in 2.6 s, jump to last row 40 ms, scroll 16 ms/frame, save 73 ms median. Snapshot compression: 54.4 MB to 2.7 MB on the wire (e2e/wire.mjs, repetitive test data); perf.py open time now 2.9 s on localhost. Not measured over Wi-Fi |

## Grid
| Feature | Status | Evidence / gaps |
|---|---|---|
| Find and replace | Verified | F |
| Paste special: values, transposed | Verified | F |
| Row resize, autofit, hide rows | Implemented | |
| Edit, select, keyboard, copy/paste, cut | Verified | F, V |
| Insert/delete rows and columns, formulas follow | Verified | F (columns), V (row insert), U (row delete) |
| Column resize, fill handle, hide columns, freeze, merge | Verified | F |
| Sheets: add, rename, duplicate, delete | Verified | F |
| Sheets: move, colour, hide | Implemented | |
| Sheet grouping | Not started | |
| Bold, italic, fill, size, wrap, borders, currency, number | Verified | F, V |
| Other formats, fonts, rotation, alignment, text colour | Implemented | |
| Gridlines, formulae view, formula bar toggle | Verified | F |
| Context menus, menu search | Verified | F |
| Move rows/columns (header right-click or Edit > Move), with undo | Verified | server/move.test.ts, e2e/move.py, one Linux machine. No drag to move |
| Insert/delete cells with shift (Insert > Cells, Edit > Delete), with undo | Verified | server/shift.test.ts, e2e/move.py, one Linux machine. Refused across merges; conditional formats, validation and comments stay at their address |
| Drag-move ranges | Implemented | unit tested, mouse drag not browser tested; limits in FEATURE_PROGRESS.md |
| Sheet grouping | Not started | |
| Paint format (single use, mouse) | Verified | e2e/paint.py, one Linux machine. No double-click lock |
| Custom number formats | Verified | Chrome custom-format workflow, unit tests, XLSX round trip and reload persistence |

## Formulas and data
| Feature | Status | Evidence / gaps |
|---|---|---|
| About 170 functions, references, cross-sheet, arrays, errors, cycles, no eval | Tested | U (shared/formula.test.ts); not every function has its own case; differences from Google Sheets are possible |
| Autocomplete, named ranges | Verified | F |
| Recalculation | In progress | lazy with dependency priming; no incremental dependency graph; no manual mode |
| Sort (single and multi), filter by values and condition | Verified | F, U; browser test covers ascending |
| Filter by colour | Implemented | |
| Sort and filter by colour | Implemented | unit tested (sort by fill), not browser tested |
| Filter views (shared) | Implemented | browser checked on Linux |
| Slicers | Not started | |
| Validation list and tick box; conditional format; alternating colours | Verified | F; validation is not enforced by the server |
| Colour scale | Implemented | |
| Remove duplicates, trim, split text | Verified | F |
| Protected ranges | Tested | U (server enforcement), F (create) |
| Pivot tables (basic) | Implemented | unit tested, not browser tested |
| Column stats, named functions, data connectors | Not started | |

## Charts, comments, versions, files
| Feature | Status | Evidence / gaps |
|---|---|---|
| Column, bar, line, pie: insert, edit, delete, persist | Verified | F (line); no axis or series options |
| Chart move and resize | Implemented | drag |
| Charts update when data changes | Implemented | |
| Comments: add, reply, resolve | Verified | F, U |
| Comment edit/delete/reopen, mentions, notifications | Tested | U; interface not browser-tested |
| Versions: named, preview, restore | Verified | F |
| Automatic versions (at most one per 10 minutes), author, time | Tested | U |
| Version comparison and change highlighting | Implemented | highlight only |
| CSV import; CSV, TSV, HTML, XLSX export; XLSX re-import | Verified | F, L |
| XLSX formatting fidelity | Implemented | charts, rules and validation are not carried |
| Print | Verified | F checks the printable page; paper output not checked |
| PDF | Implemented | through the browser's print dialog |
| ODS, print preview options, images, drawings, emoji, smart chips | Not started | |
| Extensions, scripts, spelling, forms, AI features | Not started | |

## LAN deployment
| Requirement | Status | Evidence / gaps |
|---|---|---|
| One process serves app and WebSocket on 0.0.0.0, configurable port | Verified | L via non-loopback address |
| Works over plain HTTP with an IP address | Verified | L (insecure-context browser) |
| No requests outside the server | Verified | L; fonts are bundled |
| Database not exposed | Implemented | setup.ps1 sets listen_addresses=localhost; not run on Windows. Redis is not used |
| Windows setup, start, stop, restart, address, firewall, autostart | Implemented | PowerShell syntax check only. **Never run on Windows** |
| Acceptance test with two or more computers on Wi-Fi | Not started | needs your hardware; steps in README |
| HTTPS | Implemented | TLS_CERT/TLS_KEY; not tested |

## Design and interface
| Requirement | Status | Evidence / gaps |
|---|---|---|
| Tallygrid colours, IBM Plex Sans, Lucide icons | Implemented | checked by eye in docs/screens |
| File, Edit, View, Insert, Format, Data, Help menus | Verified | F; per-item status in screenshot-inventory.md |
| Tools, Extensions menus | Not started | not shown, so no inactive items |
| No eval for formulas | Tested | own parser in shared/formula.ts |

## Known limitations
- Sheet add, delete, rename and reorder can be undone (unit tested, not browser tested).
- Data validation is applied by the client only.
- Edits still queued in a browser can be re-applied after a backup restore.
- Every open sends the whole spreadsheet; automatic versions copy the whole document.
- Open registration: anyone who can reach the server can create an account (they see no documents until shared).
- Over plain HTTP, passwords and data can be read by someone intercepting your network. Use a trusted, password-protected network or set up TLS.
- Backup and restore load the whole database into memory.
- Backups are not encrypted and contain password hashes. Copy them to another drive.
- The server is a single process; presence is held in memory.
- `npm audit` reports issues in packages pulled in by exceljs. The affected unzip code is server-side; this app uses exceljs only in the browser.

Update: custom number patterns are **Implemented** (unit tested; not browser tested). Date patterns are not supported.
| Pictures | Implemented | unit tested, not browser tested |
| Row/column groups, drawing, pre-built tables, emoji | Implemented | browser checked on Linux |

## Windows 25 December 2026 update
- Windows 10 build 26300, Node.js 26.13.1, npm 11.20.0, PostgreSQL 18.4.
- Chrome 159.0.8154.113: registration/login, spreadsheet creation/editing and all eight template card creations passed.
- Folders: create, rename, move, open and delete passed. Folder deletion kept spreadsheets.
- Edge 159.0.4402.78 is installed but was not browser-tested.
- Vitest 124/124, typecheck, build and npm audit passed.
- Two-session collaboration, XLSX, charts, pivots, images, drawings, Data Tools, sorting, filter views, grouping and drag-move remain NOT RUN on Windows.
