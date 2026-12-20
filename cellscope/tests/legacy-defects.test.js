'use strict';
/*
 * These tests run the ORIGINAL Code.gs (legacy/Code.gs, unmodified) in the same simulated environment
 * and assert the defects found during the audit. They document root causes; they are expected to PASS
 * (i.e. the defect is present in the old code). The new engine is checked against the same
 * scenarios in engine.test.js.
 */
const test = require('node:test');
const assert = require('node:assert');
const { makeWorld, OLD_CODE } = require('./world');

const J = (x) => JSON.parse(JSON.stringify(x));
const old = (o) => makeWorld(Object.assign({ code: OLD_CODE, rows: 1000 }, o || {}));

test('OLD: hyperlinks are dropped when a cell is highlighted (rich text is rebuilt from scratch)', () => {
  const w = old();
  w.setRich(10, 5, 'Read Acme Holdings Ltd today', [{ s: 5, e: 22, link: 'https://example.com/a' }]);
  w.go(10);
  assert.ok(w.runs(10, 5).every((r) => !r.link), 'expected the link to be lost');
});

test('OLD: restoring a linked cell throws (TextStyleBuilder has no setLinkUrl) and the row stays coloured', () => {
  const w = old();
  w.setRich(10, 5, 'Read Acme Holdings Ltd today', [{ s: 5, e: 22, link: 'https://example.com/a' }]);
  w.go(10);
  w.go(11);
  assert.ok(w.coloured(10, 5).length > 0, 'row 10 should still be coloured because restore failed');
  const st = J(w.ctx.getStatusForSidebar());
  assert.match(st.error || '', /setLinkUrl is not a function/);
});

test('OLD: a long summary makes the snapshot exceed the 9 KB property limit, so nothing is highlighted', () => {
  const w = old();
  let text = '';
  for (let i = 0; i < 400; i++) text += 'Acme Holdings Ltd lorem ipsum dolor sit amet consectetur ';
  w.setRich(10, 5, text, []);
  w.go(10);
  assert.strictEqual(w.coloured(10, 5).length, 0);
  assert.match(J(w.ctx.getStatusForSidebar()).error || '', /Argument too large/);
});

test('OLD: a late event for a previous row highlights that previous row (event payload trusted)', () => {
  const w = old();
  w.go(10);
  w.select(12);
  w.fireStale(11);
  assert.ok(w.coloured(11, 5).length > 0, 'stale row 11 got highlighted while the user is on row 12');
});

test('OLD: "Clear" is undone by the next poll because it deletes the active-row key', () => {
  const w = old();
  w.go(10);
  w.ctx.clearAllHighlightingSilent();
  assert.strictEqual(w.coloured(10, 5).length, 0);
  w.ctx.pollActiveSelectionForSidebar();
  assert.ok(w.coloured(10, 5).length > 0, 'row re-highlighted immediately after Clear');
});

test('OLD: every poll takes the document lock and reads properties even when nothing changed', () => {
  const w = old();
  w.go(10);
  w.env.stats.reset();
  w.ctx.pollActiveSelectionForSidebar();
  const s = w.env.stats.snapshot();
  assert.ok(s.lockOps >= 2);
  assert.ok(s.propReads >= 1);
});
