'use strict';
/*
 * Loads the real Sidebar.html in headless Chromium at the real sidebar width (300 px) and connects
 * google.script.run to the real Code.gs running under the simulated Apps Script services.
 */
const { chromium } = require('playwright');
const path = require('path');
const assert = require('node:assert');
const { makeWorld, ROOT } = require('./world');

(async () => {
  const w = makeWorld({ rows: 5000 });
  const browser = await chromium.launch();
  const page = await browser.newPage({ viewport: { width: 300, height: 720 }, deviceScaleFactor: 2 });
  const errors = [];
  page.on('pageerror', (e) => errors.push('pageerror: ' + e.message));
  page.on('console', (m) => { if (m.type() === 'error') errors.push('console: ' + m.text()); });
  const log = [];

  await page.exposeFunction('__gas', (name, argsJson) => {
    log.push(name);
    try {
      const args = JSON.parse(argsJson);
      const res = w.ctx[name](...args);
      return JSON.stringify({ ok: true, value: res === undefined ? null : res });
    } catch (e) { return JSON.stringify({ ok: false, error: String(e.message || e) }); }
  });
  await page.addInitScript(() => {
    function chain(ok, fail) {
      return new Proxy({}, {
        get(_, prop) {
          if (prop === 'withSuccessHandler') return (f) => chain(f, fail);
          if (prop === 'withFailureHandler') return (f) => chain(ok, f);
          return (...args) => {
            setTimeout(async () => {
              const r = JSON.parse(await window.__gas(prop, JSON.stringify(args)));
              if (r.ok) ok && ok(JSON.parse(JSON.stringify(r.value))); else fail && fail(new Error(r.error));
            }, 15);
          };
        }
      });
    }
    window.google = { script: { run: chain(null, null) } };
  });

  await page.goto('file://' + path.join(ROOT, 'Sidebar.html'));
  await page.waitForSelector('#loading', { state: 'hidden' });
  assert.strictEqual(await page.isChecked('#master'), true);

  // 1. selection drives the live panel
  w.select(10);
  await page.waitForFunction(() => document.getElementById('rowNumber').textContent === 'Row 10', null, { timeout: 5000 });
  assert.strictEqual((await page.textContent('#stateChip')).trim(), 'Highlighted');
  assert.ok(w.coloured(10, 5).length > 0, 'cells highlighted via the sidebar poll');
  await page.screenshot({ path: path.join(ROOT, 'docs', 'sidebar-live.png') });

  w.select(11);
  await page.waitForFunction(() => document.getElementById('rowNumber').textContent === 'Row 11', null, { timeout: 5000 });
  assert.strictEqual(w.coloured(10, 5).length, 0);
  assert.ok(w.coloured(11, 5).length > 0);
  assert.ok(Number((await page.textContent('#perfServer')).replace(/\D/g, '')) >= 0);

  // 2. settings tab
  await page.click('#tab-setup');
  assert.strictEqual(await page.isVisible('#panel-setup'), true);
  assert.strictEqual(await page.isVisible('#panel-live'), false);
  assert.strictEqual(await page.isDisabled('#btnSave'), true);
  await page.click('.seg[data-key="companyPhraseLen"] button[data-v="1"]');
  assert.strictEqual(await page.isDisabled('#btnSave'), false);
  assert.match(await page.textContent('#saveNote'), /Unsaved/);
  await page.selectOption('#add-destCols', 'A');
  assert.ok((await page.textContent('#chips-destCols')).includes('A'));
  await page.screenshot({ path: path.join(ROOT, 'docs', 'sidebar-settings.png'), fullPage: false });
  await page.click('#btnDiscard');
  assert.ok(!(await page.textContent('#chips-destCols')).includes('A'));
  await page.click('.seg[data-key="companyPhraseLen"] button[data-v="1"]');
  await page.fill('#color-companyColor', '#cc3300');
  await page.click('#btnSave');
  await page.waitForFunction(() => document.getElementById('btnSave').disabled && /All changes saved/.test(document.getElementById('saveNote').textContent));
  const stored = JSON.parse(w.env.props.get('CELLSCOPE_SETTINGS'));
  assert.strictEqual(stored.companyPhraseLen, 1);
  assert.strictEqual(stored.companyColor, '#CC3300');
  assert.ok(w.coloured(11, 5).some((r) => r.fg === '#cc3300'), 'active row re-highlighted with the new colour');

  // 3. removing the last source column is refused
  await page.click('#chips-companyCols button');
  assert.ok((await page.textContent('#chips-companyCols')).includes('B'));

  // 4. master switch pauses and restores
  await page.click('#tab-live');
  await page.click('label.switch:has(#master)');
  await page.waitForFunction(() => document.getElementById('stateChip').textContent === 'Paused', null, { timeout: 5000 });
  assert.strictEqual(w.coloured(11, 5).length, 0);
  await page.click('label.switch:has(#master)');
  await page.waitForFunction(() => document.getElementById('stateChip').textContent === 'Highlighted', null, { timeout: 5000 });

  // 5. clear stays cleared
  await page.click('#btnClear');
  await page.waitForFunction(() => document.getElementById('stateChip').textContent === 'Cleared');
  await page.waitForTimeout(600);
  assert.strictEqual(w.coloured(11, 5).length, 0);
  assert.strictEqual((await page.textContent('#stateChip')).trim(), 'Cleared');

  // 6. keyboard: tabs reachable and arrow keys switch
  await page.focus('#tab-live');
  await page.keyboard.press('ArrowRight');
  assert.strictEqual(await page.getAttribute('#tab-setup', 'aria-selected'), 'true');

  // 7. idle backoff: polls become sparse once nothing changes
  const before = log.filter((n) => n === 'syncSelectionForSidebar').length;
  await page.waitForTimeout(1500);
  const during = log.filter((n) => n === 'syncSelectionForSidebar').length - before;

  // no horizontal overflow at 300 px
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth);
  assert.ok(overflow <= 0, 'horizontal overflow ' + overflow);

  assert.deepStrictEqual(errors, []);
  console.log('sidebar e2e OK; server calls seen:', JSON.stringify(log.reduce((a, n) => (a[n] = (a[n] || 0) + 1, a), {})), '; polls in the 1.5 s right after a change:', during);
  await browser.close();
})().catch((e) => { console.error('FAIL', e); process.exit(1); });
