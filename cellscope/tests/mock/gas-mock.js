'use strict';
/*
 * Minimal but API-faithful mock of the Apps Script services CellScope uses.
 *
 * Purpose: run the OLD and the NEW Code.gs under identical conditions and count what they do
 * (service calls, cells read / written, property reads / writes, state size).
 *
 * This is a SIMULATION. It cannot measure real Google latency. Call counts, cell counts and
 * correctness are exact for the mock; wall-clock numbers measure only the JS logic.
 *
 * Fidelity decisions (each mirrors documented Apps Script behaviour):
 *  - PropertiesService values are limited to 9,216 bytes (setProperty throws beyond that).
 *  - TextStyleBuilder has NO setLinkUrl (links live on RichTextValueBuilder).
 *  - Range.getRichTextValue(s) returns null for non-text cells.
 *  - Adjacent runs with identical style+link are merged (so run boundaries are not preserved).
 *  - RichTextValueBuilder.setTextStyle may or may not clear a link (option: setTextStyleClearsLink)
 *    because the real behaviour is not documented; the code under test must be correct either way.
 */
const vm = require('vm');
const fs = require('fs');

const DEFAULT_STYLE = { b: false, i: false, u: false, s: false, size: 10, family: 'Arial', fg: '#000000' };
const PROP_LIMIT = 9216;

class Stats {
  constructor() { this.reset(); }
  reset() {
    this.calls = 0; // Spreadsheet/Sheet/Range/Properties/Cache/Lock/UI calls
    this.byName = Object.create(null);
    this.rich = 0; // RichTextValue / TextStyle object calls (in-process helper objects)
    this.cellsRead = 0;
    this.cellsWritten = 0;
    this.rangeWrites = 0;
    this.propReads = 0;
    this.propWrites = 0;
    this.propBytesWritten = 0;
    this.cacheOps = 0;
    this.lockOps = 0;
    this.toasts = 0;
  }
  tick(name) { this.calls++; this.byName[name] = (this.byName[name] || 0) + 1; }
  snapshot() {
    return {
      calls: this.calls, rich: this.rich, cellsRead: this.cellsRead, cellsWritten: this.cellsWritten,
      rangeWrites: this.rangeWrites, propReads: this.propReads, propWrites: this.propWrites,
      propBytesWritten: this.propBytesWritten, cacheOps: this.cacheOps, lockOps: this.lockOps, toasts: this.toasts,
      byName: Object.assign({}, this.byName)
    };
  }
}

// ------------------------------------------------------------------------------ rich text
const styleKey = (st, link) => [st.b, st.i, st.u, st.s, st.size, st.family, st.fg, link || ''].join('|');
function mergeRuns(runs) {
  const out = [];
  for (const r of runs) {
    if (r.e <= r.s) continue;
    const last = out[out.length - 1];
    if (last && styleKey(last.st, last.link) === styleKey(r.st, r.link) && last.e === r.s) last.e = r.e;
    else out.push({ s: r.s, e: r.e, st: Object.assign({}, r.st), link: r.link || null });
  }
  return out;
}
function splitAt(runs, pos) {
  const out = [];
  for (const r of runs) {
    if (r.s < pos && pos < r.e) {
      out.push({ s: r.s, e: pos, st: r.st, link: r.link }, { s: pos, e: r.e, st: r.st, link: r.link });
    } else out.push(r);
  }
  return out;
}

function makeApi(stats, opts) {
  const rc = () => { stats.rich++; };

  class TextStyle {
    constructor(st) { this._st = st; }
    isBold() { rc(); return !!this._st.b; }
    isItalic() { rc(); return !!this._st.i; }
    isUnderline() { rc(); return !!this._st.u; }
    isStrikethrough() { rc(); return !!this._st.s; }
    getFontSize() { rc(); return this._st.size; }
    getFontFamily() { rc(); return this._st.family; }
    getForegroundColor() { rc(); return this._st.fg == null ? null : this._st.fg; }
    copy() { rc(); return new TextStyleBuilder(Object.assign({}, this._st)); }
  }
  class TextStyleBuilder {
    constructor(st) { this._st = st || {}; }
    setBold(v) { this._st.b = !!v; return this; }
    setItalic(v) { this._st.i = !!v; return this; }
    setUnderline(v) { this._st.u = !!v; return this; }
    setStrikethrough(v) { this._st.s = !!v; return this; }
    setFontSize(v) { this._st.size = v; return this; }
    setFontFamily(v) { this._st.family = v; return this; }
    setForegroundColor(v) {
      if (typeof v !== 'string' || !/^#[0-9a-fA-F]{6}$/.test(v) && !/^[a-z]+$/.test(v)) throw new Error('Invalid color: ' + v);
      this._st.fg = v.toLowerCase(); return this;
    }
    build() { rc(); return new TextStyle(Object.assign({}, this._st)); }
  }
  class RichTextValue {
    constructor(text, runs) { this._text = text; this._runs = mergeRuns(runs.length ? runs : [{ s: 0, e: text.length, st: Object.assign({}, DEFAULT_STYLE), link: null }]); }
    getText() { rc(); return this._text; }
    getRuns() { rc(); return this._runs.map((r) => new RunValue(this._text, r)); }
    getTextStyle(a, b) { rc(); if (a === undefined) return new TextStyle(this._runs[0].st); const r = this._runs.find((x) => x.s <= a && a < x.e); return new TextStyle(r.st); }
    getLinkUrl(a) { rc(); if (a === undefined) return this._runs[0].link; const r = this._runs.find((x) => x.s <= a && a < x.e); return r ? r.link : null; }
    copy() { rc(); return new RichTextValueBuilder(this._text, this._runs.map((r) => ({ s: r.s, e: r.e, st: Object.assign({}, r.st), link: r.link }))); }
  }
  class RunValue {
    constructor(text, run) { this._t = text; this._r = run; }
    getText() { rc(); return this._t.slice(this._r.s, this._r.e); }
    getStartIndex() { rc(); return this._r.s; }
    getEndIndex() { rc(); return this._r.e; }
    getTextStyle() { rc(); return new TextStyle(this._r.st); }
    getLinkUrl() { rc(); return this._r.link; }
  }
  class RichTextValueBuilder {
    constructor(text, runs) { this._text = text || ''; this._runs = runs || []; }
    setText(t) { this._text = String(t); this._runs = [{ s: 0, e: this._text.length, st: Object.assign({}, DEFAULT_STYLE), link: null }]; return this; }
    setTextStyle(a, b, style) {
      if (!(a >= 0 && b <= this._text.length && a < b)) throw new Error('Invalid range for setTextStyle: ' + a + ',' + b);
      let runs = splitAt(splitAt(this._runs, a), b);
      runs = runs.map((r) => (r.s >= a && r.e <= b ? { s: r.s, e: r.e, st: Object.assign({}, style._st), link: opts.setTextStyleClearsLink ? null : r.link } : r));
      this._runs = runs; return this;
    }
    setLinkUrl(a, b, url) {
      let runs = splitAt(splitAt(this._runs, a), b);
      runs = runs.map((r) => (r.s >= a && r.e <= b ? { s: r.s, e: r.e, st: r.st, link: url || null } : r));
      this._runs = runs; return this;
    }
    build() { rc(); return new RichTextValue(this._text, this._runs.map((r) => ({ s: r.s, e: r.e, st: Object.assign({}, r.st), link: r.link }))); }
  }

  // ---------------------------------------------------------------------------------- sheet model
  class SheetModel {
    constructor(id, name, base) { this.id = id; this.name = name; this.base = base || (() => ({})); this.edits = new Map(); this.lastRow = 0; this.lastCol = 0; }
    cellAt(row, col) {
      const k = row * 100000 + col;
      const e = this.edits.get(k);
      if (e) return e;
      const L = String.fromCharCode(64 + col);
      const b = this.base(row);
      const raw = b && b[L];
      if (raw == null) return { v: '', f: '', rich: null };
      if (typeof raw === 'object') return raw; // fully specified cell
      if (typeof raw === 'number') return { v: raw, f: '', rich: null };
      return { v: raw, f: '', rich: new RichTextValue(raw, []) };
    }
    put(row, col, cell) { this.edits.set(row * 100000 + col, cell); }
  }

  class Range {
    constructor(sheet, row, col, nr, nc) { this.sheet = sheet; this.row = row; this.col = col; this.nr = nr; this.nc = nc; }
    getSheet() { stats.tick('Range.getSheet'); return new Sheet(this.sheet, this.ss); }
    getRow() { stats.tick('Range.getRow'); return this.row; }
    getColumn() { stats.tick('Range.getColumn'); return this.col; }
    getNumRows() { stats.tick('Range.getNumRows'); return this.nr; }
    getNumColumns() { stats.tick('Range.getNumColumns'); return this.nc; }
    _each(fn) { const out = []; for (let r = 0; r < this.nr; r++) { const line = []; for (let c = 0; c < this.nc; c++) line.push(fn(this.sheet.cellAt(this.row + r, this.col + c), this.row + r, this.col + c)); out.push(line); } return out; }
    getValue() { stats.tick('Range.getValue'); stats.cellsRead++; return this.sheet.cellAt(this.row, this.col).v; }
    getValues() { stats.tick('Range.getValues'); stats.cellsRead += this.nr * this.nc; return this._each((c) => c.v); }
    getDisplayValue() { stats.tick('Range.getDisplayValue'); stats.cellsRead++; return String(this.sheet.cellAt(this.row, this.col).v); }
    getDisplayValues() { stats.tick('Range.getDisplayValues'); stats.cellsRead += this.nr * this.nc; return this._each((c) => String(c.v)); }
    getFormula() { stats.tick('Range.getFormula'); stats.cellsRead++; return this.sheet.cellAt(this.row, this.col).f || ''; }
    getFormulas() { stats.tick('Range.getFormulas'); stats.cellsRead += this.nr * this.nc; return this._each((c) => c.f || ''); }
    getRichTextValue() { stats.tick('Range.getRichTextValue'); stats.cellsRead++; return this.sheet.cellAt(this.row, this.col).rich || null; }
    getRichTextValues() { stats.tick('Range.getRichTextValues'); stats.cellsRead += this.nr * this.nc; return this._each((c) => c.rich || null); }
    _setRich(r, c, rv) {
      const cur = this.sheet.cellAt(r, c);
      if (opts.failOnWriteNo && ++opts._writes === opts.failOnWriteNo) throw new Error('Simulated service failure');
      if (cur.f) throw new Error('MOCK GUARD: attempted to overwrite a formula cell ' + String.fromCharCode(64 + c) + r);
      if (rv.getText() !== String(cur.v)) throw new Error('MOCK GUARD: attempted to change cell text ' + String.fromCharCode(64 + c) + r);
      this.sheet.put(r, c, { v: cur.v, f: '', rich: rv });
      stats.cellsWritten++;
    }
    setRichTextValue(rv) { stats.tick('Range.setRichTextValue'); stats.rangeWrites++; this._setRich(this.row, this.col, rv); return this; }
    setRichTextValues(vals) {
      stats.tick('Range.setRichTextValues'); stats.rangeWrites++;
      if (vals.length !== this.nr || vals[0].length !== this.nc) throw new Error('Mismatched dimensions in setRichTextValues');
      for (let r = 0; r < this.nr; r++) for (let c = 0; c < this.nc; c++) this._setRich(this.row + r, this.col + c, vals[r][c]);
      return this;
    }
  }
  class Sheet {
    constructor(model, ss) { this.m = model; this.ss = ss; }
    getSheetId() { stats.tick('Sheet.getSheetId'); return this.m.id; }
    getName() { stats.tick('Sheet.getName'); return this.m.name; }
    getRange(r, c, nr, nc) { stats.tick('Sheet.getRange'); const g = new Range(this.m, r, c, nr || 1, nc || 1); g.ss = this.ss; return g; }
    getLastColumn() { stats.tick('Sheet.getLastColumn'); return this.m.lastCol || 5; }
    getLastRow() { stats.tick('Sheet.getLastRow'); return this.m.lastRow || 10; }
  }
  class Spreadsheet {
    constructor(sheets) { this.sheets = sheets; this.sel = { sheet: sheets[0], row: 2, col: 2, nr: 1, nc: 1 }; this.toastLog = []; }
    // ---- test helper (not part of the Apps Script API)
    _select(sheetName, row, col, nr, nc) {
      const sh = this.sheets.find((s) => s.name === sheetName) || this.sheets[0];
      this.sel = { sheet: sh, row, col: col || 2, nr: nr || 1, nc: nc || 1 };
    }
    getId() { stats.tick('SS.getId'); return 'mock-id'; }
    getName() { stats.tick('SS.getName'); return 'Mock'; }
    getSheets() { stats.tick('SS.getSheets'); return this.sheets.map((m) => new Sheet(m, this)); }
    getSheetByName(n) { stats.tick('SS.getSheetByName'); const m = this.sheets.find((s) => s.name === n); return m ? new Sheet(m, this) : null; }
    getActiveSheet() { stats.tick('SS.getActiveSheet'); return new Sheet(this.sel.sheet, this); }
    getActiveRange() { stats.tick('SS.getActiveRange'); const g = new Range(this.sel.sheet, this.sel.row, this.sel.col, this.sel.nr, this.sel.nc); g.ss = this; return g; }
    getCurrentCell() { stats.tick('SS.getCurrentCell'); const g = new Range(this.sel.sheet, this.sel.row, this.sel.col, 1, 1); g.ss = this; return g; }
    toast(m) { stats.tick('SS.toast'); stats.toasts++; this.toastLog.push(m); }
  }

  return { TextStyle, TextStyleBuilder, RichTextValue, RichTextValueBuilder, SheetModel, Range, Sheet, Spreadsheet };
}

// ------------------------------------------------------------------------------------- environment
function createEnv(options) {
  const opts = Object.assign({ setTextStyleClearsLink: false, failOnWriteNo: 0, _writes: 0, lockBusy: false, propLimit: PROP_LIMIT }, options || {});
  const stats = new Stats();
  const api = makeApi(stats, opts);

  const props = new Map();
  const cache = new Map();
  const lockState = { held: false };

  const documentProperties = {
    getProperty(k) { stats.tick('Props.getProperty'); stats.propReads++; return props.has(k) ? props.get(k) : null; },
    getProperties() { stats.tick('Props.getProperties'); stats.propReads++; const o = {}; props.forEach((v, k) => { o[k] = v; }); return o; },
    getKeys() { stats.tick('Props.getKeys'); stats.propReads++; return Array.from(props.keys()); },
    setProperty(k, v) {
      stats.tick('Props.setProperty'); stats.propWrites++;
      const s = String(v);
      if (Buffer.byteLength(s) > opts.propLimit) throw new Error('Argument too large: value');
      stats.propBytesWritten += Buffer.byteLength(s); props.set(k, s); return documentProperties;
    },
    setProperties(obj, del) {
      stats.tick('Props.setProperties'); stats.propWrites++;
      for (const k of Object.keys(obj)) { if (Buffer.byteLength(String(obj[k])) > opts.propLimit) throw new Error('Argument too large: value'); }
      if (del) props.clear();
      for (const k of Object.keys(obj)) { stats.propBytesWritten += Buffer.byteLength(String(obj[k])); props.set(k, String(obj[k])); }
      return documentProperties;
    },
    deleteProperty(k) { stats.tick('Props.deleteProperty'); stats.propWrites++; props.delete(k); return documentProperties; },
    deleteAllProperties() { stats.tick('Props.deleteAll'); stats.propWrites++; props.clear(); return documentProperties; }
  };
  const documentCache = {
    get(k) { stats.tick('Cache.get'); stats.cacheOps++; return cache.has(k) ? cache.get(k) : null; },
    put(k, v) { stats.tick('Cache.put'); stats.cacheOps++; cache.set(k, String(v)); },
    remove(k) { stats.tick('Cache.remove'); stats.cacheOps++; cache.delete(k); }
  };
  const lock = {
    tryLock(ms) { stats.tick('Lock.tryLock'); stats.lockOps++; if (opts.lockBusy || lockState.held) return false; lockState.held = true; return true; },
    waitLock(ms) { stats.tick('Lock.waitLock'); stats.lockOps++; if (opts.lockBusy || lockState.held) throw new Error('Lock timeout'); lockState.held = true; },
    releaseLock() { stats.tick('Lock.release'); stats.lockOps++; lockState.held = false; },
    hasLock() { return lockState.held; }
  };

  const ui = {
    createMenu() { const m = { addItem() { return m; }, addSeparator() { return m; }, addToUi() { stats.tick('Ui.addToUi'); } }; return m; },
    showSidebar() { stats.tick('Ui.showSidebar'); },
    showModelessDialog() { stats.tick('Ui.showModelessDialog'); },
    showModalDialog() { stats.tick('Ui.showModalDialog'); }
  };
  const html = {
    createHtmlOutputFromFile(name) {
      const o = { name, setTitle() { return o; }, setWidth() { return o; }, setHeight() { return o; } };
      return o;
    }
  };

  const env = { opts, stats, props, cache, lockState, api, ss: null };
  env.setSpreadsheet = (ss) => { env.ss = ss; };
  env.globals = {
    SpreadsheetApp: {
      getActiveSpreadsheet() { stats.tick('SpreadsheetApp.getActiveSpreadsheet'); return env.ss; },
      getActive() { stats.tick('SpreadsheetApp.getActive'); return env.ss; },
      getUi() { stats.tick('SpreadsheetApp.getUi'); return ui; },
      newRichTextValue() { return new api.RichTextValueBuilder('', []); },
      newTextStyle() { return new api.TextStyleBuilder({}); }
    },
    PropertiesService: { getDocumentProperties() { stats.tick('PropertiesService.getDocumentProperties'); return documentProperties; } },
    CacheService: { getDocumentCache() { stats.tick('CacheService.getDocumentCache'); return documentCache; } },
    LockService: { getDocumentLock() { stats.tick('LockService.getDocumentLock'); return lock; } },
    HtmlService: html,
    Logger: { log() {} },
    console
  };
  return env;
}

function loadGs(file, env) {
  const ctx = vm.createContext(Object.assign({}, env.globals));
  vm.runInContext(fs.readFileSync(file, 'utf8'), ctx, { filename: file });
  return ctx;
}

// ------------------------------------------------------------------------------------- test data
const NAMES = [
  ['Walmart Canada', 'WMT'], ['Regex Pharma Inc.', 'RGXP'], ['Retractable Technologies, Inc.', 'RVP'],
  ['Acme Holdings Ltd', 'ACME'], ['InterContinental Fund Corp', 'IFCZF'], ['Roku Inc', 'ROKU'], ['Berkshire Hathaway', 'BRK.B']
];
function baseRow(i) {
  if (i === 1) return { B: 'Company', C: 'Ticker', D: 'Title', E: 'Summary' };
  const k = i % NAMES.length;
  const [name, tick] = NAMES[k];
  const other = NAMES[(k + 3) % NAMES.length][0];
  return {
    B: name, C: tick,
    D: name + ' expands operations (row ' + i + ')',
    E: 'Analysts say ' + other + ' lags while ' + name + ' (ticker:' + tick + ') posted results number ' + i + '. Shares of ' + tick + ' moved. Not CATCH, not XYZ' + tick + 'Y.'
  };
}
module.exports = { createEnv, loadGs, baseRow, NAMES, DEFAULT_STYLE, PROP_LIMIT, mergeRuns };
