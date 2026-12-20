# CellScope 2 (Google Apps Script)

Highlights company names and tickers of **the selected row only**, in the destination columns (default D and E),
and restores the previous row when you move on. This is a rewrite of the engine and a redesign of the UI of your
existing `Code.gs` + `Sidebar.html`. Your saved settings carry over.

## Files you install

| File | Where it goes |
|---|---|
| `Code.gs` | replaces the existing `Code.gs` |
| `Sidebar.html` | replaces the existing `Sidebar` HTML file (keep the name **Sidebar**) |
| `appsscript.json` | optional, see step 4 |

## Install (about 3 minutes)

1. Open your spreadsheet, then **Extensions > Apps Script**.
2. Open `Code.gs`, select all, paste the new `Code.gs`, save.
3. Open the HTML file named `Sidebar`, select all, paste the new `Sidebar.html`, save.
   (If it is missing: **+ > HTML**, name it `Sidebar`.)
4. Optional: **Project Settings > Show "appsscript.json" manifest file**, then paste the new `appsscript.json`.
   The manifest only pins the V8 runtime and the two narrow permissions CellScope needs. If your project already
   has a working manifest, you can leave it as it is.
5. Reload the spreadsheet tab (Ctrl+R / Cmd+R). A **CellScope** menu appears.
6. First time only: **CellScope > Open CellScope**, then approve the permission prompt.

If a row was left highlighted by the old version, the new version restores it automatically the first time it runs.

## Using it

* Click any cell. The row's matching words in D and E turn green (company) or blue (ticker).
* Move to another row: the old row is restored exactly, the new one is highlighted.
* Moving between cells of the same row does nothing (and costs almost nothing).
* **Live** tab: current row, matches, cells checked, last-pass timing. **Clear** removes the highlight until you pick a
  different row. **Re-apply** forces a fresh pass. The switch in the header pauses CellScope and restores the row.
* **Settings** tab: company and ticker source columns (several allowed), phrase length 1-3, colours, destination
  columns, capitalisation and whole-word options. Press **Save**; the active row updates immediately.

Keep the sidebar open for the fastest response (it adds a safety-net poll, see `docs/ARCHITECTURE.md`). With the sidebar
closed, CellScope relies on Google's `onSelectionChange` trigger alone.

## Matching rules

* Same row only. Source cells are never highlighted with their own text.
* Company: prefix phrases of the name, e.g. `Regex Pharma Inc.` at length 3 searches `Regex`, `Regex Pharma`, `Regex Pharma Inc`.
* Ticker: exact symbol; `BRK.B`, `ticker:IFCZF`, `company=WMT`, `(Walmart)` all work. `ROKU` is never highlighted for `WMT`.
* Whole words by default (`CAT` does not match `CATCH`). Punctuation between words is flexible (`Technologies, Inc.` = `Technologies Inc`).
* Longest match wins; on equal length the ticker colour wins.

## Tests

```
npm test               # 48 tests: engine + documented defects of the old code (simulated environment)
npm run test:sidebar   # real Sidebar.html in headless Chromium, wired to the real Code.gs
npm run benchmark      # regenerates docs/MEASUREMENTS.md (old vs new)
```

All of this runs in a **simulation** of the Apps Script services. See `docs/ARCHITECTURE.md` for exactly what that does
and does not prove.

## Folder map

```
Code.gs, Sidebar.html, appsscript.json   <- the product
legacy/                                  <- your original files, untouched, used as the measurement baseline
tests/                                   <- mock services, test suites, benchmark
docs/                                    <- ARCHITECTURE.md, MEASUREMENTS.md, screenshots
```
