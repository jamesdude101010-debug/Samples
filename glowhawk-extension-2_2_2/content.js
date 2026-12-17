(() => {
  if (window.__glowhawk?.alive()) return;
  const G = globalThis.GlowHawk;
  const NAME = 'glowhawk-' + Math.random().toString(36).slice(2, 8);
  const MAX = 20000, SLICE_MS = 12;
  const MODES = ['card', 'table'], TYPES = ['company', 'ticker'];
  const SKIP = 'script,style,noscript,template,textarea,select,option,iframe,canvas,svg';
  const EDITABLE = 'input:not([type=checkbox]):not([type=radio]),textarea,[contenteditable]:not([contenteditable=false])';
  const EDITOR = '.cell-pop.cell-editor .cell-edit-input, [role="dialog"] .cell-edit-input';

  const records = new Map();   // card or row element -> { mode, matches, terms, sig, complete }
  const dirty = new Map();     // element -> true when it must be rebuilt even if its text is unchanged
  const lastText = new WeakMap();   // source cell text from before inline editing
  const editors = new WeakMap();    // editor input -> { label, row }
  const highlights = new Map();
  let cfg, active = [], errors = {}, style, observer, timer, pending, worker, mirrorResizeObserver;
  let structural = false, total = 0, cost = 0, seq = 0, clicked = null, clickedAt = -1, editor = null, lastSelected = [], phase = 'idle';
  let recent = [], recentAt = [];   // the last rows that were selected, and their positions in the table
  let mirror = null;                // the transparent text layer over the open editor's textarea
  let edited = null;                // the row whose editor just closed, kept until a row is selected again
  const ours = new WeakSet();       // elements created by this script, ignored by the observer
  // Diagnostics. Off unless the page's <html> has data-glowhawk-debug (set it from the DevTools console).
  const dbg = (...args) => { if (document.documentElement.dataset.glowhawkDebug) console.log('[GlowHawk debug]', ...args); };
  const rowInfo = r => !r ? null : `data-i=${r.dataset.i} rn=${r.querySelector(cfg.table.rowNumber)?.textContent.trim()} connected=${r.isConnected} selected=${r.matches(cfg.table.selected)}`;

  const selectorOf = mode => cfg[mode][mode === 'card' ? 'card' : 'row'];
  const own = (root, selector, mode) => selector.trim()
    ? [...root.querySelectorAll(selector)].filter(el => el.closest(selectorOf(mode)) === root) : [];

  // ---- Text extraction ----
  // Splits an element into runs of inline text, keeping each character's node and offsets.
  function blocks(root, boundary) {
    const out = [];
    let block;
    const reset = () => { block = { text: '', nodes: [], starts: [], ends: [] }; };
    const flush = () => { if (block.text.trim()) out.push(block); reset(); };
    const walk = node => {
      if (node.nodeType === 3) return addText(block, node.data, node);
      if (node.nodeType !== 1 || node.matches(SKIP) || node.isContentEditable) return;
      if (node !== root && boundary && node.matches(boundary)) return; // a nested record owns its own text
      if (node.tagName === 'BR') return flush();
      const display = getComputedStyle(node).display;
      if (display === 'none') return;
      const isBlock = !/^(inline|contents|ruby)/.test(display);
      if (isBlock) flush();
      node.childNodes.forEach(walk);
      if (isBlock) flush();
    };
    reset();
    walk(root);
    flush();
    return out;
  }

  function addText(block, data, node) {
    for (const m of data.matchAll(/\P{M}\p{M}*|\p{M}+/gu)) {
      let c = m[0];
      if (/^[\u00AD\u200B\u2060\uFEFF]+$/.test(c)) continue;
      if (/^\s$/.test(c)) {
        if (!block.text || block.text.endsWith(' ')) continue;
        c = ' ';
      } else c = G.fold(c);
      for (let i = 0; i < c.length; i++) {
        block.nodes.push(node);
        block.starts.push(m.index);
        block.ends.push(m.index + m[0].length);
      }
      block.text += c;
    }
  }

  // Original casing is needed only for the "capitals only" ticker option.
  const isCaps = (block, a, b) => {
    for (let i = a; i < b; i++) {
      const s = block.nodes[i].data ?? block.nodes[i].value;
      const c = s.slice(block.starts[i], block.ends[i]);
      if (c !== c.toUpperCase()) return false;
    }
    return true;
  };
  const search = (block, terms, mode) => G.find(block.text, terms)
    .filter(([a, b, type]) => type !== 'ticker' || !cfg[mode].capsTicker || isCaps(block, a, b));

  function valueText(el) {
    if (el.matches('input,textarea')) return el.type === 'password' ? '' : el.value;
    if (el.isContentEditable || el.querySelector(EDITABLE)) return lastText.get(el) || '';
    const text = blocks(el).map(b => b.nodes.length ? rawText(b) : '').join(' ');
    lastText.set(el, text);
    return text;
  }
  // Rebuilds the visible source string from the nodes, keeping its original casing.
  function rawText({ text, nodes, starts, ends }) {
    let out = '';
    for (let i = 0; i < text.length; i++) {
      if (i && nodes[i] === nodes[i - 1] && starts[i] === starts[i - 1]) continue;
      out += text[i] === ' ' ? ' ' : nodes[i].data.slice(starts[i], ends[i]);
    }
    return out;
  }

  // ---- What each record contains ----
  function cardParts(card) {
    const c = cfg.card;
    const keys = own(card, c.key, 'card');
    const valueOf = name => {
      const wanted = name.trim().toLowerCase();
      if (!wanted) return null;
      const same = keys.filter(k => k.textContent.trim().replace(/:$/, '').toLowerCase() === wanted);
      const key = same.find(k => !k.closest('details')) || same[0]; // the main block wins over expanded metadata
      return key?.nextElementSibling?.matches(c.value) ? key.nextElementSibling : null;
    };
    const company = valueOf(c.companyKey), ticker = valueOf(c.tickerKey);
    const targets = [...own(card, c.title, 'card'), ...c.summaryKey.split(',').map(valueOf)].filter(Boolean);
    return { companies: company ? [company] : [], tickers: ticker ? [ticker] : [], targets };
  }

  function rowParts(row) {
    const t = cfg.table;
    const companies = own(row, t.company, 'table'), tickers = own(row, t.ticker, 'table');
    const targets = [...own(row, t.title, 'table'), ...own(row, t.summary, 'table')];
    if (t.highlightSources) targets.push(...companies, ...tickers);
    return { companies, tickers, targets };
  }

  // ---- Highlight bookkeeping ----
  function drop(el) {
    if (editor) dbg('drop records of', el.isConnected ? 'connected' : 'DISCONNECTED', el.matches?.(cfg.table.row) ? rowInfo(el) : el.tagName, 'matches:', records.get(el)?.matches.length ?? 0);
    for (const { range, key } of records.get(el)?.matches ?? []) { highlights.get(key).delete(range); total--; }
    records.delete(el);
  }

  const signature = el => el.textContent + '\u0000' + [...el.querySelectorAll('input,textarea')].map(i => i.value).join('\u0000');
  const intact = record => record.matches.every(m => m.range.startContainer.isConnected && m.range.toString() === m.text);

  function build(el, mode, force) {
    const sig = signature(el), old = records.get(el);
    if (!force && old && old.sig === sig && intact(old)) return;
    drop(el);
    const parts = mode === 'card' ? cardParts(el) : rowParts(el);
    const companies = parts.companies.map(valueText), tickers = parts.tickers.map(valueText);
    const terms = G.unique([...tickers.flatMap(G.tickerTerms), ...companies.flatMap(n => G.companyTerms(n, cfg[mode]))]);
    const record = { mode, terms, sig, matches: [], complete: companies.some(s => s.trim()) && tickers.some(s => s.trim()) };
    records.set(el, record);
    if (!terms.length) return;
    for (const target of new Set(parts.targets)) {
      for (const block of blocks(target, selectorOf(mode))) {
        for (const [a, b, type] of search(block, terms, mode)) {
          if (total >= MAX) return;
          const range = document.createRange();
          range.setStart(block.nodes[a], block.starts[a]);
          range.setEnd(block.nodes[b - 1], block.ends[b - 1]);
          const key = `${mode}-${type}`;
          highlights.get(key).add(range);
          record.matches.push({ range, key, text: range.toString() });
          total++;
        }
      }
    }
  }

  // ---- Floating editor ----
  // Read-only: the textarea and its events are never changed, and nothing is drawn over it. The editor is only used to
  // find which row it belongs to, so that row keeps the highlights of its own cells while it is edited.
  const norm = text => text.replace(/\s+/g, ' ').trim();
  const rowsNow = () => [...document.querySelectorAll(cfg.table.row)];

  // Remembers which rows were selected. Called while no editor is open, because opening one may remove the selection.
  function remember() {
    const t = cfg.table;
    const now = [...new Set([...document.querySelectorAll(t.selected)].map(el => el.closest(t.row)).filter(Boolean))];
    if (!now.length || (now.length === recent.length && now.every((row, i) => row === recent[i]))) return;
    const rows = rowsNow();
    recent = now;
    recentAt = now.map(row => rows.indexOf(row));
  }

  // The row an editor belongs to. Each step is only a candidate: where the editor's starting text is known, a row is
  // accepted only if one of its title or summary cells holds exactly that text.
  function resolveRow(label, number, initial) {
    const t = cfg.table, rows = rowsNow();
    const holds = row => !!initial && [...own(row, t.title, 'table'), ...own(row, t.summary, 'table')].some(c => norm(c.textContent) === norm(initial));
    // 1. The row number shown in the editor title, read from the row-number cell. It is not the same as data-i.
    if (number && t.rowNumber.trim()) {
      const byNumber = rows.find(r => r.querySelector(t.rowNumber)?.textContent.replace(/\D/g, '') === number);
      dbg('resolveRow: by displayed number', number, byNumber ? 'accepted ' + rowInfo(byNumber) : 'no row has that number');
      if (byNumber) return byNumber;
    }
    // 2. Rows seen before the editor opened (double-clicked, then selected), as elements, then by position if the page rebuilt them.
    const hinted = [clicked, ...recent].filter(r => r?.isConnected && rows.includes(r));
    const byHint = hinted.find(holds) || [clickedAt, ...recentAt].map(i => rows[i]).find(r => r && holds(r));
    if (byHint) { dbg('resolveRow: by hint', rowInfo(byHint)); return byHint; }
    // 3. The only row whose cell matches the editor's starting text.
    const same = initial ? rows.filter(holds) : [];
    if (same.length === 1) { dbg('resolveRow: only row holding the starting text', rowInfo(same[0])); return same[0]; }
    // 4. No text to compare: the double-clicked row, or the single row that was selected.
    return hinted[0] || (recent.length === 1 && rows[recentAt[0]]?.isConnected ? rows[recentAt[0]] : null) || null;
  }

  // Every change of editor goes through here, so the row that was being edited is remembered when its editor closes.
  function setEditor(next) {
    if (editor?.row && !next) { edited = editor.row; dbg('editor closed; keeping', rowInfo(edited)); }
    else if (next) edited = null;
    editor = next;
  }

  function findEditor() {
    if (!active.includes('table')) return null;
    const input = document.querySelector(EDITOR);
    if (!input) return null;
    const dialog = input.closest('.cell-pop, [role="dialog"]');
    // The heading names the column; the textarea's aria-label ("llm_summary, row 26002") names the field and row number.
    const head = dialog?.querySelector('.cell-pop-head');
    const label = input.getAttribute('aria-label') || head?.textContent || '';
    const field = (head?.querySelector('strong')?.textContent || label.split(/[,·]/)[0]).trim();
    const known = editors.get(input);
    if (known?.label === label && known.row?.isConnected) return { input, ...known };
    const number = label.match(/\brow\s+([\d,]+)/i)?.[1].replace(/,/g, '') || (head?.textContent.match(/\brow\s+([\d,]+)/i)?.[1].replace(/,/g, ''));
    // The text the editor opened with is kept, so a row rebuilt by the page can be found again after typing.
    const initial = known?.label === label ? known.initial : input.value;
    const found = { label, row: resolveRow(label, number, initial), field, number, initial };
    dbg('editor opened:', { field, number, label, row: rowInfo(found.row), ranges: total });
    if (!found.row) dbg('editor row NOT identified; nothing will be highlighted for it');
    editors.set(input, found);
    return { input, ...found };
  }

  // ---- Highlights inside the editor's textarea ----
  // A textarea cannot show highlights, and its text is never touched. Instead a mirror <div> sits over it, outside the
  // textarea, holding a copy of the textarea's current value as ONE text node. The ranges are computed on that node and
  // registered with the same CSS Custom Highlight API as the cells, so no markup is built and no text is rewritten.
  // The mirror's own text is transparent: only highlighted words are drawn (background plus text), exactly over the
  // textarea's words, because the mirror copies the textarea's font, padding, border, width, wrapping and scroll.
  const COPY = ['font-family', 'font-size', 'font-weight', 'font-style', 'font-variant', 'font-stretch', 'font-kerning',
    'font-feature-settings', 'font-variation-settings', 'font-size-adjust', 'letter-spacing', 'word-spacing', 'line-height',
    'text-transform', 'text-indent', 'text-align', 'text-rendering', 'tab-size', 'direction', 'writing-mode', 'white-space',
    'overflow-wrap', 'word-break', 'hyphens', 'padding-top', 'padding-right', 'padding-bottom', 'padding-left'];
  const INVISIBLE = /[\u00AD\u200B\u2060\uFEFF]/g;

  // The company and ticker terms of one row, built the same way as for its cells.
  function termsFor(row) {
    const parts = rowParts(row);
    return G.unique([...parts.tickers.map(valueText).flatMap(G.tickerTerms),
      ...parts.companies.map(valueText).flatMap(name => G.companyTerms(name, cfg.table))]);
  }

  function clearRanges(m) {
    for (const { range, key } of m.ranges) highlights.get(key)?.delete(range);
    m.ranges = [];
  }

  function removeMirror() {
    if (!mirror) return;
    dbg('mirror removed; ranges dropped:', mirror.ranges.length);
    cancelAnimationFrame(mirror.frame);
    mirrorResizeObserver?.disconnect();
    mirrorResizeObserver = null;
    clearRanges(mirror);
    mirror.el.remove();
    mirror = null;
  }

  // True when the text area sits on a light background (an unpainted page counts as white).
  function lightBackground(el) {
    for (let n = el; n?.nodeType === 1; n = n.parentElement) {
      const c = getComputedStyle(n).backgroundColor.match(/[\d.]+/g);
      if (c && c.length >= 3 && (c[3] === undefined || +c[3] > 0.5)) return 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2] > 150;
    }
    return true;
  }

  // The mirror lives in the document root and uses viewport coordinates from getBoundingClientRect().
  // This avoids mixing viewport coordinates with a positioned/transformed popup's local coordinate system.
  // A scale derived from the rendered/layout dimensions keeps ordinary CSS scale/zoom transforms aligned.
  function layout(m) {
    const { input, el } = m, cs = getComputedStyle(input);
    const mount = document.documentElement;
    if (el.parentNode !== mount) mount.append(el);
    // Put the mirror in the browser's top layer when supported. A normal fixed-position
    // descendant can still be displaced by transforms/zoom on <html> or <body>; the
    // top layer escapes those ancestor coordinate systems while retaining viewport coords.
    if (!m.topLayer && typeof el.showPopover === 'function') {
      try {
        el.setAttribute('popover', 'manual');
        el.showPopover();
        m.topLayer = true;
      } catch (error) { dbg('top-layer mirror unavailable; using fixed fallback', error); }
    }
    const r = input.getBoundingClientRect();
    const px = name => parseFloat(cs.getPropertyValue(name)) || 0;
    let matrix;
    // getBoxQuads gives the actual transformed border-box corners, so scale, rotation and skew
    // are represented by one affine matrix rather than approximated from the bounding rectangle.
    const quad = input.getBoxQuads?.({ box: 'border' })?.[0];
    if (quad && input.offsetWidth && input.offsetHeight) {
      const a = (quad.p2.x - quad.p1.x) / input.offsetWidth;
      const b = (quad.p2.y - quad.p1.y) / input.offsetWidth;
      const c = (quad.p4.x - quad.p1.x) / input.offsetHeight;
      const d = (quad.p4.y - quad.p1.y) / input.offsetHeight;
      matrix = `matrix(${a},${b},${c},${d},${quad.p1.x},${quad.p1.y})`;
    } else {
      const sx = input.offsetWidth > 0 ? r.width / input.offsetWidth : 1;
      const sy = input.offsetHeight > 0 ? r.height / input.offsetHeight : 1;
      matrix = `matrix(${sx},0,0,${sy},${r.left},${r.top})`;
    }
    // A visible scrollbar narrows the textarea's text area; mirror the textarea's inner text width.
    const bar = Math.max(0, input.offsetWidth - input.clientWidth - px('border-left-width') - px('border-right-width'));
    const css = `position:fixed;left:0;top:0;width:${input.offsetWidth}px;height:${input.offsetHeight}px;` +
      `margin:0;box-sizing:border-box;border:solid transparent;border-width:${cs.borderTopWidth} ${cs.borderRightWidth} ${cs.borderBottomWidth} ${cs.borderLeftWidth};` +
      COPY.map(name => `${name}:${name === 'padding-right' ? `${px('padding-right') + bar}px` : cs.getPropertyValue(name)}`).join(';') +
      `;overflow:hidden;color:transparent;background:none;text-shadow:none;pointer-events:none;user-select:none;` +
      `z-index:2147483647;transform:${matrix};transform-origin:top left;opacity:1;visibility:visible;display:block;float:none;outline:0;margin:0;inset:auto;min-width:0;min-height:0;max-width:none;max-height:none;` +
      `mix-blend-mode:${lightBackground(input) ? 'multiply' : 'normal'}`;
    if (m.css !== css) {
      el.style.cssText = css;
      m.css = css;
      dbg('mirror geometry', { topLayer: m.topLayer, rect: { left: r.left, top: r.top, width: r.width, height: r.height }, layout: { width: input.offsetWidth, height: input.offsetHeight, clientWidth: input.clientWidth, clientHeight: input.clientHeight }, matrix });
    }
    if (el.scrollTop !== input.scrollTop) el.scrollTop = input.scrollTop;
    if (el.scrollLeft !== input.scrollLeft) el.scrollLeft = input.scrollLeft;
  }

  // Finds the matches in the mirror's text node. A range is kept only if it sits inside that node and its text, read back
  // from the DOM, is matched in full by the terms of its own type. Anything else is skipped rather than highlighted.
  function paint(m) {
    clearRanges(m);
    const terms = termsFor(m.row);
    m.painted = m.row;
    if (!terms.length || !m.node) return;
    let skipped = 0;
    for (const block of blocks(m.el)) {
      for (const [a, b, type] of search(block, terms, 'table')) {
        const first = block.nodes[a], last = block.nodes[b - 1];
        if (first !== m.node || last !== m.node) { skipped++; continue; }
        const range = document.createRange();
        range.setStart(first, block.starts[a]);
        range.setEnd(last, block.ends[b - 1]);
        const shown = G.fold(range.toString().replace(INVISIBLE, ''));
        const check = G.find(shown, terms.filter(t => t.type === type));
        if (check.length !== 1 || check[0][0] !== 0 || check[0][1] !== shown.length) { skipped++; dbg('range rejected:', JSON.stringify(range.toString())); continue; }
        const key = `edit-${type}`;
        highlights.get(key)?.add(range);
        m.ranges.push({ range, key, text: range.toString() });
      }
    }
    dbg('editor highlights:', m.ranges.map(r => r.key.slice(5) + ':' + JSON.stringify(r.text)), skipped ? `skipped ${skipped}` : '');
  }

  function refreshMirror() {
    const m = mirror, value = m.input.value;
    if (value !== m.value) {          // new text: a fresh node, so no range can outlive the text it was made for
      m.value = value;
      clearRanges(m);
      m.node = document.createTextNode(value);
      m.el.replaceChildren(m.node, m.tail);
      m.painted = null;
    }
    layout(m);
    if (m.painted !== m.row) paint(m);
  }

  // Coalesce input, scroll, resize and observer notifications into one animation frame.
  // There is no permanent requestAnimationFrame polling loop while the editor is idle.
  function scheduleMirror() {
    if (!mirror || mirror.frame) return;
    mirror.frame = requestAnimationFrame(() => {
      if (!mirror) return;
      mirror.frame = 0;
      if (!alive()) return;
      if (!mirror.input.isConnected) return removeMirror();
      refreshMirror();
    });
  }

  // Keeps the mirror matched to the editor that is open, and removes it when the editor goes.
  function syncMirror() {
    const want = editor?.row && editor.input.isConnected ? editor : null;
    if (!want) return removeMirror();
    if (mirror && mirror.input !== want.input) removeMirror();
    if (!mirror) {
      const el = document.createElement('div'), tail = document.createElement('span');
      tail.textContent = '\u200b';      // keeps a trailing new line scrollable exactly like the textarea
      el.setAttribute('aria-hidden', 'true');
      el.setAttribute('data-glowhawk-mirror', '');
      ours.add(el); ours.add(tail);
      mirror = { input: want.input, el, tail, node: null, value: null, css: '', row: null, painted: null, ranges: [], frame: 0, topLayer: false };
      mirrorResizeObserver = typeof ResizeObserver === 'function' ? new ResizeObserver(scheduleMirror) : null;
      mirrorResizeObserver?.observe(want.input);
      const popup = want.input.closest('.cell-pop, [role="dialog"]');
      if (popup) mirrorResizeObserver?.observe(popup);
      dbg('mirror created for', want.field, 'row', want.number);
    }
    mirror.row = want.row;
    refreshMirror();
  }

  // ---- Deciding what to process ----
  function selectedRows() {
    const t = cfg.table;
    // Stay on the edited row until the editor closes, even if the page drops or moves the selected class.
    if (editor) return editor.row ? [editor.row] : recent.filter(r => r.isConnected);
    const rows = new Set([...document.querySelectorAll(t.selected)].map(el => el.closest(t.row)).filter(Boolean));
    // Some pages drop the selected class while a cell is edited in place.
    if (!rows.size) for (const row of lastSelected) if (row.isConnected && row.querySelector(EDITABLE)) rows.add(row);
    // Some pages also leave nothing selected once the edit is saved or cancelled: the edited row keeps its highlights
    // until the page (or the user) selects a row again.
    if (!rows.size && edited?.isConnected) rows.add(edited); else if (rows.size) edited = null;
    return [...rows];
  }

  function refreshMembership() {
    for (const mode of active) {
      const t = cfg.table;
      const list = mode === 'card' ? [...document.querySelectorAll(cfg.card.card)]
        : t.selectedOnly ? selectedRows() : [...document.querySelectorAll(t.row)];
      if (mode === 'table') lastSelected = t.selectedOnly ? list : [];
      const wanted = new Set(list);
      for (const [el, record] of records) if (record.mode === mode && !wanted.has(el)) { drop(el); dirty.delete(el); }
      for (const el of list) if (!records.has(el) && !dirty.has(el)) dirty.set(el, true);
    }
  }

  const modeOf = el => active.find(mode => el.matches(selectorOf(mode)));

  // Works in short slices so large tables never freeze the page.
  function work() {
    worker = null;
    if (!alive()) return;
    const began = performance.now();
    for (const [el, force] of dirty) {
      dirty.delete(el);
      const mode = el.isConnected && modeOf(el);
      if (mode) build(el, mode, force); else drop(el);
      if (performance.now() - began > SLICE_MS) { worker = setTimeout(work); break; }
    }
    cost = performance.now() - began;
    if (!worker) phase = 'idle';
  }

  function run() {
    pending = null;
    if (!alive()) return;
    setEditor(findEditor());
    syncMirror();
    if (!editor && active.includes('table')) remember();
    if (structural) { structural = false; refreshMembership(); }
    if (!worker) work();
  }

  function schedule() {
    phase = 'working';
    pending ||= setTimeout(run, Math.min(600, Math.max(40, cost * 4)));
  }

  const mark = (el, force) => dirty.set(el, force || dirty.get(el) || false);

  function onMutations(list) {
    let changed = false, popup = false;
    for (const m of list) {
      const el = m.target.nodeType === 1 ? m.target : m.target.parentElement;
      if (!el || el === style || ours.has(el) || ours.has(el.parentElement)) continue;
      if (m.type === 'childList') {
        const nodes = [...m.addedNodes, ...m.removedNodes];
        if (nodes.length && nodes.every(n => n === style || ours.has(n))) continue;
        if (nodes.some(n => n.nodeType === 1 && (n.matches?.(EDITOR) || n.querySelector?.(EDITOR) || n.contains?.(mirror?.input)))) popup = true;
      }
      changed = true;
      if (m.type !== 'characterData') structural = true;
      let inside = false;
      for (const mode of active) {
        const record = el.closest(selectorOf(mode));
        if (record) { inside = true; if (records.has(record)) mark(record, true); }
      }
      // A change above the records (tab shown, class toggled): recheck the ones underneath.
      if (!inside && m.type === 'attributes') for (const record of records.keys()) if (el.contains(record)) mark(record);
    }
    // An editor that has just opened or closed is followed at once, so its words never show unhighlighted for a moment.
    if (popup && active.includes('table')) { setEditor(findEditor()); syncMirror(); }
    if (mirror && changed) scheduleMirror();
    if (changed) schedule();
  }

  // ---- Events (listen only; nothing is prevented or stopped) ----
  const onSelect = () => { if (active.includes('table') && cfg.table.selectedOnly) { structural = true; schedule(); } };
  const onDouble = e => {
    if (!active.includes('table')) return;
    clicked = e.target.closest?.(cfg.table.row) ?? null;
    clickedAt = clicked ? rowsNow().indexOf(clicked) : -1;
  };
  const onInput = e => {
    if (mirror && e.target === mirror.input) scheduleMirror();
    for (const mode of active) {
      const record = e.target.closest?.(selectorOf(mode));
      if (records.has(record)) { mark(record); schedule(); }
    }
  };
  function recheck() {
    if (!alive() || document.hidden) return;
    for (const el of records.keys()) mark(el);
    structural = true;
    schedule();
  }
  const onMirrorScroll = () => scheduleMirror();
  const onViewportChange = () => scheduleMirror();
  const LISTEN = [['click', onSelect], ['keyup', onSelect], ['focusin', onSelect], ['dblclick', onDouble],
    ['input', onInput], ['change', onInput], ['scroll', onMirrorScroll], ['visibilitychange', recheck]];

  function stop() {
    observer?.disconnect();
    mirrorResizeObserver?.disconnect();
    mirrorResizeObserver = null;
    window.removeEventListener('resize', onViewportChange, true);
    window.removeEventListener('scroll', onViewportChange, true);
    clearInterval(timer);
    clearTimeout(pending);
    clearTimeout(worker);
    pending = worker = editor = edited = null;
    removeMirror();
    for (const [type, fn] of LISTEN) document.removeEventListener(type, fn, true);
    records.clear();
    dirty.clear();
    highlights.clear();
    for (const mode of [...MODES, 'edit']) for (const type of TYPES) CSS.highlights.delete(`${NAME}-${mode}-${type}`);
    style?.remove();
    total = 0;
    active = [];
    lastSelected = [];
    recent = [];
    recentAt = [];
    clicked = null;
    clickedAt = -1;
    phase = 'idle';
  }

  function alive() {
    if (chrome.runtime?.id) return true;
    stop(); // the extension was reloaded or removed
    return false;
  }

  function start() {
    stop();
    errors = {};
    if (!cfg.enabled) return;
    active = MODES.filter(mode => {
      if (!cfg[mode].on) return false;
      for (const key of G.SELECTORS[mode]) {
        const selector = cfg[mode][key];
        try {
          if (selector.trim()) document.querySelector(selector);
          else if (['card', 'row', 'selected'].includes(key)) throw 0;
        } catch { errors[mode] = `Check the “${key}” selector. It isn’t valid CSS.`; return false; }
      }
      return true;
    });
    if (!active.length) return;
    style = document.createElement('style');
    // Floating editor highlights use their own appearance settings, independent of table-cell colours.
    const kinds = [...active.map(mode => [mode, mode]), ...(active.includes('table') ? [['edit', 'popupAppearance']] : [])];
    style.textContent = kinds.flatMap(([mode, from]) => TYPES.map((type, priority) => {
      const highlight = new Highlight();
      highlight.priority = priority; // tickers sit above company names
      highlights.set(`${mode}-${type}`, highlight);
      CSS.highlights.set(`${NAME}-${mode}-${type}`, highlight);
      const look = G.paint(cfg[from], type);
      return `::highlight(${NAME}-${mode}-${type}){background-color:${look.background};color:${look.color};text-decoration:${look.line}}`;
    })).join('');
    document.documentElement.append(style);
    observer = new MutationObserver(onMutations);
    observer.observe(document.documentElement, { subtree: true, childList: true, characterData: true, attributes: true });
    for (const [type, fn] of LISTEN) document.addEventListener(type, fn, { capture: true, passive: true });
    window.addEventListener('resize', onViewportChange, true);
    window.addEventListener('scroll', onViewportChange, true);
    // Catches values changed by script, which fire no event.
    timer = setInterval(recheck, Math.min(3600, Math.max(1, cfg.interval)) * 1000);
    structural = true;
    run();
  }

  function status() {
    const modes = {};
    for (const mode of MODES) {
      const list = [...records].filter(([, r]) => r.mode === mode);
      const sample = list.find(([, r]) => r.terms.length)?.[1];
      modes[mode] = {
        records: list.length, error: errors[mode] || '',
        matches: list.reduce((sum, [, r]) => sum + r.matches.length, 0),
        incomplete: list.filter(([, r]) => !r.complete).length,
        phrases: sample ? sample.terms.map(t => ({ type: t.type, label: t.label })) : []
      };
    }
    const number = cfg?.table.rowNumber;
    modes.table.active = lastSelected.map(r => (number && r.querySelector(number)?.textContent.trim()) || r.dataset.i || '').filter(Boolean).join(', ');
    modes.table.editing = editor?.row ? editor.field : '';
    modes.table.editMatches = mirror?.ranges.length || 0;
    return { modes, total, capped: total >= MAX, working: phase === 'working' };
  }

  const load = () => {
    const mine = ++seq; // only the newest read wins
    chrome.storage.local.get(null).then(stored => { if (mine === seq) { cfg = G.migrate(stored); start(); } });
  };
  chrome.storage.onChanged.addListener((changes, area) => { if (area === 'local' && changes.settings && alive()) load(); });
  chrome.runtime.onMessage.addListener((msg, _, reply) => { if (msg === 'status' && cfg) reply(status()); });
  window.__glowhawk = { alive: () => !!chrome.runtime?.id };
  load();
})();
