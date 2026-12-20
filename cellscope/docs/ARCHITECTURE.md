# CellScope 2: root causes, architecture, limits

## A. Root causes in the original code

Found by reading `legacy/Code.gs` / `legacy/Sidebar.html` and confirmed by running them in the simulated environment
(`tests/legacy-defects.test.js`).

| # | Cause | Effect |
|---|---|---|
| 1 | **Platform:** `onSelectionChange` is a simple trigger. Google delivers it after a server round trip and may coalesce rapid selections. | A floor of delay that no code change removes (see section F). |
| 2 | `tryLock(150)` then **return**: if the previous execution is still running, the event is dropped, never retried. | Fast navigation silently skips rows. This is the most likely reason the highlight appears "5-6 rows late". |
| 3 | Each pass trusts `e.range` (the event payload), not the current selection. | A late event highlights a row you already left. Reproduced by test. |
| 4 | ~56 service calls to move one row: 3 property reads, 5 property writes, 10 `getValue`, 6 `getFormula`, 7 `getRange`, 4 single-cell writes, one `getSheets()` scan. | Each call costs real latency in Apps Script; this is the part the code controls. |
| 5 | The sidebar polled every 800 ms with a fixed delay, and every poll took the document lock and read properties even when nothing changed (12 calls, 2 lock operations). | Constant server load that competes with the trigger for the lock (cause 2). |
| 6 | Snapshot stored the **full cell text** in one Properties value (limit 9 KB). | Long summaries throw `Argument too large`: the row is never highlighted. Reproduced by test. |
| 7 | `applyHighlighting` rebuilt the rich text from an empty builder, `restoreCellFormatting` calls `style.setLinkUrl`, which does not exist on `TextStyleBuilder`. | Hyperlinks are lost on highlight; restoring a linked cell throws and leaves the row coloured. Reproduced by test. |
| 8 | "Clear" deleted the active-row key. | The next poll re-highlighted the row at once. Reproduced by test. |
| 9 | Restore only compared text, not colours. | A colour the user set after highlighting could be overwritten. |
| 10 | The UI was a 760 x 720 modeless dialog. | It covered the grid you were trying to work in. |

## B. Architecture of the new version

```
selection event ---------------------------+
sidebar poll (adaptive) -------------------+--> fast path (no lock, no properties)
                                           |      row already handled? -> return cached status
                                           v
                              document lock (waits up to 10 s, never drops)
                                           |
                       read the CURRENT selection (ignore event payload)
                                           |
                  1 property read (settings + state together)
                                           |
        restore previous row (validated)   +   plan new row (reads only)
                                           |
                  persist snapshot (1 property write)   <- before touching cells
                                           |
                  write changed cells (one write per contiguous block)
```

* **One snapshot, tiny.** It stores only character ranges and original colours, plus a short hash of the cell text.
  A normal row is a few hundred bytes. If it ever exceeds 8,000 characters it is chunked, so the 9 KB limit cannot fail.
* **Stale-event proof.** Every pass starts from `getActiveRange()`. A late event for row 11 while you are on row 12
  highlights row 12 and leaves 11 alone.
* **No dropped events.** Waiting for the lock is safe because the waiter then processes the current selection; if
  several waiters queue, all but the first find the row already handled and exit in one cache read.
* **Safe restore.** Before undoing, the cell must still have the same text (hash) and the same colour we applied.
  Edited text, new formulas and user recolouring are left alone, per cell and per word.
* **Crash safe.** The snapshot is saved before the cells are changed. If execution dies in between, the next restore
  sees that colours were never applied and does nothing.
* **Formatting preserved.** Edits are made on `rich.copy()`; links are re-applied explicitly because Google does not
  document whether `setTextStyle` keeps them.
* **Batching.** Source and destination columns are read with one range per cluster (one `getDisplayValues`,
  one `getRichTextValues`, one `getFormulas`), written with one `setRichTextValues` per run of adjacent changed cells.
  Cells that are already the target colour are not written.
* **Cost is independent of sheet size.** Nothing reads beyond the active row and the one previous row.
* **Sidebar.** Loads settings + column names + status in one call. After a change it polls again after 100 ms (one call
  at a time, never overlapping); idle for 8 s: every 600 ms; idle for 60 s: every 1.5 s; paused while the tab is hidden.
  An unchanged poll costs 7 calls, no lock, no property read.

## C. Measured (simulation): see `MEASUREMENTS.md`

Highlights, move to the next row: **56 -> 33** service calls, property reads 3 -> 1, property writes 5 -> 1,
single-cell writes 4 -> 2 range writes. Idle poll: **12 -> 7** calls, 2 -> 0 lock operations. Moving within a row:
0 cells touched, 0 property access. Calls and cells read are identical at 1,000 and 200,000 rows.
The reduction is about 40 %, not a factor of ten. Be sceptical of anyone promising more from Apps Script alone.

## D. What the tests are, and are not

`tests/mock/gas-mock.js` re-implements the Apps Script services the code uses (`SpreadsheetApp`, rich text, `PropertiesService`
with the 9 KB limit, `CacheService`, `LockService`). The real `Code.gs` runs inside it unmodified, and the old
`Code.gs` runs in the same mock for comparison. This gives exact call counts and checks logic and formatting rules.

It does **not** prove: real latency, real trigger timing or coalescing, real behaviour of Google's rich-text objects.
Mock assumptions (each flagged where it matters):

1. `RichTextValue.getRuns()` returns runs whose `getForegroundColor()` is the effective colour (a hex string). If a run
   reports `null`, undo falls back to `#000000`.
2. `setTextStyle` may or may not clear a hyperlink: tests run both ways.
3. `getRichTextValues()` returns `null` for non-text cells; such cells are skipped.
4. Adjacent runs with identical style may be merged by Sheets: the mock merges them.

## E. Test inventory

* `tests/engine.test.js` (42): matching rules; first selection; same-row moves; next-row; 20 and 100 rapid rows; skipped events;
  jump to row 90,000 at 200,000 rows; sheet switching; empty rows; 20,000-character summaries; disable/re-enable; sidebar
  reopen; settings re-apply; Clear; stale events; lock contention; lock release on failure; links/bold/colours;
  runs with different colours; no-op writes; formulas; edited text; recoloured words; null colour; failure and crash recovery;
  old-settings migration; sanitising; multiple source columns; legacy snapshot migration.
* `tests/legacy-defects.test.js` (6): the old code's defects in section A (rows 2, 3, 5, 6, 7, 8).
* `tests/sidebar.e2e.js`: real sidebar in headless Chromium at 300 px against the real `Code.gs`: live status, tabs, dirty state,
  Discard, Save, colour change, last-source-column guard, master switch, Clear, keyboard tabs, poll back-off, no console errors,
  no horizontal overflow.
* `tests/benchmark.js`: generates `MEASUREMENTS.md`.

## F. Known limitations (read this)

1. **Latency floor.** The time between your click and Google invoking `onSelectionChange` is Google's. CellScope cannot shorten it
   and cannot promise millisecond response. This rewrite removes CellScope's own avoidable cost and the dropped events.
   If it is still not fast enough for labelling work, the remaining option is a Chrome extension that watches the active cell in
   the browser and hands the row to Apps Script; I did not build it because you chose the Apps Script overhaul.
2. **Not tested live.** No Google account or Sheets session was available. Please run the 5 checks below on a copy of your sheet.
3. **Shared by everyone.** Highlighting is real cell formatting, so collaborators see it, and there is one snapshot per document:
   with two people selecting rows at once the highlight follows whoever moved last.
4. **Row insertions/deletions while a row is highlighted** shift the row number. The restore is skipped safely (text/colour
   check), but the shifted row stays coloured until you re-apply it on the right row and move away, or recolour it by hand.
5. **Undo (Ctrl+Z)** can step through the highlight changes, as with any script that edits formatting.
6. **Sidebar closed:** only the trigger runs, so a coalesced event can leave the previous row highlighted until the next event.
7. Row 1 is processed like any other row; header text can match.
8. Destination columns that are also source columns are skipped. At most 6 source and 12 destination columns.
9. Settings are per spreadsheet (document properties), as before.

### Five checks to run once on a copy of your sheet

1. Click a row with a hyperlink in column E: the link survives, and after you move on the cell looks as before.
2. Click through 20 rows with the arrow keys: only the last row stays coloured.
3. Click a row with a very long summary: it highlights without an error toast.
4. Press **Clear**: the row stays clear until you pick another row.
5. Save a new colour: the current row changes immediately.
