'use strict';
/*
 * CellScope 2 - automated tests (SIMULATED Apps Script environment, see tests/mock/gas-mock.js).
 * Every assertion here runs the real Code.gs against a mock of SpreadsheetApp / PropertiesService /
 * CacheService / LockService. None of this is a live Google Sheets test.
 */
const test = require('node:test');
const assert = require('node:assert');
const { makeWorld } = require('./world');

const J = (x) => JSON.parse(JSON.stringify(x));

function matchWith(w, text, o) {
  const ctx = w.ctx;
  const s = Object.assign(J(ctx.getDefaultSettings()), o.settings || {});
  const ms = [];
  const t = ctx.buildMatcher_(ctx.prefixPhrases_(ctx.sourceWords_(o.ticker || ''), s.tickerPhraseLen), s);
  const c = ctx.buildMatcher_(ctx.prefixPhrases_(ctx.sourceWords_(o.company || ''), s.companyPhraseLen), s);
  if (t) ms.push({ re: t, color: s.tickerColor, priority: 0 });
  if (c) ms.push({ re: c, color: s.companyColor, priority: 1 });
  return J(ctx.findMatches(text, ms)).map((m) => ({ t: text.slice(m.start, m.end), k: m.color === s.tickerColor ? 'ticker' : 'company' }));
}
const words = (r) => r.map((m) => m.t);

// ==================================================================================== matching
test('prefix phrases: length 1, 2, 3 for "Regex Pharma Inc." (prefixes only, never suffixes)', () => {
  const w = makeWorld();
  const g = (n) => J(w.ctx.generatePrefixPhrases('Regex Pharma Inc.', n));
  assert.deepStrictEqual(g(1), ['Regex']);
  assert.deepStrictEqual(g(2), ['Regex', 'Regex Pharma']);
  assert.deepStrictEqual(g(3), ['Regex', 'Regex Pharma', 'Regex Pharma Inc']);
  assert.ok(!g(3).includes('Pharma Inc') && !g(3).includes('Inc'));
});

test('ticker WMT highlights WMT only; ROKU in the article is never highlighted', () => {
  const w = makeWorld();
  const text = 'Roku (ROKU) rose while WMT fell';
  assert.deepStrictEqual(words(matchWith(w, text, { ticker: 'WMT' })), ['WMT']);
});

test('whole-word matching with punctuation: (Walmart), Walmart,  ticker:IFCZF  company=WMT  Regex Pharma Inc.', () => {
  const w = makeWorld();
  assert.deepStrictEqual(words(matchWith(w, 'shares of (Walmart) and Walmart, rose', { company: 'Walmart' })), ['Walmart', 'Walmart']);
  assert.deepStrictEqual(words(matchWith(w, 'details ticker:IFCZF posted', { ticker: 'IFCZF' })), ['IFCZF']);
  assert.deepStrictEqual(words(matchWith(w, 'filter company=WMT today', { ticker: 'WMT' })), ['WMT']);
  assert.deepStrictEqual(words(matchWith(w, 'Regex Pharma Inc. reports', { company: 'Regex Pharma Inc.' })), ['Regex Pharma Inc']);
});

test('no partial-word false positives: CAT/CATCH, ABC/XABCY, Inc/Incident, WMT/WMTX', () => {
  const w = makeWorld();
  assert.deepStrictEqual(words(matchWith(w, 'CATCH the CAT', { ticker: 'CAT' })), ['CAT']);
  assert.deepStrictEqual(words(matchWith(w, 'XABCY', { ticker: 'ABC' })), []);
  assert.deepStrictEqual(words(matchWith(w, 'Incident report', { company: 'Inc' })), []);
  assert.deepStrictEqual(words(matchWith(w, 'WMTX and XWMT', { ticker: 'WMT' })), []);
  assert.deepStrictEqual(words(matchWith(w, 'x_WMT', { ticker: 'WMT' })), []); // underscore is a word character
});

test('whole-word off allows partial matches; case-sensitive mode respects case', () => {
  const w = makeWorld();
  assert.deepStrictEqual(words(matchWith(w, 'CATCH', { ticker: 'CAT', settings: { wholeWord: false } })), ['CAT']);
  assert.deepStrictEqual(words(matchWith(w, 'walmart Walmart', { company: 'Walmart', settings: { caseInsensitive: false } })), ['Walmart']);
  assert.deepStrictEqual(words(matchWith(w, 'walmart Walmart', { company: 'Walmart' })), ['walmart', 'Walmart']);
});

test('punctuation inside the source: "Retractable Technologies, Inc." matches with or without the comma', () => {
  const w = makeWorld();
  const o = { company: 'Retractable Technologies, Inc.' };
  assert.deepStrictEqual(words(matchWith(w, 'Retractable Technologies, Inc. wins', o)), ['Retractable Technologies, Inc']);
  assert.deepStrictEqual(words(matchWith(w, 'Retractable Technologies Inc wins', o)), ['Retractable Technologies Inc']);
});

test('tickers with internal punctuation (BRK.B) are matched whole', () => {
  const w = makeWorld();
  assert.deepStrictEqual(words(matchWith(w, 'BRK.B rose; BRK.A did not', { ticker: 'BRK.B' })), ['BRK.B']);
});

test('overlap: the longest match wins; on equal length the ticker colour wins', () => {
  const w = makeWorld();
  const r = matchWith(w, 'Walmart Canada grows', { company: 'Walmart Canada', ticker: 'Walmart' });
  assert.deepStrictEqual(r, [{ t: 'Walmart Canada', k: 'company' }]);
  const tie = matchWith(w, 'ABC grows', { company: 'ABC', ticker: 'ABC' });
  assert.deepStrictEqual(tie, [{ t: 'ABC', k: 'ticker' }]);
});

test('unicode names and tickers', () => {
  const w = makeWorld();
  assert.deepStrictEqual(words(matchWith(w, 'Акции Газпром выросли', { company: 'газпром' })), ['Газпром']);
  assert.deepStrictEqual(words(matchWith(w, 'Le Café Müller ouvre', { company: 'Müller' })), ['Müller']);
});

test('regex metacharacters in source text are inert', () => {
  const w = makeWorld();
  assert.deepStrictEqual(words(matchWith(w, 'AT&T (T) and A+B', { company: 'AT&T' })), ['AT&T']);
  assert.deepStrictEqual(words(matchWith(w, 'a(b) a.b', { ticker: 'a(b)' })), ['a(b']); // never throws, never wildcard-matches
});

// ==================================================================================== selection
test('first selection highlights only the matching words of D and E, row text unchanged', () => {
  const w = makeWorld({ rows: 1000 });
  const before = [w.text(10, 4), w.text(10, 5)];
  w.go(10);
  assert.deepStrictEqual(w.coloured(10, 4).map((r) => r.text), ['Acme Holdings Ltd']);
  assert.deepStrictEqual(w.coloured(10, 5).map((r) => r.text + ':' + r.fg), ['Acme Holdings Ltd:#16803c', 'ACME:#2563eb', 'ACME:#2563eb']);
  assert.deepStrictEqual([w.text(10, 4), w.text(10, 5)], before);
});

test('moving inside the same row costs no lock, no property access and no cell access', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10, 2);
  for (const col of [3, 4, 5, 2]) {
    const s = w.go(10, col);
    assert.strictEqual(s.lockOps, 0);
    assert.strictEqual(s.propReads + s.propWrites, 0);
    assert.strictEqual(s.cellsRead + s.cellsWritten, 0);
  }
});

test('next row (mouse or keyboard): previous row restored exactly, new row highlighted', () => {
  const w = makeWorld({ rows: 1000 });
  const pristineD = w.snap(10, 4);
  const pristineE = w.snap(10, 5);
  w.go(10);
  w.go(11);
  assert.strictEqual(w.snap(10, 4), pristineD);
  assert.strictEqual(w.snap(10, 5), pristineE);
  assert.ok(w.coloured(11, 4).length > 0);
});

test('rapid navigation through 20 and 100 rows leaves exactly one highlighted row', () => {
  for (const n of [20, 100]) {
    const w = makeWorld({ rows: 1000 });
    for (let r = 2; r < 2 + n; r++) w.go(r);
    let highlighted = 0;
    for (let r = 2; r < 2 + n + 1; r++) if (w.coloured(r, 4).length || w.coloured(r, 5).length) highlighted++;
    assert.strictEqual(highlighted, 1, 'rows still highlighted after ' + n + ' moves');
    assert.ok(w.coloured(1 + n, 5).length > 0);
  }
});

test('skipped intermediate events (platform coalescing): jump 5 -> 6 -> 20 still restores 6', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(5); w.go(6); w.go(20);
  assert.strictEqual(w.coloured(5, 5).length + w.coloured(6, 5).length, 0);
  assert.ok(w.coloured(20, 5).length > 0);
});

test('jump from row 5 to row 90,000 costs the same as any other move', () => {
  const w = makeWorld({ rows: 200000 });
  w.go(5); const a = w.go(6);
  const b = w.go(90000);
  assert.strictEqual(b.calls, a.calls);
  assert.strictEqual(b.cellsRead, a.cellsRead);
  assert.strictEqual(w.coloured(5, 5).length, 0);
  assert.ok(w.coloured(90000, 5).length > 0);
});

test('switching sheets restores the old sheet and highlights the new one', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  assert.ok(w.coloured(10, 5, 0).length > 0);
  w.go(3, 2, 'Other1');
  assert.strictEqual(w.coloured(10, 5, 0).length, 0, 'old sheet still coloured');
  assert.ok(w.coloured(3, 5, 1).length > 0, 'new sheet not highlighted');
  w.go(10, 2, 'Sheet1');
  assert.strictEqual(w.coloured(3, 5, 1).length, 0);
  assert.ok(w.coloured(10, 5, 0).length > 0);
});

test('a row with no company or ticker is a clean no-op (and restores the previous row)', () => {
  const w = makeWorld({ rows: 1000 });
  w.setEmpty(50, 2); w.setEmpty(50, 3);
  w.go(10);
  const s = w.go(50);
  assert.strictEqual(s.cellsWritten, 2 /* restore of row 10 only */);
  assert.strictEqual(w.coloured(10, 5).length, 0);
  assert.strictEqual(w.coloured(50, 5).length, 0);
  assert.strictEqual(J(w.ctx.getStatusForSidebar()).state, 'no-source');
});

test('row with a very long summary (20,000 chars, 600 matches): snapshot chunks, highlights, restores exactly', () => {
  const w = makeWorld({ rows: 1000 });
  const filler = 'lorem ipsum dolor sit amet consectetur ';
  let text = '';
  for (let i = 0; i < 300; i++) text += 'Acme Holdings Ltd ' + filler + 'ticker:ACME ' + filler;
  assert.ok(text.length > 20000);
  w.setRich(10, 5, text, [{ s: 0, e: 4, b: true }]);
  const pristine = w.snap(10, 5);
  w.go(10);
  // 600 matches; the first one straddles the bold word "Acme" and the plain rest, so it is two coloured runs
  assert.strictEqual(w.coloured(10, 5).length, 601);
  assert.ok(w.env.props.get('CS_STATE').startsWith('#'), 'expected a chunked state');
  for (const [k, v] of w.env.props) assert.ok(Buffer.byteLength(v) <= 9216, k + ' too large');
  w.go(11);
  assert.strictEqual(w.snap(10, 5), pristine);
  assert.strictEqual(w.text(10, 5), text);
});

test('disable while a row is highlighted restores it; re-enable highlights the active row again', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  const s = J(w.ctx.getSettings());
  s.enabled = false;
  let res = J(w.ctx.saveSettingsForSidebar(s));
  assert.strictEqual(res.status.state, 'disabled');
  assert.strictEqual(w.coloured(10, 5).length, 0);
  w.go(11);
  assert.strictEqual(w.coloured(11, 5).length, 0, 'highlighted while disabled');
  s.enabled = true;
  res = J(w.ctx.saveSettingsForSidebar(s));
  assert.strictEqual(res.status.state, 'highlighted');
  assert.ok(w.coloured(11, 5).length > 0);
});

test('closing and reopening the sidebar (new script execution) keeps state and restores correctly', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  w.reload();
  const boot = J(w.ctx.getBootstrapForSidebar());
  assert.strictEqual(boot.status.row, 10);
  assert.strictEqual(boot.status.state, 'highlighted');
  w.go(12);
  assert.strictEqual(w.coloured(10, 5).length, 0);
  assert.ok(w.coloured(12, 5).length > 0);
});

test('saving new settings re-applies to the active row immediately (colour + phrase length)', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(9); // Roku Inc / ROKU ... row 9 -> index 2 = Retractable Technologies, Inc.
  const before = w.coloured(9, 4);
  const s = J(w.ctx.getSettings());
  s.companyPhraseLen = 1; s.companyColor = '#FF0000';
  w.ctx.saveSettingsForSidebar(s);
  const after = w.coloured(9, 4);
  assert.ok(before.length && after.length);
  assert.ok(after.every((r) => r.fg === '#ff0000'));
  assert.deepStrictEqual(after.map((r) => r.text), ['Retractable']);
});

test('clear keeps the row clear until the selection moves (no instant re-highlight by the poll)', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  w.ctx.clearAllHighlightingSilent();
  assert.strictEqual(w.coloured(10, 5).length, 0);
  w.env.stats.reset();
  const st = J(w.ctx.syncSelectionForSidebar());
  assert.strictEqual(st.state, 'cleared');
  assert.strictEqual(w.coloured(10, 5).length, 0);
  w.go(11);
  assert.ok(w.coloured(11, 5).length > 0);
});

// ==================================================================================== stale events and locking
test('stale event: an event for an OLD row never highlights that row; the current selection wins', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  w.select(12);
  w.fireStale(11); // late event for a row the user has already left
  assert.strictEqual(w.coloured(11, 5).length, 0);
  assert.ok(w.coloured(12, 5).length > 0, 'current row should be highlighted by the late event');
  assert.strictEqual(w.coloured(10, 5).length, 0);
});

test('stale event for the row that is already handled is ignored without any lock or property access', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(12);
  const s = w.fireStale(12);
  assert.strictEqual(s.lockOps + s.propReads + s.propWrites, 0);
});

test('lock contention drops nothing permanently: the next event/poll catches up', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  w.env.opts.lockBusy = true;
  w.select(11);
  w.fire();
  assert.strictEqual(w.coloured(11, 5).length, 0);
  assert.ok(w.coloured(10, 5).length > 0, 'row 10 must stay consistent while the lock is busy');
  w.env.opts.lockBusy = false;
  const st = J(w.ctx.syncSelectionForSidebar());
  assert.strictEqual(st.row, 11);
  assert.strictEqual(w.coloured(10, 5).length, 0);
  assert.ok(w.coloured(11, 5).length > 0);
});

test('the lock is always released, also when a pass fails', () => {
  const w = makeWorld({ rows: 1000, env: { failOnWriteNo: 1 } });
  w.go(10);
  assert.strictEqual(w.env.lockState.held, false);
});

// ==================================================================================== formatting preservation
for (const clears of [false, true]) {
  test('hyperlinks, bold and existing colours survive highlight + restore (setTextStyle clears links: ' + clears + ')', () => {
    const w = makeWorld({ rows: 1000, env: { setTextStyleClearsLink: clears } });
    const text = 'Read Acme Holdings Ltd today about ACME and more';
    w.setRich(10, 5, text, [
      { s: 0, e: 4, b: true },
      { s: 5, e: 22, link: 'https://example.com/acme', fg: '#1155cc' }, // "Acme Holdings Ltd", linked, blue-ish
      { s: 23, e: 28, i: true, fg: '#cc0000' }
    ]);
    const pristine = w.snap(10, 5);
    w.go(10);
    const runs = w.runs(10, 5);
    const linked = runs.filter((r) => r.link === 'https://example.com/acme');
    assert.strictEqual(linked.map((r) => r.text).join(''), 'Acme Holdings Ltd', 'link lost during highlight');
    assert.ok(linked.every((r) => r.fg === '#16803c'));
    assert.strictEqual(runs.find((r) => r.text.startsWith('Read')).b, true);
    assert.strictEqual(runs.find((r) => r.text === 'ACME').fg, '#2563eb');
    assert.strictEqual(w.text(10, 5), text);
    w.go(11);
    assert.strictEqual(w.snap(10, 5), pristine, 'formatting not restored exactly');
  });
}

test('a match spanning runs with different original colours restores each original colour', () => {
  const w = makeWorld({ rows: 1000 });
  const text = 'Acme Holdings Ltd news';
  w.setRich(10, 5, text, [{ s: 0, e: 4, fg: '#ff0000' }, { s: 5, e: 17, fg: '#0000ff', b: true }]);
  const pristine = w.snap(10, 5);
  w.go(10);
  assert.ok(w.runs(10, 5).filter((r) => r.fg === '#16803c').map((r) => r.text).join('') === 'Acme Holdings Ltd'.replace(/ /g, (m) => m));
  w.go(11);
  assert.strictEqual(w.snap(10, 5), pristine);
});

test('a text already in the target colour is not written at all', () => {
  const w = makeWorld({ rows: 1000 });
  w.setRich(10, 4, 'Acme Holdings Ltd up', [{ s: 0, e: 17, fg: '#16803c' }]);
  w.setRich(10, 5, 'nothing relevant here', []);
  const s = w.go(10);
  assert.strictEqual(s.cellsWritten, 0);
});

test('formulas are never read for writing or overwritten', () => {
  const w = makeWorld({ rows: 1000 });
  w.setRich(10, 5, 'Acme Holdings Ltd result', [], 0, '=CONCAT("Acme Holdings Ltd"," result")');
  const before = w.snap(10, 5);
  w.go(10);
  w.go(11);
  assert.strictEqual(w.snap(10, 5), before);
  assert.strictEqual(w.cell(10, 5).f, '=CONCAT("Acme Holdings Ltd"," result")');
});

test('a cell turned into a formula after highlighting is not restored over', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  const txt = w.text(10, 5);
  w.sheet.put(10, 5, { v: txt, f: '=A1', rich: w.cell(10, 5).rich });
  w.go(11);
  assert.strictEqual(w.cell(10, 5).f, '=A1');
});

test('user edits are never overwritten: text edited after highlighting is left exactly as typed', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  w.setRich(10, 5, 'My own note about Acme Holdings Ltd', [{ s: 0, e: 2, b: true }]);
  const mine = w.snap(10, 5);
  w.go(11);
  assert.strictEqual(w.snap(10, 5), mine);
  assert.strictEqual(w.text(10, 5), 'My own note about Acme Holdings Ltd');
});

test('a colour the user changed after highlighting is left alone; untouched words are restored', () => {
  const w = makeWorld({ rows: 1000 });
  w.go(10);
  // user recolours the first ACME occurrence to purple
  const c = w.cell(10, 5);
  const idx = c.rich._text.indexOf('ACME');
  const rb = c.rich.copy();
  rb.setTextStyle(idx, idx + 4, new w.env.api.TextStyleBuilder({ b: false, i: false, u: false, s: false, size: 10, family: 'Arial', fg: '#800080' }).build());
  w.sheet.put(10, 5, { v: c.v, f: '', rich: rb.build() });
  w.go(11);
  const left = w.coloured(10, 5);
  assert.deepStrictEqual(left.map((r) => r.fg), ['#800080']);
});

test('original run with no foreground colour (null) is restored to the default colour', () => {
  const w = makeWorld({ rows: 1000 });
  w.setRich(10, 5, 'Acme Holdings Ltd up', [{ s: 0, e: 17, fg: null }]);
  w.go(10);
  assert.strictEqual(w.runs(10, 5)[0].fg, '#16803c');
  w.go(11);
  assert.strictEqual(w.runs(10, 5)[0].fg, '#000000');
});

// ==================================================================================== crash safety
test('failed write: error is reported once, nothing is left half-restored, next row works', () => {
  const w = makeWorld({ rows: 1000, env: { failOnWriteNo: 1 } });
  const pristine = w.snap(10, 5);
  w.go(10);
  const st = J(w.ctx.getStatusForSidebar());
  assert.strictEqual(st.state, 'error');
  assert.match(st.error, /Simulated service failure/);
  assert.strictEqual(w.snap(10, 5), pristine);
  assert.strictEqual(w.ss.toastLog.length, 1);
  w.go(11);
  assert.ok(w.coloured(11, 5).length > 0);
  assert.strictEqual(w.coloured(10, 5).length, 0);
});

test('crash after the snapshot was saved but before the cells were written: next restore is a safe no-op', () => {
  const w = makeWorld({ rows: 1000, env: { failOnWriteNo: 1 } });
  w.go(10);
  const pristine10 = w.snap(10, 4);
  w.env.opts.failOnWriteNo = 0;
  const s = w.go(11);
  assert.strictEqual(w.snap(10, 4), pristine10);
  assert.strictEqual(s.cellsWritten, 2, 'only row 11 may be written');
});

test('settings saved by the old version (sourceCols only) load and migrate without loss', () => {
  const w = makeWorld({ rows: 1000 });
  w.env.props.set('CELLSCOPE_SETTINGS', JSON.stringify({ enabled: true, sourceCols: ['C', 'D'], destCols: ['E', 'F'], companyPhraseLen: 2, tickerPhraseLen: 1, companyColor: '#112233', tickerColor: '#445566', caseInsensitive: false, wholeWord: true }));
  const s = J(w.ctx.getSettings());
  assert.deepStrictEqual([s.companyCols, s.tickerCols, s.destCols, s.companyPhraseLen, s.caseInsensitive, s.companyColor], [['C'], ['D'], ['E', 'F'], 2, false, '#112233']);
  assert.deepStrictEqual(s.sourceCols, ['C', 'D']);
});

test('settings sanitising: bad input never crashes; colours/phrase lengths are clamped; empty destinations allowed', () => {
  const w = makeWorld();
  const s = J(w.ctx.sanitizeSettings({ companyCols: ['b', '1', '$$', 'bb', 'B'], destCols: [], companyPhraseLen: 99, tickerPhraseLen: -3, companyColor: 'red', tickerColor: '#abcdef' }));
  assert.deepStrictEqual(s.companyCols, ['B', 'BB']);
  assert.deepStrictEqual(s.destCols, []);
  assert.strictEqual(s.companyPhraseLen, 3);
  assert.strictEqual(s.tickerPhraseLen, 1);
  assert.strictEqual(s.companyColor, '#16803C');
  assert.strictEqual(s.tickerColor, '#ABCDEF');
  assert.deepStrictEqual(J(w.ctx.sanitizeSettings(null)), J(w.ctx.getDefaultSettings()));
  assert.deepStrictEqual(J(w.ctx.sanitizeSettings('garbage')), J(w.ctx.getDefaultSettings()));
});

test('multiple company and ticker source columns and non-adjacent destinations', () => {
  const w = makeWorld({ rows: 1000 });
  w.sheet.lastCol = 8;
  w.sheet.base = (r) => ({ A: 'Acme Holdings Ltd', B: 'x', C: 'ACME', D: 'filler', E: 'Acme news', F: 'unrelated', G: 'ticker:ACME in G' });
  const s = J(w.ctx.getSettings());
  s.companyCols = ['A']; s.tickerCols = ['C']; s.destCols = ['E', 'G'];
  w.ctx.saveSettingsForSidebar(s);
  w.go(5);
  assert.deepStrictEqual(w.coloured(5, 5).map((r) => r.text), ['Acme']); // phrase len 3 -> prefix "Acme" wins over "Acme Holdings Ltd"? only "Acme" is present
  assert.deepStrictEqual(w.coloured(5, 7).map((r) => r.text), ['ACME']);
  assert.strictEqual(w.coloured(5, 6).length, 0);
});

test('legacy snapshot left by a pre-2.0 version is restored once and the old keys are removed', () => {
  const { OLD_CODE } = require('./world');
  const old = makeWorld({ rows: 1000, code: OLD_CODE });
  const pristine = old.snap(10, 5);
  old.go(10);
  assert.ok(old.coloured(10, 5).length > 0);
  // upgrade: load the new script against the same document
  const fresh = makeWorld({ rows: 1000 });
  for (const [k, v] of old.env.props) fresh.env.props.set(k, v); // same stored document properties
  fresh.sheets[0].edits = old.sheets[0].edits;
  fresh.go(20);
  assert.strictEqual(fresh.snap(10, 5), pristine);
  assert.ok(!fresh.env.props.has('CELLSCOPE_SNAPSHOT'));
  assert.ok(fresh.coloured(20, 5).length > 0);
});
