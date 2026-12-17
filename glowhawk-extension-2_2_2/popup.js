const G = GlowHawk;
const HEX = /^#[0-9a-f]{6}$/i;
const $ = s => document.querySelector(s);
const MODES = {
  card: { name: 'Card mode', help: 'Each card is matched on its own company and ticker.', one: 'card' },
  table: { name: 'Table / Row mode', help: 'Each row is matched on its own company and ticker.', one: 'row' }
};
const FIELDS = {
  card: ['Records', ['card', 'Card selector'], 'Take names from these keys', ['companyKey', 'Company key'], ['tickerKey', 'Ticker key'],
    'Search here', ['title', 'Title selector'], ['summaryKey', 'Summary keys (comma separated)'],
    'Key and value pairs', ['key', 'Key selector'], ['value', 'Value selector']],
  table: ['Records', ['row', 'Row selector'], ['selected', 'Selected row selector'], 'Take names from these cells', ['company', 'Company'], ['ticker', 'Ticker'],
    'Search here', ['title', 'Title'], ['summary', 'Summary'], 'Floating editor', ['rowNumber', 'Row number cell']]
};
const PLAIN = ['companyKey', 'tickerKey', 'summaryKey']; // names, not selectors
const EXAMPLE = 'Regex Pharma Inc';
let cfg, mode = 'card', savedTimer;

async function save() {
  try {
    await chrome.storage.local.set({ settings: cfg });
    $('#saved').textContent = 'Saved';
  } catch (e) { $('#saved').textContent = 'Couldn’t save: ' + e.message; }
  clearTimeout(savedTimer);
  savedTimer = setTimeout(() => { $('#saved').textContent = 'Changes save automatically'; }, 1600);
}

function el(tag, props = {}, ...children) {
  const node = Object.assign(document.createElement(tag), props);
  node.append(...children);
  return node;
}

function renderFields() {
  $('#fields').replaceChildren(...FIELDS[mode].map(item => {
    if (typeof item === 'string') return el('h2', { textContent: item });
    const [key, label] = item;
    const input = el('input', { type: 'text', value: cfg[mode][key], spellcheck: false });
    input.dataset.key = key;
    const error = el('em', { role: 'alert' });
    input.oninput = () => {
      const value = input.value;
      let message = '';
      if (!value.trim() && ['card', 'row', 'selected', 'key', 'value'].includes(key)) message = 'This field is required.';
      else if (value.trim() && !PLAIN.includes(key)) {
        try { document.querySelector(value); } catch { message = 'Not a valid CSS selector. Not saved.'; }
      }
      error.textContent = message;
      input.setAttribute('aria-invalid', !!message);
      if (!message) { cfg[mode][key] = value; save(); }
    };
    return el('label', { className: 'field' }, label, input, error);
  }));
}

let lookTimer;
const paintMark = (mark, type, settings = cfg[mode]) => {
  const look = G.paint(settings, type);
  Object.assign(mark.style, { background: look.background, color: look.color, textDecoration: look.line });
};

// Colour, hex and opacity controls with a live preview.
function lookGroup(settings, onChange) {
  const company = el('mark', { textContent: 'Regex Pharma Inc' }), ticker = el('mark', { textContent: 'RXPH' });
  const preview = el('p', { className: 'preview' }, company, ' (', ticker, ') rose today.');
  preview.setAttribute('aria-label', 'Preview');
  const update = () => {
    paintMark(company, 'company', settings);
    paintMark(ticker, 'ticker', settings);
    onChange();
  };
  const color = (name, label) => {
    const k = name;
    const picker = el('input', { type: 'color', value: settings[k] });
    const hex = el('input', { type: 'text', value: settings[k], maxLength: 7, spellcheck: false, className: 'hex' });
    picker.dataset.look = hex.dataset.look = k;
    picker.setAttribute('aria-label', label + ' picker');
    hex.setAttribute('aria-label', label + ' HEX code');
    picker.oninput = () => { settings[k] = hex.value = picker.value; hex.removeAttribute('aria-invalid'); update(); };
    hex.oninput = () => {
      const value = (hex.value.startsWith('#') ? '' : '#') + hex.value;
      hex.setAttribute('aria-invalid', !HEX.test(value));
      if (HEX.test(value)) { settings[k] = picker.value = value.toLowerCase(); update(); }
    };
    return el('div', { className: 'row control' }, el('span', { textContent: label }), el('span', { className: 'pair' }, picker, hex));
  };
  const opacity = (name, label) => {
    const k = name;
    const slider = el('input', { type: 'range', min: 10, max: 100, step: 5, value: settings[k] });
    const output = el('output', { textContent: settings[k] + '%' });
    slider.dataset.look = k;
    slider.setAttribute('aria-label', label);
    slider.oninput = () => { settings[k] = Number(slider.value); output.textContent = slider.value + '%'; update(); };
    return el('div', { className: 'row control' }, el('span', { textContent: label }), el('span', { className: 'pair' }, slider, output));
  };
  paintMark(company, 'company', settings);
  paintMark(ticker, 'ticker', settings);
  return [preview,
    color('companyColor', 'Company background'), color('tickerColor', 'Ticker background'), color('textColor', 'Text color'),
    opacity('bgOpacity', 'Background opacity'), opacity('textOpacity', 'Text opacity')];
}

function renderLook() {
  $('#look').replaceChildren(...lookGroup(cfg[mode], () => {
    clearTimeout(lookTimer); lookTimer = setTimeout(save, 200);
  }));
  $('#popupLookSection').hidden = mode !== 'table';
  $('#popupUnderline').checked = cfg.popupAppearance.underline;
  $('#popupLook').replaceChildren(...lookGroup(cfg.popupAppearance, () => {
    clearTimeout(lookTimer); lookTimer = setTimeout(save, 200);
  }));
}

function renderLengths() {
  const settings = cfg[mode];
  const change = list => { settings.lengths = G.cleanLengths(list); save(); renderLengths(); };
  const chips = settings.lengths.map(({ n, on }) => {
    const name = `${n} word${n === 1 ? '' : 's'}`;
    const toggle = el('button', { textContent: name, title: on ? 'Turn off' : 'Turn on' });
    toggle.setAttribute('aria-pressed', on);
    toggle.onclick = () => change(settings.lengths.map(x => x.n === n ? { n, on: !on } : x));
    const remove = el('button', { textContent: '×', className: 'x' });
    remove.setAttribute('aria-label', 'Remove ' + name);
    remove.onclick = () => change(settings.lengths.filter(x => x.n !== n));
    return el('span', { className: 'chip' }, toggle, remove);
  });
  let next = 1;
  while (settings.lengths.some(x => x.n === next)) next++;
  const add = el('button', { textContent: '+ Add', className: 'add', disabled: next > 20 });
  add.setAttribute('aria-label', `Add ${next} word length`);
  add.onclick = () => change([...settings.lengths, { n: next, on: true }]);
  $('#lengths').replaceChildren(...chips, add);
  const labels = G.companyTerms(EXAMPLE, settings).map(t => t.label);
  $('#example').textContent = labels.length ? `For “${EXAMPLE}”: ${labels.join(', ')}`
    : 'No lengths are on, so only tickers are highlighted.';
}

function render() {
  const settings = cfg[mode];
  for (const tab of document.querySelectorAll('[role=tab]')) {
    tab.setAttribute('aria-selected', tab.dataset.mode === mode);
    tab.querySelector('i').className = cfg.enabled && cfg[tab.dataset.mode].on ? 'on' : '';
    tab.title = cfg[tab.dataset.mode].on ? 'Mode is on' : 'Mode is off';
  }
  $('#panel').setAttribute('aria-labelledby', 'tab-' + mode);
  $('#enabled').checked = cfg.enabled;
  $('#state').textContent = cfg.enabled ? 'On' : 'Off';
  $('#modeName').textContent = MODES[mode].name;
  $('#modeHelp').textContent = MODES[mode].help;
  $('#modeOn').setAttribute('aria-label', MODES[mode].name);
  for (const input of document.querySelectorAll('[data-f]')) {
    input[input.type === 'checkbox' ? 'checked' : 'value'] = settings[input.dataset.f] ?? '';
  }
  $('#interval').value = cfg.interval;
  $('#selectedOnlyBox').hidden = mode !== 'table';
  for (const node of document.querySelectorAll('.table-only')) node.hidden = mode !== 'table';
  renderLengths();
  renderLook();
  renderFields();
  refresh();
}

async function refresh() {
  let res;
  try {
    const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    res = await chrome.tabs.sendMessage(tab.id, 'status', { frameId: 0 });
  } catch { /* restricted page */ }
  const s = res?.modes[mode], settings = cfg[mode], one = MODES[mode].one;
  const count = (n, word) => `${n} ${word}${n === 1 ? '' : word.endsWith('ch') ? 'es' : 's'}`;
  let text;
  if (!cfg.enabled) text = 'Highlighting is off.';
  else if (!settings.on) text = 'This mode is off.';
  else if (!res) text = 'This page can’t be read. Reload it, or try a regular website.';
  else if (s.error) text = s.error;
  else if (!s.records) text = res.working ? 'Reading the page…'
    : mode === 'table' && settings.selectedOnly ? 'No row is selected. Click a row on the page.' : `No ${one}s found on this page.`;
  else {
    text = `${mode === 'table' && s.active ? 'Row ' + s.active : count(s.records, one)}: ${count(s.matches, 'match')}`;
    if (s.incomplete) text += `. ${count(s.incomplete, one)} missing a company or ticker`;
    if (s.editing) text += `. Editing ${s.editing}${s.editMatches ? ` (${count(s.editMatches, 'match')} in the editor)` : ''}`;
    if (res.working) text += '. Updating…';
    if (res.capped) text += '. Highlight limit reached';
  }
  $('#summary').textContent = text;
  $('#summary').className = s?.error ? 'error' : '';
  const phrases = cfg.enabled && settings.on && s?.records === 1 ? s.phrases : [];
  $('#phrases').replaceChildren(...phrases.map(p => {
    const mark = el('mark', { textContent: p.label });
    paintMark(mark, p.type);
    return mark;
  }));
}

chrome.storage.local.get(null).then(stored => {
  cfg = G.migrate(stored);
  mode = stored.tab === 'table' ? 'table' : 'card';
  for (const tab of document.querySelectorAll('[role=tab]')) {
    tab.onclick = () => { mode = tab.dataset.mode; chrome.storage.local.set({ tab: mode }); render(); };
  }
  $('#enabled').onchange = e => { cfg.enabled = e.target.checked; save(); render(); };
  for (const input of document.querySelectorAll('[data-f]')) {
    input.onchange = () => {
      const key = input.dataset.f;
      if (input.type === 'number') {
        if (!input.value || !input.checkValidity()) { input.value = cfg[mode][key]; return; }
        cfg[mode][key] = Number(input.value);
      } else cfg[mode][key] = input.type === 'checkbox' ? input.checked : input.value;
      save(); render();
    };
  }
  $('#interval').onchange = e => {
    if (e.target.value && e.target.checkValidity()) { cfg.interval = Number(e.target.value); save(); }
    else e.target.value = cfg.interval;
  };
  $('#resetLook').onclick = () => {
    clearTimeout(lookTimer);
    Object.assign(cfg[mode], G.APPEARANCE);
    save(); render();
  };
  $('#popupUnderline').onchange = e => { cfg.popupAppearance.underline = e.target.checked; save(); };
  $('#resetPopupLook').onclick = () => {
    clearTimeout(lookTimer);
    Object.assign(cfg.popupAppearance, G.APPEARANCE);
    save(); render();
  };
  let armed;
  $('#reset').onclick = () => {
    const button = $('#reset');
    if (!armed) {
      button.textContent = 'Click again to reset';
      armed = setTimeout(() => { armed = 0; button.textContent = 'Reset this mode to defaults'; }, 3000);
      return;
    }
    clearTimeout(armed);
    armed = 0;
    button.textContent = 'Reset this mode to defaults';
    cfg[mode] = G.normalize({})[mode];
    save(); render();
  };
  render();
  setInterval(refresh, 700);
});
