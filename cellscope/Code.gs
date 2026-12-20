/**
 * CellScope 2 - selection-driven text highlighting for Google Sheets.
 *
 * Highlights the matching words (company names, tickers) of ONLY the selected row by changing
 * their foreground colour, and puts the previous row back exactly as it was.
 *
 * Design rules (see docs/ARCHITECTURE.md for the reasoning and the measurements):
 *  1. Work per selection is independent of sheet size: one row is read, at most one row is restored.
 *  2. Every pass starts from the CURRENT selection, never from the event's payload, so late or
 *     out-of-order events can never highlight an old row.
 *  3. Exactly one snapshot exists. It stores only what is needed to undo our colour changes
 *     (character ranges + original colour), not the cell text, so it stays tiny.
 *  4. Reads and writes are batched: one range read per column cluster, one write per contiguous
 *     block of changed cells, one property read and one property write per pass.
 *  5. The snapshot is persisted BEFORE the cells are changed, and every undo is validated against
 *     the cell's current text and colours, so a crash or a user edit can never cause a wrong restore.
 *  6. Hyperlinks, bold, italic, size, family and every other attribute are preserved by editing a
 *     copy of the existing rich text instead of rebuilding it.
 *
 * Known platform limit: Apps Script delivers onSelectionChange with a server round-trip delay and
 * may coalesce rapid selections. CellScope minimises its own cost; it cannot make the platform
 * deliver events faster. The open sidebar adds an adaptive poll as a safety net.
 */

// ---------------------------------------------------------------------------------------------
// Constants
// ---------------------------------------------------------------------------------------------

var SETTINGS_KEY = 'CELLSCOPE_SETTINGS'; // unchanged: settings saved by older versions keep working
var LEGACY_SNAPSHOT_KEY = 'CELLSCOPE_SNAPSHOT';
var LEGACY_ACTIVE_KEY = 'CELLSCOPE_ACTIVE_ROW';
var LEGACY_STATUS_KEY = 'CELLSCOPE_STATUS';
var STATE_KEY = 'CS_STATE';
var CACHE_KEY = 'cs_active';
var CACHE_TTL_SECONDS = 600;
var STATE_CHUNK_SIZE = 8000; // Properties values are limited to 9 KB
var LOCK_WAIT_MS = 10000;
var ERROR_RETRY_MS = 4000;
var MAX_COLUMN_GAP = 3; // columns between needed columns that are still read in the same range
var MAX_SOURCE_COLS = 6;
var MAX_DEST_COLS = 12;
var MAX_COLUMN_INDEX = 18278; // ZZZ
var DEFAULT_TEXT_COLOR = '#000000';
var STATE_VERSION = 2;

var DEFAULT_SETTINGS = {
  enabled: true,
  companyCols: ['B'],
  tickerCols: ['C'],
  sourceCols: ['B', 'C'], // derived: [first company column, first ticker column]; kept for older sidebars
  destCols: ['D', 'E'],
  companyPhraseLen: 3,
  tickerPhraseLen: 1,
  companyColor: '#16803C',
  tickerColor: '#2563EB',
  caseInsensitive: true,
  wholeWord: true
};

// ---------------------------------------------------------------------------------------------
// Menu and UI
// ---------------------------------------------------------------------------------------------

function onOpen() {
  SpreadsheetApp.getUi()
    .createMenu('CellScope')
    .addItem('Open CellScope', 'showSettingsDialog')
    .addSeparator()
    .addItem('Clear highlighting', 'clearAllHighlighting')
    .addItem('Re-apply to active row', 'reapplyActiveRow')
    .addToUi();
}

function onInstall() {
  onOpen();
}

/** Name kept from earlier versions. Opens the sidebar (it no longer covers the grid). */
function showSettingsDialog() {
  var html = HtmlService.createHtmlOutputFromFile('Sidebar').setTitle('CellScope');
  SpreadsheetApp.getUi().showSidebar(html);
}

// ---------------------------------------------------------------------------------------------
// Entry points
// ---------------------------------------------------------------------------------------------

/** Simple trigger. Must never throw. */
function onSelectionChange(e) {
  try {
    handleSelection_(e, false);
  } catch (err) {
    // swallowed on purpose: a trigger failure must not disturb editing
  }
}

/**
 * Process the current selection.
 *  - Fast path (no lock, no property read): the event's row is already the handled row.
 *  - Otherwise wait for the document lock, then process whatever the selection is NOW.
 * Returns the status object, or null if the lock could not be obtained.
 */
function handleSelection_(e, force) {
  var cache = CacheService.getDocumentCache();
  var hint = null;

  if (!force) {
    var ss0 = SpreadsheetApp.getActiveSpreadsheet();
    var r0 = e && e.range ? e.range : ss0.getActiveRange();
    if (!r0) return null;
    hint = r0.getSheet().getSheetId() + ':' + r0.getRow();
    var cached = parseCache_(cache.get(CACHE_KEY));
    if (cached && cached.k === hint) return cached.s;
  }

  var lock = LockService.getDocumentLock();
  if (!lock.tryLock(LOCK_WAIT_MS)) return null;
  try {
    return runPass_(!!force, cache);
  } finally {
    lock.releaseLock();
  }
}

function parseCache_(raw) {
  if (!raw) return null;
  try {
    var o = JSON.parse(raw);
    return o && typeof o.k === 'string' ? o : null;
  } catch (err) {
    return null;
  }
}

function putCache_(cache, key, status) {
  try {
    cache.put(CACHE_KEY, JSON.stringify({ k: key, s: status }), CACHE_TTL_SECONDS);
  } catch (err) { /* cache is an optimisation only */ }
}

// ---------------------------------------------------------------------------------------------
// The pass
// ---------------------------------------------------------------------------------------------

function runPass_(force, cache) {
  var t0 = Date.now();
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var range = ss.getActiveRange();
  if (!range) return null;

  var sheet = range.getSheet();
  var sid = sheet.getSheetId();
  var row = range.getRow();
  var key = sid + ':' + row;

  var props = PropertiesService.getDocumentProperties();
  var all = props.getProperties();
  var state = readState_(all);
  var settings = settingsFromProps_(all);

  if (all[LEGACY_SNAPSHOT_KEY]) migrateLegacy_(ss, props, all);

  if (!force && state && state.key === key) {
    putCache_(cache, key, state.status);
    return state.status;
  }
  if (!force && state && state.err && state.err.key === key && t0 - state.err.at < ERROR_RETRY_MS) {
    return state.status;
  }

  // From here on the cache must not claim anything until the pass has finished.
  try { cache.remove(CACHE_KEY); } catch (err) { /* ignore */ }

  var sheetName = sheet.getName();
  var newState;
  var changes = [];
  var status;

  try {
    restoreFromState_(ss, state);

    if (!settings.enabled) {
      status = makeStatus_(row, sheetName, false, 'disabled', 0, 0, Date.now() - t0);
      newState = makeState_(key, sid, sheetName, row, {}, status);
    } else {
      var plan = planRow_(sheet, row, settings);
      var cells = {};
      Object.keys(plan.cells).forEach(function (col) {
        cells[col] = { h: plan.cells[col].h, f: plan.cells[col].f };
        changes.push({ col: col, rich: plan.cells[col].rich });
      });
      status = makeStatus_(row, sheetName, true, plan.state, plan.matchCount, plan.cellsProcessed, Date.now() - t0);
      newState = makeState_(key, sid, sheetName, row, cells, status);
    }

    // Persist the undo information first, then touch the cells.
    writeState_(props, newState);
    writeCells_(sheet, row, changes);
  } catch (err) {
    return failPass_(ss, props, state, key, row, sheetName, err, t0);
  }

  var live = JSON.parse(JSON.stringify(status));
  live.ms = Date.now() - t0; // includes the highlight write; the stored copy stops at the state write
  putCache_(cache, key, live);
  return live;
}

function failPass_(ss, props, state, key, row, sheetName, err, t0) {
  var message = String(err && err.message ? err.message : err);
  var status = makeStatus_(row, sheetName, true, 'error', 0, 0, Date.now() - t0);
  status.error = message;
  var firstTime = !(state && state.err && state.err.key === key);
  try {
    var kept = state ? JSON.parse(JSON.stringify(state)) : makeState_(null, 0, '', 0, {}, status);
    kept.status = status;
    kept.err = { key: key, at: Date.now() };
    writeState_(props, kept);
  } catch (ignored) { /* best effort */ }
  if (firstTime) {
    try { ss.toast('CellScope: ' + message, 'CellScope', 4); } catch (ignored2) { /* best effort */ }
  }
  return status;
}

function makeStatus_(row, sheetName, enabled, stateName, matchCount, cellsProcessed, ms) {
  return {
    row: row,
    sheetName: sheetName,
    enabled: enabled,
    state: stateName, // highlighted | no-matches | no-source | no-destinations | disabled | cleared | error
    matchCount: matchCount || 0,
    cellsProcessed: cellsProcessed || 0,
    ms: ms || 0,
    at: Date.now()
  };
}

function makeState_(key, sid, sheetName, row, cells, status) {
  return { v: STATE_VERSION, key: key, sid: sid, sname: sheetName, row: row, cells: cells, status: status };
}

// ---------------------------------------------------------------------------------------------
// Planning a row (reads only)
// ---------------------------------------------------------------------------------------------

function planRow_(sheet, row, settings) {
  var companyCols = settings.companyCols;
  var tickerCols = settings.tickerCols;
  var destCols = settings.destCols.filter(function (c) {
    return companyCols.indexOf(c) < 0 && tickerCols.indexOf(c) < 0; // never highlight a source cell with itself
  });

  var plan = { cells: {}, matchCount: 0, cellsProcessed: 0, state: 'no-matches' };
  if (!destCols.length) { plan.state = 'no-destinations'; return plan; }

  var want = { display: {}, rich: {}, formulas: {} };
  var needed = [];
  function need(col, display, rich, formulas) {
    if (needed.indexOf(col) < 0) needed.push(col);
    if (display) want.display[col] = true;
    if (rich) want.rich[col] = true;
    if (formulas) want.formulas[col] = true;
  }
  companyCols.forEach(function (c) { need(c, true, false, false); });
  tickerCols.forEach(function (c) { need(c, true, false, false); });
  destCols.forEach(function (c) { need(c, false, true, true); });

  var data = readCells_(sheet, row, needed, want);

  var companyPhrases = [];
  companyCols.forEach(function (c) {
    companyPhrases = companyPhrases.concat(prefixPhrases_(sourceWords_(data[c] && data[c].display), settings.companyPhraseLen));
  });
  var tickerPhrases = [];
  tickerCols.forEach(function (c) {
    tickerPhrases = tickerPhrases.concat(prefixPhrases_(sourceWords_(data[c] && data[c].display), settings.tickerPhraseLen));
  });

  if (!companyPhrases.length && !tickerPhrases.length) { plan.state = 'no-source'; return plan; }

  var matchers = [];
  var tm = buildMatcher_(tickerPhrases, settings);
  if (tm) matchers.push({ re: tm, color: settings.tickerColor, priority: 0 });
  var cm = buildMatcher_(companyPhrases, settings);
  if (cm) matchers.push({ re: cm, color: settings.companyColor, priority: 1 });

  destCols.forEach(function (col) {
    var cell = data[col];
    if (!cell || !cell.rich || cell.formula) return; // empty, non-text and formula cells are never touched
    var text = cell.rich.getText();
    if (!text) return;
    plan.cellsProcessed++;
    var matches = findMatches(text, matchers);
    if (!matches.length) return;
    plan.matchCount += matches.length;
    var hl = highlightPlan_(cell.rich, matches);
    if (hl) plan.cells[col] = { h: hash_(text), f: hl.frags, rich: hl.rich };
  });

  if (plan.matchCount > 0) plan.state = 'highlighted';
  return plan;
}

// ---------------------------------------------------------------------------------------------
// Matching
// ---------------------------------------------------------------------------------------------

var UNICODE_RE_OK = (function () {
  try { new RegExp('\\p{L}', 'u'); return true; } catch (err) { return false; }
})();
var WORD_CLASS = UNICODE_RE_OK ? '\\p{L}\\p{N}' : 'A-Za-z0-9\\u00C0-\\u024F\\u0370-\\u03FF\\u0400-\\u04FF';
var RE_FLAGS = UNICODE_RE_OK ? 'u' : '';
var EDGE_RE = new RegExp('^[^' + WORD_CLASS + ']+|[^' + WORD_CLASS + ']+$', 'g' + RE_FLAGS);
// Between the words of a phrase: 1-4 characters of whitespace/punctuation ("Technologies, Inc." == "Technologies Inc").
var PHRASE_GAP = '[^' + WORD_CLASS + ']{1,4}';
var LOOKBEHIND = '(?<![' + WORD_CLASS + '_])';
var LOOKAHEAD = '(?![' + WORD_CLASS + '_])';

/** Whitespace-separated words with leading/trailing punctuation removed. "BRK.B" and "AT&T" stay intact. */
function sourceWords_(text) {
  var s = String(text == null ? '' : text).trim();
  if (!s) return [];
  var out = [];
  s.split(/\s+/).forEach(function (w) {
    var core = w.replace(EDGE_RE, '');
    if (core) out.push(core);
  });
  return out;
}

/** Prefix phrases only: "Regex Pharma Inc" -> [Regex], [Regex Pharma], [Regex Pharma Inc]. */
function prefixPhrases_(words, maxLen) {
  var out = [];
  var limit = Math.min(clampInteger(maxLen, 1, 3, 3), words.length);
  for (var i = 1; i <= limit; i++) out.push(words.slice(0, i));
  return out;
}

function generatePrefixPhrases(value, maxLen) {
  return prefixPhrases_(sourceWords_(value), maxLen).map(function (p) { return p.join(' '); });
}

function escapeRegex_(s) {
  return s.replace(/[.*+?^${}()|[\]\\\/]/g, '\\$&');
}

/** One compiled regex per category and row: longest phrase first, whole-word guards optional. */
function buildMatcher_(phrases, settings) {
  if (!phrases.length) return null;
  var seen = {};
  var list = [];
  phrases.forEach(function (words) {
    var k = words.join(' ');
    if (settings.caseInsensitive) k = k.toLowerCase();
    if (!seen[k]) { seen[k] = true; list.push({ k: k, words: words }); }
  });
  list.sort(function (a, b) { return b.k.length - a.k.length; });
  var alternatives = list.map(function (p) { return p.words.map(escapeRegex_).join(PHRASE_GAP); });
  var body = '(?:' + alternatives.join('|') + ')';
  if (settings.wholeWord) body = LOOKBEHIND + body + LOOKAHEAD;
  return new RegExp(body, 'g' + RE_FLAGS + (settings.caseInsensitive ? 'i' : ''));
}

/**
 * matchers: [{re, color, priority}]. Longest span wins; ties go to the lower priority number
 * (ticker before company), then to the earlier position. Result is sorted and non-overlapping.
 */
function findMatches(text, matchers) {
  var candidates = [];
  matchers.forEach(function (m) {
    m.re.lastIndex = 0;
    var hit;
    while ((hit = m.re.exec(text)) !== null) {
      if (hit[0].length === 0) { m.re.lastIndex++; continue; }
      candidates.push({ start: hit.index, end: hit.index + hit[0].length, color: m.color, priority: m.priority });
    }
  });
  if (candidates.length < 2) return candidates;
  candidates.sort(function (a, b) {
    return (b.end - b.start) - (a.end - a.start) || a.priority - b.priority || a.start - b.start;
  });
  var taken = [];
  var kept = [];
  candidates.forEach(function (c) {
    for (var i = 0; i < taken.length; i++) {
      if (c.start < taken[i].end && c.end > taken[i].start) return;
    }
    taken.push(c);
    kept.push(c);
  });
  kept.sort(function (a, b) { return a.start - b.start; });
  return kept;
}

// ---------------------------------------------------------------------------------------------
// Rich text: highlight and undo (links and every other attribute are preserved)
// ---------------------------------------------------------------------------------------------

function normColor_(c) {
  return c ? String(c).toLowerCase() : null;
}

function extractRuns_(rich) {
  return rich.getRuns().map(function (run) {
    var st = run.getTextStyle();
    return { s: run.getStartIndex(), e: run.getEndIndex(), st: st, fg: normColor_(st.getForegroundColor()), link: run.getLinkUrl() };
  });
}

function applyStyle_(builder, run, a, b, color) {
  builder.setTextStyle(a, b, run.st.copy().setForegroundColor(color).build());
  // Whether setTextStyle keeps a hyperlink is not documented, so it is always restored explicitly.
  if (run.link) builder.setLinkUrl(a, b, run.link);
}

/**
 * Returns {rich, frags} or null when nothing needs to change.
 * frags: [[start, end, originalColourOrNull, appliedColour], ...] - exactly what undo needs.
 */
function highlightPlan_(rich, matches) {
  var runs = extractRuns_(rich);
  var builder = rich.copy();
  var frags = [];
  matches.forEach(function (m) {
    var target = normColor_(m.color);
    runs.forEach(function (run) {
      var a = Math.max(m.start, run.s);
      var b = Math.min(m.end, run.e);
      if (a >= b) return;
      if (run.fg === target) return; // already that colour: no write, nothing to undo
      applyStyle_(builder, run, a, b, target);
      var last = frags[frags.length - 1];
      if (last && last[1] === a && last[2] === run.fg && last[3] === target) last[1] = b;
      else frags.push([a, b, run.fg, target]);
    });
  });
  if (!frags.length) return null;
  return { rich: builder.build(), frags: frags };
}

/** Undo only the fragments whose colour is still the one we applied. Returns a RichTextValue or null. */
function revertPlan_(rich, frags, textLength) {
  var runs = extractRuns_(rich);
  var builder = rich.copy();
  var changed = false;
  frags.forEach(function (f) {
    if (!(f[0] >= 0 && f[1] <= textLength && f[0] < f[1])) return;
    runs.forEach(function (run) {
      var a = Math.max(f[0], run.s);
      var b = Math.min(f[1], run.e);
      if (a >= b) return;
      if (run.fg !== f[3]) return; // the user recoloured it since: leave their formatting alone
      applyStyle_(builder, run, a, b, f[2] || DEFAULT_TEXT_COLOR);
      changed = true;
    });
  });
  return changed ? builder.build() : null;
}

// ---------------------------------------------------------------------------------------------
// Restoring the one highlighted row
// ---------------------------------------------------------------------------------------------

/** Undo the highlight recorded in `state`. Never overwrites edited text, formulas or user colours. */
function restoreFromState_(ss, state) {
  if (!state || !state.cells) return 0;
  var cols = Object.keys(state.cells);
  if (!cols.length) return 0;
  var sheet = findSheet_(ss, state.sid, state.sname);
  if (!sheet) return 0; // the sheet was deleted: nothing left to restore

  var want = { display: {}, rich: {}, formulas: {} };
  cols.forEach(function (c) { want.rich[c] = true; want.formulas[c] = true; });
  var data = readCells_(sheet, state.row, cols, want);

  var changes = [];
  cols.forEach(function (col) {
    var cell = data[col];
    var saved = state.cells[col];
    if (!cell || !cell.rich || cell.formula) return;
    var text = cell.rich.getText();
    if (hash_(text) !== saved.h) return; // text changed since the snapshot
    var rich = revertPlan_(cell.rich, saved.f, text.length);
    if (rich) changes.push({ col: col, rich: rich });
  });
  writeCells_(sheet, state.row, changes);
  return changes.length;
}

function findSheet_(ss, sid, name) {
  if (name) {
    var byName = ss.getSheetByName(name);
    if (byName && byName.getSheetId() === sid) return byName;
  }
  var sheets = ss.getSheets();
  for (var i = 0; i < sheets.length; i++) {
    if (sheets[i].getSheetId() === sid) return sheets[i];
  }
  return null;
}

/** Restores a row that a pre-2.0 version left highlighted, then forgets the old keys. */
function migrateLegacy_(ss, props, all) {
  try {
    var snap = JSON.parse(all[LEGACY_SNAPSHOT_KEY]);
    var sheet = findSheet_(ss, snap.sheetId, null);
    if (sheet && snap.cells) {
      Object.keys(snap.cells).forEach(function (letter) {
        var data = snap.cells[letter];
        var cell = sheet.getRange(snap.row, colToIndex(letter));
        if (cell.getFormula()) return;
        var rich = cell.getRichTextValue();
        if (!rich || rich.getText() !== data.text) return;
        var builder = rich.copy();
        var runs = extractRuns_(rich);
        var changed = false;
        data.runs.forEach(function (orig) {
          if (!orig.foregroundColor) return;
          runs.forEach(function (cur) {
            var a = Math.max(orig.startOffset, cur.s);
            var b = Math.min(orig.endOffset, cur.e);
            if (a < b && cur.fg !== normColor_(orig.foregroundColor)) {
              applyStyle_(builder, cur, a, b, normColor_(orig.foregroundColor));
              changed = true;
            }
          });
        });
        if (changed) cell.setRichTextValue(builder.build());
      });
    }
  } catch (err) { /* a corrupt legacy snapshot is simply dropped */ }
  [LEGACY_SNAPSHOT_KEY, LEGACY_ACTIVE_KEY, LEGACY_STATUS_KEY].forEach(function (k) {
    if (all[k] != null) props.deleteProperty(k);
  });
}

// ---------------------------------------------------------------------------------------------
// Batched cell I/O
// ---------------------------------------------------------------------------------------------

/**
 * Reads one row of cells with the fewest calls: columns that lie close together are read with ONE
 * range per kind of data. want = {display, rich, formulas}, each an object keyed by column letter.
 * Returns {letter: {display, rich, formula}}.
 */
function readCells_(sheet, row, cols, want) {
  var idx = cols.map(colToIndex).sort(function (a, b) { return a - b; });
  var clusters = [];
  idx.forEach(function (i) {
    var cur = clusters[clusters.length - 1];
    if (cur && i - cur.last - 1 <= MAX_COLUMN_GAP) { if (i > cur.last) { cur.cols.push(i); cur.last = i; } }
    else clusters.push({ first: i, last: i, cols: [i] });
  });

  var out = {};
  clusters.forEach(function (cl) {
    var letters = cl.cols.map(indexToCol);
    var needDisplay = letters.some(function (l) { return want.display[l]; });
    var needRich = letters.some(function (l) { return want.rich[l]; });
    var needFormulas = letters.some(function (l) { return want.formulas[l]; });
    var range = sheet.getRange(row, cl.first, 1, cl.last - cl.first + 1);
    var display = needDisplay ? range.getDisplayValues()[0] : null;
    var rich = needRich ? range.getRichTextValues()[0] : null;
    var formulas = needFormulas ? range.getFormulas()[0] : null;
    cl.cols.forEach(function (i) {
      var letter = indexToCol(i);
      var off = i - cl.first;
      out[letter] = {
        display: display ? display[off] : null,
        rich: rich && want.rich[letter] ? rich[off] : null,
        formula: formulas && want.formulas[letter] ? formulas[off] : ''
      };
    });
  });
  return out;
}

/** Writes changed cells only; neighbouring changed columns go out as one setRichTextValues call. */
function writeCells_(sheet, row, changes) {
  if (!changes.length) return;
  var sorted = changes.slice().sort(function (a, b) { return colToIndex(a.col) - colToIndex(b.col); });
  var i = 0;
  while (i < sorted.length) {
    var j = i;
    while (j + 1 < sorted.length && colToIndex(sorted[j + 1].col) === colToIndex(sorted[j].col) + 1) j++;
    var first = colToIndex(sorted[i].col);
    var block = sorted.slice(i, j + 1).map(function (c) { return c.rich; });
    var range = sheet.getRange(row, first, 1, block.length);
    if (block.length === 1) range.setRichTextValue(block[0]);
    else range.setRichTextValues([block]);
    i = j + 1;
  }
}

/** Short fingerprint used to detect that the text of a cell changed. Not cryptographic. */
function hash_(text) {
  var h = 5381;
  for (var i = 0; i < text.length; i++) h = ((h * 33) ^ text.charCodeAt(i)) >>> 0;
  return text.length + ':' + h.toString(36);
}

// ---------------------------------------------------------------------------------------------
// State (single snapshot, chunked if it ever exceeds the 9 KB property limit)
// ---------------------------------------------------------------------------------------------

function asciiJson_(obj) {
  return JSON.stringify(obj).replace(/[\u007f-\uffff]/g, function (c) {
    return '\\u' + ('0000' + c.charCodeAt(0).toString(16)).slice(-4);
  });
}

function readState_(all) {
  var raw = all[STATE_KEY];
  if (!raw) return null;
  try {
    if (raw.charAt(0) === '#') {
      var n = parseInt(raw.slice(1), 10);
      var joined = '';
      for (var i = 0; i < n; i++) {
        var part = all[STATE_KEY + '_' + i];
        if (part == null) return null;
        joined += part;
      }
      raw = joined;
    }
    var state = JSON.parse(raw);
    return state && state.v === STATE_VERSION ? state : null;
  } catch (err) {
    return null;
  }
}

function writeState_(props, state) {
  var json = asciiJson_(state);
  var out = {};
  if (json.length <= STATE_CHUNK_SIZE) {
    out[STATE_KEY] = json;
  } else {
    var n = Math.ceil(json.length / STATE_CHUNK_SIZE);
    out[STATE_KEY] = '#' + n;
    for (var i = 0; i < n; i++) out[STATE_KEY + '_' + i] = json.substr(i * STATE_CHUNK_SIZE, STATE_CHUNK_SIZE);
  }
  props.setProperties(out, false);
}

// ---------------------------------------------------------------------------------------------
// Settings
// ---------------------------------------------------------------------------------------------

function getDefaultSettings() {
  return JSON.parse(JSON.stringify(DEFAULT_SETTINGS));
}

function settingsFromProps_(all) {
  var stored = all[SETTINGS_KEY];
  if (!stored) return getDefaultSettings();
  try {
    return sanitizeSettings(JSON.parse(stored));
  } catch (err) {
    return getDefaultSettings();
  }
}

function getSettings() {
  return settingsFromProps_(PropertiesService.getDocumentProperties().getProperties());
}

function sanitizeSettings(settings) {
  var s = settings || {};
  var d = getDefaultSettings();
  var legacy = Array.isArray(s.sourceCols) ? s.sourceCols : [];
  var companyCols = normalizeColumnList(Array.isArray(s.companyCols) ? s.companyCols : (legacy.length ? [legacy[0]] : null), d.companyCols, false).slice(0, MAX_SOURCE_COLS);
  var tickerCols = normalizeColumnList(Array.isArray(s.tickerCols) ? s.tickerCols : (legacy.length > 1 ? [legacy[1]] : null), d.tickerCols, false).slice(0, MAX_SOURCE_COLS);
  return {
    enabled: s.enabled !== false,
    companyCols: companyCols,
    tickerCols: tickerCols,
    sourceCols: [companyCols[0], tickerCols[0]],
    destCols: normalizeColumnList(s.destCols, d.destCols, true).slice(0, MAX_DEST_COLS),
    companyPhraseLen: clampInteger(s.companyPhraseLen, 1, 3, 3),
    tickerPhraseLen: clampInteger(s.tickerPhraseLen, 1, 3, 1),
    companyColor: normalizeColor(s.companyColor, d.companyColor),
    tickerColor: normalizeColor(s.tickerColor, d.tickerColor),
    caseInsensitive: s.caseInsensitive !== false,
    wholeWord: s.wholeWord !== false
  };
}

function saveSettings(settings) {
  PropertiesService.getDocumentProperties().setProperty(SETTINGS_KEY, JSON.stringify(sanitizeSettings(settings)));
}

function clampInteger(value, min, max, fallback) {
  var n = parseInt(value, 10);
  return isFinite(n) ? Math.max(min, Math.min(max, n)) : fallback;
}

function normalizeColor(value, fallback) {
  return /^#[0-9a-f]{6}$/i.test(String(value || '')) ? String(value).toUpperCase() : fallback;
}

/** allowEmpty: an explicitly empty list stays empty (a user may clear every destination). */
function normalizeColumnList(values, fallback, allowEmpty) {
  if (!Array.isArray(values)) return fallback.slice();
  var result = [];
  values.forEach(function (value) {
    var col = String(value || '').trim().toUpperCase();
    if (/^[A-Z]{1,3}$/.test(col) && colToIndex(col) <= MAX_COLUMN_INDEX && result.indexOf(col) === -1) result.push(col);
  });
  if (!result.length && !allowEmpty) return fallback.slice();
  return result;
}

function colToIndex(letter) {
  var value = String(letter || '').toUpperCase().trim();
  if (!/^[A-Z]+$/.test(value)) throw new Error('Invalid column: ' + letter);
  var index = 0;
  for (var i = 0; i < value.length; i++) index = index * 26 + value.charCodeAt(i) - 64;
  return index;
}

function indexToCol(index) {
  var result = '';
  while (index > 0) {
    var remainder = (index - 1) % 26;
    result = String.fromCharCode(65 + remainder) + result;
    index = Math.floor((index - 1) / 26);
  }
  return result;
}

// ---------------------------------------------------------------------------------------------
// Actions (menu and sidebar)
// ---------------------------------------------------------------------------------------------

function withDocumentLock_(fn) {
  var lock = LockService.getDocumentLock();
  if (!lock.tryLock(LOCK_WAIT_MS)) throw new Error('CellScope is busy. Please try again.');
  try {
    return fn();
  } finally {
    lock.releaseLock();
  }
}

/**
 * Restore the highlighted row and keep it clear until the selection moves to another row.
 * (An earlier version deleted its active-row key here, which made the very next poll re-highlight.)
 */
function clearActiveHighlight_() {
  var cache = CacheService.getDocumentCache();
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var range = ss.getActiveRange();
  var props = PropertiesService.getDocumentProperties();
  var state = readState_(props.getProperties());
  try { cache.remove(CACHE_KEY); } catch (err) { /* ignore */ }
  restoreFromState_(ss, state);
  if (!range) return null;
  var sheet = range.getSheet();
  var sid = sheet.getSheetId();
  var key = sid + ':' + range.getRow();
  var name = sheet.getName();
  var status = makeStatus_(range.getRow(), name, true, 'cleared', 0, 0, 0);
  writeState_(props, makeState_(key, sid, name, range.getRow(), {}, status));
  putCache_(cache, key, status);
  return status;
}

function restoreRow() {
  return withDocumentLock_(clearActiveHighlight_);
}

function clearAllHighlighting() {
  restoreRow();
  SpreadsheetApp.getActiveSpreadsheet().toast('Highlighting cleared. It returns when you select another row.', 'CellScope', 3);
}

function clearAllHighlightingSilent() {
  var status = restoreRow();
  return { success: true, status: publicStatus_(status) };
}

function reapplyActiveRow() {
  return withDocumentLock_(function () { return runPass_(true, CacheService.getDocumentCache()); });
}

// ---------------------------------------------------------------------------------------------
// Sidebar API
// ---------------------------------------------------------------------------------------------

function publicStatus_(s) {
  if (!s) return null;
  return {
    row: s.row, sheetName: s.sheetName, enabled: s.enabled, state: s.state,
    matchCount: s.matchCount, cellsProcessed: s.cellsProcessed, ms: s.ms, at: s.at, error: s.error || null
  };
}

/** Everything the sidebar needs at start-up in ONE server call. */
function getBootstrapForSidebar() {
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var sheet = ss.getActiveSheet();
  var props = PropertiesService.getDocumentProperties().getProperties();
  var lastColumn = Math.min(Math.max(1, sheet.getLastColumn()), 60);
  var headers = sheet.getRange(1, 1, 1, lastColumn).getDisplayValues()[0];
  var state = readState_(props);
  return {
    settings: settingsFromProps_(props),
    info: { sheetName: sheet.getName(), lastColumn: lastColumn, headers: headers },
    status: publicStatus_(state && state.status)
  };
}

/** One adaptive-poll call: process the current selection if needed, return the status. */
function syncSelectionForSidebar() {
  var status = handleSelection_(null, false);
  if (!status) return { busy: true };
  return publicStatus_(status);
}

function getSettingsForSidebar() {
  return getSettings();
}

function saveSettingsForSidebar(settings) {
  var clean = sanitizeSettings(settings);
  return withDocumentLock_(function () {
    PropertiesService.getDocumentProperties().setProperty(SETTINGS_KEY, JSON.stringify(clean));
    var status = runPass_(true, CacheService.getDocumentCache());
    return { success: true, settings: clean, status: publicStatus_(status) };
  });
}

function reapplyForSidebar() {
  return { success: true, status: publicStatus_(reapplyActiveRow()) };
}

function getStatusForSidebar() {
  var state = readState_(PropertiesService.getDocumentProperties().getProperties());
  return publicStatus_(state && state.status);
}

function getSheetInfoForSidebar() {
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var sheet = ss.getActiveSheet();
  var lastColumn = Math.min(Math.max(1, sheet.getLastColumn()), 60);
  return {
    sheetName: sheet.getName(),
    lastRow: sheet.getLastRow(),
    headers: sheet.getRange(1, 1, 1, lastColumn).getDisplayValues()[0],
    lastColumn: lastColumn
  };
}

// Names used by earlier sidebars, kept so an old cached sidebar never hits a missing function.
function pollActiveSelectionForSidebar() { return syncSelectionForSidebar(); }
function initializeCellScopeForSidebar() { return syncSelectionForSidebar(); }
