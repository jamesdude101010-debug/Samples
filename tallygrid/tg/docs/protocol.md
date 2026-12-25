# Operation protocol (as implemented)

This describes the code in `server/ops.ts` and `server/app.ts`. Anything not listed here does not exist.

## Transport
WebSocket `GET /api/documents/:id/live`, authenticated by the session cookie; the Origin header is checked.
Maximum message size 4 MB.

Client to server: an operation, or `{type:'presence', sel:{sheet,r,c,r2?,c2?}}`.

| Server message | Meaning |
|---|---|
| `snapshot` | all sheets, cells, settings, revision and your role; sent on connect and after structural changes |
| `op` | changed cells with revision; `replaced` and `deleted` report conflicts |
| `meta` | new settings of one sheet, or of the document when `sheet` is null |
| `ack` | the operation ID was already applied |
| `reject` | refused, with a reason; nothing changed |
| `presence` `role` `title` `comments` | other users, your role changed, renamed, comments changed |

Close codes: 4400 invalid message, 4403 no access, 1011 server error (the client retries), 1012 restart, sign-out or restore.

## Envelope
`{opId, clientId, baseRevision, type, ...}`. The actor always comes from the session.

## Operations
Cells, rows and columns are addressed by stable integer IDs; order is stored as runs in `sheets.layout`.

| type | fields | notes |
|---|---|---|
| `cells` | sheet, cells[{r,c,input?,style?,clear?}] | up to 5,000 cells, one revision; `clear` replaces the style |
| `undo` | target, redo? | your own `cells`, `sort`, `meta` or `doc.meta` operation |
| `axis.insert` | sheet, dim, before, count, after? | rewrites formulas |
| `axis.delete` | sheet, dim, ids (up to 5,000) | deleting rows shortens the sheet (`meta.trimmed`); rewrites formulas; shrinks merges, rules, charts, protections, names |
| `format` | sheet, range, set? or clear? | formats a range as one layer in `sheets.meta.fmt`; only existing cells are updated; can be undone |
| `meta` | sheet, patch | colW, rowH, hiddenR, hiddenC, merges, freeze, filter, cond, valid, bands, charts, protect, color, hidden |
| `doc.meta` | patch | names, locale, currency, timeZone (accepted; the client has no control for it) |
| `sort` | sheet, range, keys[{c,asc}] | performed by the server |
| `sheet.add` / `duplicate` / `move` / `rename` / `delete` | | duplicate names get a number; delete is soft |
| `cells.shift` | sheet, dim, del, range | moves cells and formula references; refused across merges or if data would fall off the sheet |
| `axis.move` | sheet, dim, ids (contiguous), before, after | references and ranges follow; refused if it would split a merge |
| `restore` | version | saves a "Before restore" version first |

Comments, sharing, rename, star, trash, versions, copy and notifications use HTTP under `/api`.
Administration uses `/api/admin/*` (administrator role only).

## Concurrency
Operations on one document are applied one at a time in arrival order, inside one transaction.
- Different cells both apply. Value and style keys of one cell merge independently.
- Same cell: the later value wins and the sender is told what it replaced.
- An edit to a deleted row or column is stored under its ID and reported; it is not shown.
- Formulas typed before someone else's row or column change are re-pointed by the server.
- Meta changes merge per entry for keyed maps (sizes, hidden, merges, names). Other settings
  (cond, valid, charts, filter, protect, bands) are replaced whole: the later writer wins.
- Overlapping merges are rejected.

## Delivery and recovery
One unacknowledged operation per client at a time. Pending operations are stored in IndexedDB, one record
each, and resent after reconnecting; the unique `op_id` makes a resend harmless. A change is acknowledged
only after the database commit.

Each restore sets a new server `epoch`, sent in every snapshot and stamped on each operation. The server
rejects an operation from an earlier epoch, so edits queued before a restore are not replayed. The sender is told.

## Undo
The history is per user and per document, kept in the browser's localStorage, so it survives a refresh
on that browser only. A cell is reversed only if it still holds exactly what you wrote. Row and column
insert and delete can be undone and redone while that sheet's row or column order (and any ranges the change
moved) is unchanged, and nothing has been typed into rows or columns that would disappear. Sheet operations
cannot be undone; use version history.

## Permissions
Enforced on the server inside the write transaction. Protected ranges bind everyone except the owner.
Data validation rules are applied by the client only; the server does not enforce them.

## Schema notes
The `rows` and `columns` tables from migration 001 are unused (IDs live in `sheets.layout`); they are left
in place. Migration 003 (from an earlier phase) drops and recreates `cells`. Migrations added now (005, 006)
only add tables and columns.
