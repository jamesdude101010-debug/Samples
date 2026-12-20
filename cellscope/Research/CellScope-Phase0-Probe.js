/* CellScope Phase 0 probe. READ-ONLY: it observes the page and prints findings. It changes nothing.
 * HOW: open a Google Sheet, press F12 -> Console, paste this whole file, press Enter.
 *   1. __probe.snapshot()   -> structure report (canvases, editable elements, ARIA, name-box candidates).
 *   2. __probe.start()      -> then click a cell, press Arrow keys a few times, scroll, press F2 / Enter to open the editor.
 *   3. __probe.stop()       -> prints a summary. Run  copy(__probe.export())  and send me the text.
 * If Chrome asks, type "allow pasting" first. Nothing is sent anywhere. */
(function () {
  const P = (window.__probe = {});
  const rect = (el) => { const r = el.getBoundingClientRect(); return [Math.round(r.left), Math.round(r.top), Math.round(r.width), Math.round(r.height)]; };
  const desc = (el) => {
    if (!el || !el.tagName) return String(el);
    let s = el.tagName.toLowerCase();
    if (el.id) s += '#' + el.id;
    if (el.classList && el.classList.length) s += '.' + Array.from(el.classList).slice(0, 4).join('.');
    return s;
  };
  const chain = (el) => { const a = []; for (let e = el; e && a.length < 6; e = e.parentElement) a.push(desc(e)); return a.join(' < '); };
  const visible = (el) => { const r = el.getBoundingClientRect(); return r.width > 0 && r.height > 0; };

  P.snapshot = function () {
    const out = { url: location.pathname.slice(0, 40), dpr: devicePixelRatio, viewport: [innerWidth, innerHeight], zoomHint: Math.round((outerWidth / innerWidth) * 100) / 100 };
    out.canvases = Array.from(document.querySelectorAll('canvas')).filter(visible).map((c) => ({ rect: rect(c), size: [c.width, c.height], chain: chain(c) }));
    out.svgCount = document.querySelectorAll('svg').length;
    out.editable = Array.from(document.querySelectorAll('[contenteditable=""],[contenteditable="true"],[contenteditable="plaintext-only"],textarea,input')).map((e) => ({
      el: desc(e), visible: visible(e), rect: rect(e), role: e.getAttribute('role'), aria: e.getAttribute('aria-label'), value: ((e.value !== undefined ? e.value : e.textContent) || '').slice(0, 40), chain: chain(e)
    }));
    out.roles = {};
    ['grid', 'gridcell', 'row', 'columnheader', 'rowheader', 'textbox', 'status', 'alert'].forEach((r) => { out.roles[r] = document.querySelectorAll('[role="' + r + '"]').length; });
    out.liveRegions = Array.from(document.querySelectorAll('[aria-live]')).map((e) => ({ el: desc(e), live: e.getAttribute('aria-live'), rect: rect(e), text: (e.textContent || '').slice(0, 80) }));
    out.nameBoxCandidates = Array.from(document.querySelectorAll('input,[contenteditable]')).filter((e) => /^[A-Z]{1,3}[0-9]{1,7}(:[A-Z]{1,3}[0-9]{1,7})?$/.test(((e.value !== undefined ? e.value : e.textContent) || '').trim())).map((e) => ({ el: desc(e), text: (e.value || e.textContent).trim(), rect: rect(e) }));
    out.iframes = Array.from(document.querySelectorAll('iframe')).map((f) => ({ el: desc(f), rect: rect(f), visible: visible(f) }));
    out.domNodeCount = document.getElementsByTagName('*').length;
    return out;
  };

  const log = [];
  let mo = null, t0 = 0;
  const push = (type, detail) => log.push({ t: Math.round((performance.now() - t0) * 10) / 10, type, detail });
  P.start = function () {
    log.length = 0; t0 = performance.now();
    P.stop();
    const seen = new Map();
    mo = new MutationObserver((muts) => {
      const agg = {};
      muts.forEach((m) => {
        const k = m.type + ':' + desc(m.target) + (m.attributeName ? '@' + m.attributeName : '');
        agg[k] = (agg[k] || 0) + 1;
      });
      const keys = Object.keys(agg).slice(0, 12);
      if (keys.length) push('mutations', keys.map((k) => k + ' x' + agg[k]));
    });
    mo.observe(document.body, { subtree: true, childList: true, attributes: true, characterData: true, attributeFilter: ['style', 'class', 'aria-label', 'aria-activedescendant', 'aria-selected', 'hidden', 'contenteditable'] });
    P._h = function (e) {
      const d = { target: desc(e.target) };
      if (e.type === 'keydown') d.key = e.key;
      push(e.type, d);
      // 0 / 50 / 150 ms later: where is the focused element and what changed in editable/ARIA text?
      [0, 50, 150].forEach((ms) => setTimeout(() => {
        const a = document.activeElement;
        push('after+' + ms, { active: desc(a), rect: a ? rect(a) : null, nameBox: P.snapshot().nameBoxCandidates.map((n) => n.text + '@' + n.rect.join(',')), live: Array.from(document.querySelectorAll('[aria-live]')).map((x) => (x.textContent || '').slice(0, 60)).filter(Boolean) });
      }, ms));
    };
    ['keydown', 'mousedown', 'scroll', 'wheel', 'focusin'].forEach((ev) => document.addEventListener(ev, P._h, true));
    return 'probe running: click cells, use arrows, scroll, open the editor, then run __probe.stop()';
  };
  P.stop = function () {
    if (mo) { mo.disconnect(); mo = null; }
    if (P._h) ['keydown', 'mousedown', 'scroll', 'wheel', 'focusin'].forEach((ev) => document.removeEventListener(ev, P._h, true));
    return log.length + ' records captured; run copy(__probe.export())';
  };
  P.export = function () { return JSON.stringify({ snapshot: P.snapshot(), log: log.slice(0, 400) }, null, 1); };
  console.log('CellScope probe ready: __probe.snapshot(), __probe.start(), __probe.stop(), copy(__probe.export())');
})();
