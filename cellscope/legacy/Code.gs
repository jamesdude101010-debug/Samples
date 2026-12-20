/**
 * CellScope - Selection-driven text highlighting for Google Sheets.
 * Highlights only the selected row and restores its original rich-text styles
 * before processing another row.
 */

var SNAPSHOT_KEY = 'CELLSCOPE_SNAPSHOT';
var SETTINGS_KEY = 'CELLSCOPE_SETTINGS';
var STATUS_KEY = 'CELLSCOPE_STATUS';
var ACTIVE_KEY = 'CELLSCOPE_ACTIVE_ROW';

var DEFAULT_SETTINGS = {
  enabled: true,
  sourceCols: ['B', 'C'],
  destCols: ['D', 'E'],
  companyPhraseLen: 3,
  tickerPhraseLen: 1,
  companyColor: '#16803C',
  tickerColor: '#2563EB',
  caseInsensitive: true,
  wholeWord: true
};

function onOpen() {
  SpreadsheetApp.getUi()
    .createMenu('CellScope')
    .addItem('Open Settings', 'showSettingsDialog')
    .addSeparator()
    .addItem('Restore Previous Row', 'restoreRow')
    .addItem('Restore Active Row (Clear)', 'clearAllHighlighting')
    .addToUi();
}

function showSettingsDialog() {
  var html = HtmlService.createHtmlOutputFromFile('Sidebar')
    .setWidth(760)
    .setHeight(720);
  SpreadsheetApp.getUi().showModelessDialog(html, 'CellScope Settings');
}

function onSelectionChange(e) {
  if (!e || !e.range) return;
  processSelectedRange_(e.range, false);
}

/**
 * Sidebar fallback: Google Sheets can skip rapid onSelectionChange events.
 * While the sidebar is open, this checks the actual active row and catches
 * selection changes that the simple trigger did not deliver.
 */
function pollActiveSelectionForSidebar() {
  var range = SpreadsheetApp.getActiveSpreadsheet().getActiveRange();
  if (range) processSelectedRange_(range, false);
  return getStatusForSidebar();
}

/** Called when the sidebar opens; force a fresh pass for the active row. */
function initializeCellScopeForSidebar() {
  var range = SpreadsheetApp.getActiveSpreadsheet().getActiveRange();
  if (!range) return getStatusForSidebar();
  processSelectedRange_(range, true);
  return getStatusForSidebar();
}

function processSelectedRange_(range, force) {
  if (!range) return;

  // Keep the lock wait short: a later sidebar poll can recover a skipped event.
  var lock = LockService.getDocumentLock();
  if (!lock.tryLock(150)) return;

  var props = PropertiesService.getDocumentProperties();
  var sheet = range.getSheet();
  var row = range.getRow();
  var sheetId = sheet.getSheetId();
  var activeKey = sheetId + ':' + row;

  try {
    // Fast path: moving between cells in the same row is a strict no-op.
    // This works even when the row has no company/ticker or no matches.
    if (!force && props.getProperty(ACTIVE_KEY) === activeKey) return;

    var settings = getSettings();

    // Restore the one previously highlighted row, never scan the sheet.
    restoreRow();
    props.setProperty(ACTIVE_KEY, activeKey);

    if (!settings.enabled) {
      updateSidebarStatus(row, 0, 0, false);
      return;
    }

    var sourceCols = normalizeColumnList(settings.sourceCols, ['B', 'C']);
    var destCols = normalizeColumnList(settings.destCols, ['D', 'E']);

    // Read the two source fields together when they are adjacent; otherwise
    // read only the configured source cells. No full-column or full-sheet read.
    var companyCol = colToIndex(sourceCols[0]);
    var tickerCol = colToIndex(sourceCols[1] || 'C');
    var company, ticker;
    if (Math.abs(companyCol - tickerCol) === 1) {
      var left = Math.min(companyCol, tickerCol);
      var pair = sheet.getRange(row, left, 1, 2).getDisplayValues()[0];
      company = String(pair[companyCol - left] || '').trim();
      ticker = String(pair[tickerCol - left] || '').trim();
    } else {
      company = String(sheet.getRange(row, companyCol).getDisplayValue() || '').trim();
      ticker = String(sheet.getRange(row, tickerCol).getDisplayValue() || '').trim();
    }

    if (!company && !ticker) {
      updateSidebarStatus(row, 0, 0, true);
      return;
    }

    var companyPhrases = generatePrefixPhrases(company, settings.companyPhraseLen);
    var tickerPhrases = generatePrefixPhrases(ticker, settings.tickerPhraseLen);

    // Capture the original rich text once, immediately before changing it.
    takeSnapshot(sheet, row, destCols);

    var totalMatches = 0;
    var cellsProcessed = 0;
    destCols.forEach(function(colLetter) {
      var cell = sheet.getRange(row, colToIndex(colLetter));
      if (cell.getFormula()) return;
      var value = cell.getValue();
      var text = String(value == null ? '' : value);
      if (!text) return;
      cellsProcessed++;
      var matches = findMatches(text, companyPhrases, tickerPhrases, settings);
      if (matches.length) {
        applyHighlighting(cell, matches);
        totalMatches += matches.length;
      }
    });

    updateSidebarStatus(row, totalMatches, cellsProcessed, true);
  } catch (err) {
    // Permit the next selection poll/trigger to retry after a failed pass.
    props.deleteProperty(ACTIVE_KEY);
    try {
      var failedStatus = {
        row: row, matchCount: 0, cellsProcessed: 0, enabled: true,
        error: String(err && err.message ? err.message : err),
        timestamp: new Date().toISOString()
      };
      props.setProperty(STATUS_KEY, JSON.stringify(failedStatus));
      SpreadsheetApp.getActiveSpreadsheet().toast('CellScope: ' + failedStatus.error, 'CellScope', 4);
    } catch (ignored) {}
  } finally {
    lock.releaseLock();
  }
}

function getDefaultSettings() {
  return JSON.parse(JSON.stringify(DEFAULT_SETTINGS));
}

function getSettings() {
  var stored = PropertiesService.getDocumentProperties().getProperty(SETTINGS_KEY);
  if (!stored) return getDefaultSettings();

  try {
    var parsed = JSON.parse(stored);
    var result = getDefaultSettings();
    Object.keys(DEFAULT_SETTINGS).forEach(function(key) {
      if (Object.prototype.hasOwnProperty.call(parsed, key)) result[key] = parsed[key];
    });
    return sanitizeSettings(result);
  } catch (err) {
    return getDefaultSettings();
  }
}

function sanitizeSettings(settings) {
  var s = settings || {};
  var defaults = getDefaultSettings();
  return {
    enabled: s.enabled !== false,
    sourceCols: normalizeColumnList(s.sourceCols, defaults.sourceCols).slice(0, 2),
    destCols: normalizeColumnList(s.destCols, defaults.destCols),
    companyPhraseLen: clampInteger(s.companyPhraseLen, 1, 3, 3),
    tickerPhraseLen: clampInteger(s.tickerPhraseLen, 1, 3, 1),
    companyColor: normalizeColor(s.companyColor, defaults.companyColor),
    tickerColor: normalizeColor(s.tickerColor, defaults.tickerColor),
    caseInsensitive: s.caseInsensitive !== false,
    wholeWord: s.wholeWord !== false
  };
}

function saveSettings(settings) {
  PropertiesService.getDocumentProperties()
    .setProperty(SETTINGS_KEY, JSON.stringify(sanitizeSettings(settings)));
}

function clampInteger(value, min, max, fallback) {
  var n = parseInt(value, 10);
  return isFinite(n) ? Math.max(min, Math.min(max, n)) : fallback;
}

function normalizeColor(value, fallback) {
  return /^#[0-9a-f]{6}$/i.test(String(value || '')) ? String(value).toUpperCase() : fallback;
}

function normalizeColumnList(values, fallback) {
  if (!Array.isArray(values)) values = fallback;
  var result = [];
  values.forEach(function(value) {
    var col = String(value || '').trim().toUpperCase();
    if (/^[A-Z]+$/.test(col) && colToIndex(col) > 0 && result.indexOf(col) === -1) result.push(col);
  });
  return result.length ? result : fallback.slice();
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

function generatePrefixPhrases(value, maxLen) {
  var text = String(value || '').trim();
  if (!text) return [];
  var words = text.split(/\s+/);
  var limit = Math.min(clampInteger(maxLen, 1, 3, 3), words.length);
  var phrases = [];
  for (var i = 1; i <= limit; i++) phrases.push(words.slice(0, i).join(' '));
  return phrases;
}

function findMatches(text, companyPhrases, tickerPhrases, settings) {
  var matches = [];
  var haystack = settings.caseInsensitive ? text.toLowerCase() : text;
  var candidates = [];

  (tickerPhrases || []).forEach(function(phrase) {
    if (phrase) candidates.push({ phrase: phrase, color: settings.tickerColor, priority: 0 });
  });
  (companyPhrases || []).forEach(function(phrase) {
    if (phrase) candidates.push({ phrase: phrase, color: settings.companyColor, priority: 1 });
  });

  // Longest phrases win; ticker wins ties, matching the original priority.
  candidates.sort(function(a, b) {
    return b.phrase.length - a.phrase.length || a.priority - b.priority;
  });

  var usedRanges = [];
  candidates.forEach(function(candidate) {
    var needle = settings.caseInsensitive ? candidate.phrase.toLowerCase() : candidate.phrase;
    var searchFrom = 0;

    while (searchFrom <= haystack.length - needle.length) {
      var index = haystack.indexOf(needle, searchFrom);
      if (index < 0) break;
      var end = index + needle.length;
      var validBoundary = true;

      if (settings.wholeWord) {
        var before = index > 0 ? text.charAt(index - 1) : '';
        var after = end < text.length ? text.charAt(end) : '';
        var first = candidate.phrase.charAt(0);
        var last = candidate.phrase.charAt(candidate.phrase.length - 1);
        if (isWordChar(before) && isWordChar(first)) validBoundary = false;
        if (isWordChar(after) && isWordChar(last)) validBoundary = false;
      }

      var overlaps = false;
      if (validBoundary) {
        for (var r = 0; r < usedRanges.length; r++) {
          var used = usedRanges[r];
          if (index < used.end && end > used.start) {
            overlaps = true;
            break;
          }
        }
      }

      if (validBoundary && !overlaps) {
        matches.push({ start: index, end: end, color: candidate.color });
        usedRanges.push({ start: index, end: end });
      }

      // Always advance from the actual match position. Never mutate index.
      searchFrom = index + 1;
    }
  });

  matches.sort(function(a, b) { return a.start - b.start; });
  return matches;
}

function isWordChar(character) {
  return !!character && /[A-Za-z0-9_]/.test(character);
}

function takeSnapshot(sheet, row, destCols) {
  var snapshot = {
    row: row,
    sheetId: sheet.getSheetId(),
    cells: {}
  };

  destCols.forEach(function(colLetter) {
    var cell = sheet.getRange(row, colToIndex(colLetter));
    if (cell.getFormula()) return;

    var text = String(cell.getValue() == null ? '' : cell.getValue());
    if (!text) return;

    var rich = cell.getRichTextValue();
    if (!rich) return;
    var runs = rich.getRuns();
    snapshot.cells[colLetter] = {
      text: text,
      runs: runs.map(serializeRichTextRun)
    };
  });

  PropertiesService.getDocumentProperties()
    .setProperty(SNAPSHOT_KEY, JSON.stringify(snapshot));
}

function serializeRichTextRun(run) {
  var style = run.getTextStyle();
  return {
    text: run.getText(),
    startOffset: run.getStartIndex(),
    endOffset: run.getEndIndex(),
    bold: style.isBold(),
    italic: style.isItalic(),
    strikethrough: style.isStrikethrough(),
    underline: style.isUnderline(),
    fontSize: style.getFontSize(),
    fontFamily: style.getFontFamily(),
    foregroundColor: style.getForegroundColor(),
    linkUrl: run.getLinkUrl()
  };
}

function applyHighlighting(cell, matches) {
  var rich = cell.getRichTextValue();
  if (!rich) return;
  var text = rich.getText();
  if (!text) return;
  var originalRuns = rich.getRuns();
  var output = SpreadsheetApp.newRichTextValue().setText(text);
  var boundaries = [0, text.length];
  originalRuns.forEach(function(run) {
    boundaries.push(run.getStartIndex(), run.getEndIndex());
  });
  matches.forEach(function(match) { boundaries.push(match.start, match.end); });
  boundaries = boundaries.filter(function(n) { return n >= 0 && n <= text.length; })
    .sort(function(a, b) { return a - b; })
    .filter(function(n, i, arr) { return i === 0 || n !== arr[i - 1]; });

  for (var b = 0; b < boundaries.length - 1; b++) {
    var start = boundaries[b], end = boundaries[b + 1];
    if (end <= start) continue;
    var run = findRunAtOffset(originalRuns, start);
    var style = run ? run.getTextStyle().copy() : SpreadsheetApp.newTextStyle();
    var color = null;
    for (var m = 0; m < matches.length; m++) {
      if (matches[m].start <= start && matches[m].end >= end) {
        color = matches[m].color;
        break;
      }
    }
    if (color) style.setForegroundColor(color);
    output.setTextStyle(start, end, style.build());
  }
  cell.setRichTextValue(output.build());
}

function findRunAtOffset(runs, offset) {
  for (var i = 0; i < runs.length; i++) {
    if (runs[i].getStartIndex() <= offset && runs[i].getEndIndex() > offset) return runs[i];
  }
  return null;
}

function restoreRow() {
  var props = PropertiesService.getDocumentProperties();
  var raw = props.getProperty(SNAPSHOT_KEY);
  if (!raw) {
    props.deleteProperty(ACTIVE_KEY);
    return;
  }

  var snapshot;
  try {
    snapshot = JSON.parse(raw);
  } catch (err) {
    props.deleteProperty(SNAPSHOT_KEY);
    props.deleteProperty(ACTIVE_KEY);
    return;
  }

  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var sheet = ss.getSheets().filter(function(item) {
    return item.getSheetId() === snapshot.sheetId;
  })[0];

  if (sheet && snapshot.cells) {
    Object.keys(snapshot.cells).forEach(function(colLetter) {
      var data = snapshot.cells[colLetter];
      var cell = sheet.getRange(snapshot.row, colToIndex(colLetter));
      if (cell.getFormula()) return;

      var current = String(cell.getValue() == null ? '' : cell.getValue());
      if (current !== data.text) return;
      if (Array.isArray(data.runs) && data.runs.length) restoreCellFormatting(cell, data);
    });
  }

  props.deleteProperty(SNAPSHOT_KEY);
  props.deleteProperty(ACTIVE_KEY);
}

function restoreCellFormatting(cell, data) {
  var builder = SpreadsheetApp.newRichTextValue().setText(data.text);
  data.runs.forEach(function(run) {
    var style = SpreadsheetApp.newTextStyle();
    if (run.bold) style.setBold(true);
    if (run.italic) style.setItalic(true);
    if (run.strikethrough) style.setStrikethrough(true);
    if (run.underline) style.setUnderline(true);
    if (run.fontSize) style.setFontSize(run.fontSize);
    if (run.fontFamily) style.setFontFamily(run.fontFamily);
    if (run.foregroundColor) style.setForegroundColor(run.foregroundColor);
    if (run.linkUrl) style.setLinkUrl(run.linkUrl);
    builder.setTextStyle(run.startOffset, run.endOffset, style.build());
  });
  cell.setRichTextValue(builder.build());
}

/**
 * A safe clear operation restores the one active row snapshot.
 * CellScope intentionally does not rewrite every sheet cell because doing so
 * could destroy pre-existing formatting or overwrite user changes.
 */
function clearAllHighlighting() {
  restoreRow();
  PropertiesService.getDocumentProperties().deleteProperty(STATUS_KEY);
  SpreadsheetApp.getActiveSpreadsheet().toast(
    'The active CellScope row has been restored. Previous rows are restored automatically when you change selection.',
    'CellScope', 4
  );
}

function clearAllHighlightingSilent() {
  restoreRow();
  PropertiesService.getDocumentProperties().deleteProperty(STATUS_KEY);
  return { success: true };
}

function updateSidebarStatus(row, matchCount, cellsProcessed, enabled) {
  var status = {
    row: row,
    matchCount: matchCount || 0,
    cellsProcessed: cellsProcessed || 0,
    enabled: enabled !== false,
    timestamp: new Date().toISOString()
  };
  PropertiesService.getDocumentProperties().setProperty(STATUS_KEY, JSON.stringify(status));
}

function getSettingsForSidebar() {
  return getSettings();
}

function saveSettingsForSidebar(settings) {
  saveSettings(settings);
  return { success: true };
}

function getStatusForSidebar() {
  var raw = PropertiesService.getDocumentProperties().getProperty(STATUS_KEY);
  if (!raw) return null;
  try { return JSON.parse(raw); } catch (err) { return null; }
}

function getSheetInfoForSidebar() {
  var ss = SpreadsheetApp.getActiveSpreadsheet();
  var sheet = ss.getSheetByName('Sheet1') || ss.getActiveSheet();
  var lastColumn = Math.max(1, sheet.getLastColumn());
  return {
    spreadsheetId: ss.getId(),
    spreadsheetName: ss.getName(),
    sheetName: sheet.getName(),
    lastRow: sheet.getLastRow(),
    headers: sheet.getRange(1, 1, 1, lastColumn).getDisplayValues()[0],
    lastColumn: lastColumn
  };
}
