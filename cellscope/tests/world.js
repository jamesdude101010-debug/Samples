'use strict';
const path = require('path');
const M = require('./mock/gas-mock');

const ROOT = path.resolve(__dirname, '..');
const NEW_CODE = path.join(ROOT, 'Code.gs');
const OLD_CODE = path.join(ROOT, 'legacy', 'Code.gs');

/**
 * Build a simulated spreadsheet + loaded script.
 *   opts.rows      total rows (data generated lazily, so 200,000 rows cost nothing)
 *   opts.code      path to Code.gs (default: the new one)
 *   opts.env       mock options (setTextStyleClearsLink, failOnWriteNo, ...)
 *   opts.sheets    number of sheets (default 2)
 */
function makeWorld(opts) {
  opts = opts || {};
  const env = M.createEnv(opts.env);
  const rows = opts.rows || 1000;
  const sheets = [];
  const n = opts.sheets || 2;
  for (let i = 0; i < n; i++) {
    const m = new env.api.SheetModel(100 + i, i === 0 ? 'Sheet1' : 'Other' + i, i === 0 ? M.baseRow : (r) => (r === 1 ? { B: 'Co', C: 'Tk', D: 'x', E: 'y' } : { B: 'Zed Corp', C: 'ZED', D: 'Zed Corp news', E: 'ZED text' }));
    m.lastRow = rows; m.lastCol = 5;
    sheets.push(m);
  }
  const ss = new env.api.Spreadsheet(sheets);
  env.setSpreadsheet(ss);
  const ctx = M.loadGs(opts.code || NEW_CODE, env);
  const w = {
    env, ss, ctx, sheet: sheets[0], sheets, stats: env.stats,
    select(row, col, sheetName) { ss._select(sheetName || 'Sheet1', row, col || 2); },
    /** Simulate Sheets delivering onSelectionChange for the CURRENT selection. */
    fire() {
      const range = ss.getActiveRange();
      env.stats.reset();
      const t0 = process.hrtime.bigint();
      ctx.onSelectionChange({ range });
      const ms = Number(process.hrtime.bigint() - t0) / 1e6;
      const s = env.stats.snapshot(); s.cpuMs = ms; return s;
    },
    /** Deliver an event for a range that is NOT the current selection (stale / late event). */
    fireStale(row, col) {
      const g = new env.api.Range(sheets[0], row, col || 2, 1, 1); g.ss = ss;
      env.stats.reset();
      ctx.onSelectionChange({ range: g });
      return env.stats.snapshot();
    },
    go(row, col, sheetName) { w.select(row, col, sheetName); return w.fire(); },
    cell(row, col, sheetIdx) { return (w.sheets[sheetIdx || 0]).cellAt(row, col); },
    /** [{text, fg, b, i, link}] per run of a cell */
    runs(row, col, sheetIdx) {
      const c = w.cell(row, col, sheetIdx);
      if (!c.rich) return [];
      return c.rich._runs.map((r) => ({ text: c.rich._text.slice(r.s, r.e), fg: r.st.fg, b: r.st.b, i: r.st.i, u: r.st.u, link: r.link }));
    },
    /** Words currently coloured differently from the cell's base colour. */
    coloured(row, col, sheetIdx, base) {
      return w.runs(row, col, sheetIdx).filter((r) => r.fg !== (base || '#000000')).map((r) => ({ text: r.text, fg: r.fg }));
    },
    text(row, col, sheetIdx) { return String(w.cell(row, col, sheetIdx).v); },
    /** Put a rich-text cell. specs: [{s,e,fg,b,i,link}] (gaps get the default style). */
    setRich(row, col, text, specs, sheetIdx, formula) {
      const D = M.DEFAULT_STYLE;
      const runs = [];
      let pos = 0;
      for (const sp of (specs || []).slice().sort((a, b) => a.s - b.s)) {
        if (sp.s > pos) runs.push({ s: pos, e: sp.s, st: Object.assign({}, D), link: null });
        const st = Object.assign({}, D, { fg: sp.fg === undefined ? D.fg : sp.fg, b: !!sp.b, i: !!sp.i, u: !!sp.u });
        runs.push({ s: sp.s, e: sp.e, st, link: sp.link || null });
        pos = sp.e;
      }
      if (pos < text.length) runs.push({ s: pos, e: text.length, st: Object.assign({}, D), link: null });
      const rv = new env.api.RichTextValue(text, runs);
      (w.sheets[sheetIdx || 0]).put(row, col, { v: text, f: formula || '', rich: rv });
      return rv;
    },
    setEmpty(row, col, sheetIdx) { (w.sheets[sheetIdx || 0]).put(row, col, { v: '', f: '', rich: null }); },
    /** Serialised runs, for exact before/after comparison. */
    snap(row, col, sheetIdx) { return JSON.stringify(w.runs(row, col, sheetIdx)); },
    /** Reload the script (new execution context) against the same stored state. */
    reload() { w.ctx = M.loadGs(opts.code || NEW_CODE, env); return w.ctx; }
  };
  return w;
}

module.exports = { makeWorld, NEW_CODE, OLD_CODE, ROOT, M };
