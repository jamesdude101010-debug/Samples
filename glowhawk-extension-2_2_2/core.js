// Shared by the page script, popup, background worker and unit tests: settings and matching. No DOM access.
(root => {
  const lengths = () => [1, 2, 3].map(n => ({ n, on: true }));
  const look = () => ({ lengths: lengths(), minChars: 0, capsTicker: false, ...APPEARANCE });
  const APPEARANCE = { tickerColor: '#7ee8fa', companyColor: '#ffd84d', textColor: '#111111', bgOpacity: 100, textOpacity: 100, underline: false };
  const DEFAULTS = {
    version: 2, enabled: true, interval: 5,
    card: { on: true, card: '.card.fp-doc', title: '.fp-title', key: '.kv > .k', value: '.kv > .v',
      companyKey: 'company', tickerKey: 'ticker', summaryKey: 'llm_summary', ...look() },
    table: { on: true, row: 'tr[data-i]', selected: 'tr.sel', selectedOnly: true,
      title: 'td[data-col="c:3"]', ticker: 'td[data-col="c:4"]', company: 'td[data-col="c:5"]', summary: 'td[data-col="c:6"]',
      rowNumber: 'td.rn', highlightSources: false, ...look() },
    // Floating editor colours are deliberately independent from Table / Row appearance.
    popupAppearance: { ...APPEARANCE }
  };
  const SELECTORS = { card: ['card', 'title', 'key', 'value'], table: ['row', 'selected', 'title', 'ticker', 'company', 'summary', 'rowNumber'] };

  function cleanLengths(list) {
    const seen = new Map();
    for (const item of Array.isArray(list) ? list : []) {
      const n = Number(item?.n);
      if (Number.isInteger(n) && n >= 1 && n <= 20 && !seen.has(n)) seen.set(n, { n, on: item.on !== false });
    }
    return [...seen.values()].sort((a, b) => a.n - b.n);
  }

  // Copies only known keys with the right type, so stale or damaged values cannot leak in.
  function merge(base, saved) {
    const out = {};
    for (const [key, value] of Object.entries(base)) {
      const v = saved?.[key];
      out[key] = key === 'lengths' ? (Array.isArray(v) ? cleanLengths(v) : value)
        : typeof value === 'object' ? merge(value, v)
        : key.endsWith('Color') ? (/^#[0-9a-f]{6}$/i.test(v) ? v.toLowerCase() : value)
        : key.endsWith('Opacity') ? (Number.isFinite(v) ? Math.min(100, Math.max(10, v)) : value)
        : typeof v === typeof value ? v : value;
    }
    return out;
  }
  const normalize = settings => ({ ...merge(DEFAULTS, settings), version: 2 });

  // Accepts everything in storage: either { settings } or the flat keys written by version 1.x.
  function migrate(stored = {}) {
    if (stored.settings) return normalize(stored.settings);
    const oldCard = stored.card || {}, oldTable = stored.table || {};
    const oldLengths = o => o.lengths ?? (o.words ? [{ n: Number(o.words), on: true }] : undefined);
    const colors = Object.fromEntries(['tickerColor', 'companyColor'].filter(k => oldTable[k]).map(k => [k, oldTable[k]]));
    const card = { ...oldCard, ...colors, on: oldCard.enabled ?? true, summaryKey: oldCard.targetKeys, lengths: oldLengths(oldCard) };
    const table = { ...oldTable, on: oldTable.enabled ?? true, lengths: oldLengths(oldTable) };
    const join = list => list.filter(s => s && s.trim()).join(', ');
    if (Array.isArray(oldTable.sources)) {
      for (const type of ['ticker', 'company']) table[type] = join(oldTable.sources.filter(s => s.type === type).map(s => s.selector));
    }
    if (Array.isArray(oldTable.targets)) {
      table.title = oldTable.targets[0] || '';
      table.summary = join(oldTable.targets.slice(1));
    }
    // Version 1 had both modes off until switched on. If neither was ever used, start with both on.
    if (!oldCard.enabled && !oldTable.enabled) card.on = table.on = true;
    return normalize({ enabled: stored.enabled, interval: stored.interval, card, table });
  }

  // Colours for one highlight. Opacity applies to the background and the text separately.
  const rgba = (hex, percent) => `rgba(${[1, 3, 5].map(i => parseInt(hex.slice(i, i + 2), 16)).join(', ')}, ${percent / 100})`;
  function paint(settings, type) {
    return { background: rgba(settings[type + 'Color'], settings.bgOpacity), color: rgba(settings.textColor, settings.textOpacity),
      line: settings.underline ? 'underline' : 'none' };
  }

  // ---- Matching ----
  // Upper then lower folds final sigma, sharp s and dotted I the same way on both sides.
  const fold = s => s.normalize('NFC').toUpperCase().toLowerCase().replace(/[‘’]/g, "'");
  const CHAR = '[\\p{L}\\p{N}_]';
  const HAS_WORD = /[\p{L}\p{N}]/u;
  const EDGES = /^([^\p{L}\p{N}]*)(.*?)([^\p{L}\p{N}]*)$/u;
  const escape = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const term = (type, source, label) => ({ type, source, label, re: new RegExp(`(?<!${CHAR})(?:${source})(?!${CHAR})`, 'gu') });

  // The first n words of a name as a pattern. Punctuation between words is flexible.
  function prefix(tokens, n) {
    let source = '', gap = '', count = 0;
    const label = [];
    for (const token of tokens) {
      if (!HAS_WORD.test(token)) { if (count) { gap += token; label.push(token); } continue; }
      const [, lead, word, trail] = token.match(EDGES);
      if (count) {
        const symbols = (gap + lead).replace(/[.,\-‐-―®™©℠]/g, '');
        source += `[®™©℠]?(?:${symbols ? `\\s*${escape(symbols)}\\s*|` : ''}\\s*[.,\\-‐-―]\\s*|\\s+)`;
      }
      source += escape(fold(word));
      label.push(word);
      gap = trail;
      if (++count === n) break;
    }
    // Drop symbols that trail the last word ("Johnson &" is not a phrase).
    while (label.length && !HAS_WORD.test(label[label.length - 1])) label.pop();
    return { source, label: label.join(' '), count };
  }

  // Company: leading prefixes only, never later words. A length longer than the name means the whole name.
  function companyTerms(name, settings) {
    const tokens = name.normalize('NFC').split(/\s+/).filter(Boolean);
    const words = tokens.filter(t => HAS_WORD.test(t)).length;
    const found = new Map();
    for (const { n, on } of settings.lengths) {
      if (!on || !words) continue;
      const p = prefix(tokens, Math.min(n, words));
      if (p.count === 1 && p.label.length < settings.minChars) continue;
      found.set(p.source, term('company', p.source, p.label));
    }
    return [...found.values()];
  }

  // Ticker: always the complete value.
  function tickerTerms(value) {
    const ticker = fold(value).trim().match(EDGES)[2];
    return ticker ? [term('ticker', escape(ticker).replace(/\s+/g, '\\s+'), ticker.toUpperCase())] : [];
  }

  const unique = terms => [...new Map(terms.map(t => [t.type + t.source, t])).values()];

  // Returns [start, end, type]. Overlapping matches of one type are merged into the longest span.
  function find(text, terms) {
    const hits = [];
    for (const { type, re } of terms) for (const m of text.matchAll(re)) hits.push([m.index, m.index + m[0].length, type]);
    hits.sort((a, b) => a[2].localeCompare(b[2]) || a[0] - b[0]);
    const merged = [];
    for (const hit of hits) {
      const last = merged[merged.length - 1];
      if (last && last[2] === hit[2] && hit[0] < last[1]) last[1] = Math.max(last[1], hit[1]);
      else merged.push(hit);
    }
    return merged.sort((a, b) => a[0] - b[0]);
  }

  const api = { DEFAULTS, SELECTORS, APPEARANCE, rgba, paint, normalize, migrate, cleanLengths, fold, companyTerms, tickerTerms, unique, find };
  if (typeof module !== 'undefined') module.exports = api;
  else root.GlowHawk = api;
})(globalThis);
