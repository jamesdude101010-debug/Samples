importScripts('core.js');

chrome.runtime.onInstalled.addListener(async () => {
  // Move version 1 settings to the new format and remove the obsolete Full Page keys.
  const stored = await chrome.storage.local.get(null);
  await chrome.storage.local.set({ settings: GlowHawk.migrate(stored) });
  await chrome.storage.local.remove(['enabled', 'interval', 'bg', 'fg', 'rules', 'card', 'table']);
  // Start highlighting in tabs that were already open.
  for (const tab of await chrome.tabs.query({})) {
    chrome.scripting.executeScript({ target: { tabId: tab.id, allFrames: true }, files: ['core.js', 'content.js'] })
      .catch(() => {}); // restricted pages refuse injection
  }
});
